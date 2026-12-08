using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Tooark.Exceptions;
using Tooark.Securities.Injections;
using Tooark.Securities.OpenId.Injections;
using Tooark.Securities.OpenId.Internal;
using Tooark.Securities.OpenId.Options;
using Tooark.Tests.AspNetCore;
using DataProtectionTests = Tooark.Tests.Securities.Injections.TooarkDependencyInjectionDataProtectionTests;
using OpenIdInjection = Tooark.Securities.OpenId.Injections.TooarkDependencyInjection;

namespace Tooark.Tests.Securities.OpenId.Injections;

/// <summary>
/// Testes da conferência do armazenamento de chaves do Data Protection no login interativo
/// (<see cref="OpenIdOptions.RequirePersistentKeyStorage"/>): trava opt-in e aviso em contêiner.
/// </summary>
public class TooarkDependencyInjectionOpenIdKeyStorageTests : IDisposable
{
  #region Helpers

  /// <summary>
  /// Chave da mensagem da trava, sem o nome do provedor.
  /// </summary>
  private const string NotConfigured = "Options.OpenId.KeyStorageNotConfigured";

  /// <summary>
  /// Diretório temporário das chaves dos testes que usam o sistema de arquivos.
  /// </summary>
  private readonly string _directory = DataProtectionTests.CreateTempDirectory();

  /// <summary>
  /// Logs capturados do provider montado pelo teste.
  /// </summary>
  private readonly CapturingLoggerProvider _logs = new();

  /// <summary>
  /// Remove o diretório temporário do teste.
  /// </summary>
  public void Dispose()
  {
    DataProtectionTests.DeleteTempDirectory(_directory);
    GC.SuppressFinalize(this);
  }

  /// <summary>
  /// Repositório de chaves em memória, no papel de um armazenamento externo (banco, Redis, storage).
  /// </summary>
  private sealed class InMemoryXmlRepository : IXmlRepository
  {
    /// <summary>
    /// Chaves gravadas.
    /// </summary>
    private readonly List<XElement> _elements = [];

    /// <inheritdoc/>
    public IReadOnlyCollection<XElement> GetAllElements() => [.. _elements];

    /// <inheritdoc/>
    public void StoreElement(XElement element, string friendlyName) => _elements.Add(element);
  }

  /// <summary>
  /// Configuração mínima de um provedor genérico, com o valor da trava quando informado.
  /// </summary>
  /// <param name="name">Nome do provedor.</param>
  /// <param name="required">Valor de <c>RequirePersistentKeyStorage</c>, ou nulo para não informar.</param>
  /// <returns>Chaves completas da configuração.</returns>
  private static Dictionary<string, string?> Provider(string name, string? required = null)
  {
    var values = new Dictionary<string, string?>
    {
      [$"OpenId:{name}:Authority"] = "https://idp.example.com/realms/tooark",
      [$"OpenId:{name}:ClientId"] = "client-id",
      [$"OpenId:{name}:ClientSecret"] = "client-secret"
    };

    if (required is not null)
    {
      values[$"OpenId:{name}:RequirePersistentKeyStorage"] = required;
    }

    return values;
  }

  /// <summary>
  /// Junta as partes da configuração em uma só.
  /// </summary>
  /// <param name="parts">Partes da configuração.</param>
  /// <returns>Configuração em memória.</returns>
  private static IConfiguration Build(params Dictionary<string, string?>[] parts) => new ConfigurationBuilder()
    .AddInMemoryCollection(parts.SelectMany(part => part))
    .Build();

  /// <summary>
  /// Cria a coleção de serviços com o log capturado.
  /// </summary>
  /// <returns>Coleção de serviços.</returns>
  private ServiceCollection CreateServices()
  {
    var services = new ServiceCollection();
    services.AddLogging(logging => logging.AddProvider(_logs));

    return services;
  }

  /// <summary>
  /// Registra um provedor genérico interativo com o ambiente fixado.
  /// </summary>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação.</param>
  /// <param name="name">Nome do provedor.</param>
  /// <param name="inContainer">Indica se a aplicação roda em contêiner.</param>
  private static void AddSso(IServiceCollection services, IConfiguration configuration, string name, bool inContainer) =>
    OpenIdInjection.AddTooarkOpenIdSsoCore<OpenIdOptions>(services, configuration, name, null, inContainer);

  /// <summary>
  /// Configura um repositório de chaves próprio, como faria um <c>PersistKeysTo*</c>.
  /// </summary>
  /// <param name="services">Coleção de serviços.</param>
  private static void AddRepository(IServiceCollection services) =>
    services.Configure<KeyManagementOptions>(keyManagement => keyManagement.XmlRepository = new InMemoryXmlRepository());

  /// <summary>
  /// Indica se a conferência do pacote foi registrada.
  /// </summary>
  /// <param name="provider">Provider montado.</param>
  /// <returns>Verdadeiro quando a validação do OpenId está entre as do <see cref="KeyManagementOptions"/>.</returns>
  private static bool HasCheck(IServiceProvider provider) => provider
    .GetServices<IValidateOptions<KeyManagementOptions>>()
    .OfType<OpenIdKeyStorageValidator>()
    .Any();

  /// <summary>
  /// Avisos do armazenamento de chaves capturados.
  /// </summary>
  /// <returns>Entradas da categoria das opções do OpenId.</returns>
  private List<CapturingLoggerProvider.Entry> Warnings() => _logs.Entries
    .Where(entry => entry.Category == typeof(OpenIdOptions).FullName)
    .ToList();

  #endregion

  #region RequirePersistentKeyStorage = true

  // Testa se, com a trava ligada e sem repositório, o startup falha dentro e fora de contêiner, citando o provedor
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void AddSso_WithRequiredStorageWithoutRepository_ShouldThrowOnStart(bool inContainer)
  {
    // Arrange
    var services = CreateServices();
    AddSso(services, Build(Provider("Keycloak", "true")), "Keycloak", inContainer);
    using var provider = services.BuildServiceProvider();
    var validator = provider.GetRequiredService<IStartupValidator>();

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(validator.Validate);

    // Assert
    Assert.Contains(ex.GetErrorMessages(), message => message == $"{NotConfigured};Keycloak");
  }

  // Testa se, sem host, a trava barra o primeiro uso do Data Protection, como a do Tooark.Securities
  [Fact]
  public void AddSso_WithRequiredStorageWithoutRepository_ShouldThrowOnFirstUse()
  {
    // Arrange
    var services = CreateServices();
    AddSso(services, Build(Provider("Keycloak", "true")), "Keycloak", inContainer: false);
    using var provider = services.BuildServiceProvider();

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => provider.GetDataProtector("tests").Protect("payload"));

    // Assert
    Assert.Contains(ex.GetErrorMessages(), message => message == $"{NotConfigured};Keycloak");
  }

  // Testa se um repositório configurado satisfaz a trava, dentro e fora de contêiner, sem aviso
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void AddSso_WithRequiredStorageAndRepository_ShouldStart(bool inContainer)
  {
    // Arrange
    var services = CreateServices();
    AddSso(services, Build(Provider("Keycloak", "true")), "Keycloak", inContainer);
    AddRepository(services);
    using var provider = services.BuildServiceProvider();
    var validator = provider.GetRequiredService<IStartupValidator>();

    // Act
    var ex = Record.Exception(validator.Validate);

    // Assert
    Assert.Null(ex);
    Assert.Empty(Warnings());
  }

  // Testa se o armazenamento registrado depois, direto no builder nativo, também satisfaz a trava
  [Fact]
  public void AddSso_WithRequiredStorageAndPersistKeysRegisteredLater_ShouldStart()
  {
    // Arrange
    var services = CreateServices();
    AddSso(services, Build(Provider("Keycloak", "true")), "Keycloak", inContainer: false);
    services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(_directory));
    using var provider = services.BuildServiceProvider();
    var validator = provider.GetRequiredService<IStartupValidator>();

    // Act
    var ex = Record.Exception(validator.Validate);

    // Assert
    Assert.Null(ex);
  }

  #endregion

  #region RequirePersistentKeyStorage = false / null

  // Testa se o false informado não registra a conferência, nem avisa, dentro e fora de contêiner
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void AddSso_WithRequiredStorageFalse_ShouldNotCheck(bool inContainer)
  {
    // Arrange
    var services = CreateServices();
    AddSso(services, Build(Provider("Keycloak", "false")), "Keycloak", inContainer);
    using var provider = services.BuildServiceProvider();

    // Act
    var ex = Record.Exception(() => provider.GetDataProtector("tests").Protect("payload"));

    // Assert
    Assert.Null(ex);
    Assert.False(HasCheck(provider));
    Assert.Empty(Warnings());
  }

  // Testa se, sem valor e fora de contêiner, nada é conferido
  [Fact]
  public void AddSso_WithoutValueOutsideContainer_ShouldNotCheck()
  {
    // Arrange
    var services = CreateServices();

    // Act
    AddSso(services, Build(Provider("Keycloak")), "Keycloak", inContainer: false);
    using var provider = services.BuildServiceProvider();
    _ = provider.GetRequiredService<IOptions<KeyManagementOptions>>().Value;

    // Assert
    Assert.False(HasCheck(provider));
    Assert.Empty(Warnings());
  }

  // Testa se, sem valor e em contêiner sem repositório, o startup segue com um único aviso, mesmo com as opções
  // lidas de novo depois do startup
  [Fact]
  public void AddSso_WithoutValueInContainerWithoutRepository_ShouldWarnOnceAndStart()
  {
    // Arrange
    var services = CreateServices();
    AddSso(services, Build(Provider("Keycloak")), "Keycloak", inContainer: true);
    using var provider = services.BuildServiceProvider();
    var validator = provider.GetRequiredService<IStartupValidator>();

    // Act
    var ex = Record.Exception(validator.Validate);
    _ = provider.GetRequiredService<IOptions<KeyManagementOptions>>().Value;
    provider.GetDataProtector("tests").Protect("payload");

    // Assert
    Assert.Null(ex);
    var warning = Assert.Single(Warnings());
    Assert.Equal(LogLevel.Warning, warning.Level);
    Assert.Null(warning.Exception);
    Assert.Contains("(Keycloak)", warning.Message);
    Assert.Contains("AddTooarkDataProtection", warning.Message);
    Assert.Contains("PersistKeysTo*", warning.Message);
    Assert.Contains("RequirePersistentKeyStorage to false", warning.Message);
  }

  // Testa se, sem valor e em contêiner, um repositório configurado cala o aviso
  [Fact]
  public void AddSso_WithoutValueInContainerWithRepository_ShouldNotWarn()
  {
    // Arrange
    var services = CreateServices();
    AddSso(services, Build(Provider("Keycloak")), "Keycloak", inContainer: true);
    AddRepository(services);
    using var provider = services.BuildServiceProvider();
    var validator = provider.GetRequiredService<IStartupValidator>();

    // Act
    var ex = Record.Exception(validator.Validate);

    // Assert
    Assert.Null(ex);
    Assert.Empty(Warnings());
  }

  // Testa se a conferência funciona sem logging configurado, com o logger nulo no lugar
  [Fact]
  public void Validator_WithoutLogger_ShouldStart()
  {
    // Arrange
    var storage = new OpenIdKeyStorageOptions();
    storage.WarnBy.Add("Keycloak");
    var validator = new OpenIdKeyStorageValidator(Microsoft.Extensions.Options.Options.Create(storage));

    // Act
    var result = validator.Validate(null, new KeyManagementOptions());

    // Assert
    Assert.True(result.Succeeded);
  }

  #endregion

  #region Vários esquemas

  // Testa se, com dois esquemas, a trava de um vale para a aplicação, em qualquer ordem, e a mensagem cita quem a ligou
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void AddSso_WithTwoSchemesAndOneRequired_ShouldThrowOnStart(bool requiredFirst)
  {
    // Arrange
    var services = CreateServices();
    var configuration = Build(Provider("Primeiro", "true"), Provider("Segundo"));
    string[] order = requiredFirst ? ["Primeiro", "Segundo"] : ["Segundo", "Primeiro"];

    foreach (var name in order)
    {
      AddSso(services, configuration, name, inContainer: true);
    }

    using var provider = services.BuildServiceProvider();
    var validator = provider.GetRequiredService<IStartupValidator>();

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(validator.Validate);

    // Assert
    Assert.Contains(ex.GetErrorMessages(), message => message == $"{NotConfigured};Primeiro");
  }

  // Testa se o false de um esquema vence o true de outro só no aviso: a trava continua valendo
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void AddSso_WithOneSchemeFalseAndAnotherTrue_ShouldThrowOnStart(bool falseFirst)
  {
    // Arrange
    var services = CreateServices();
    var configuration = Build(Provider("Primeiro", "false"), Provider("Segundo", "true"));
    string[] order = falseFirst ? ["Primeiro", "Segundo"] : ["Segundo", "Primeiro"];

    foreach (var name in order)
    {
      AddSso(services, configuration, name, inContainer: false);
    }

    using var provider = services.BuildServiceProvider();
    var validator = provider.GetRequiredService<IStartupValidator>();

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(validator.Validate);

    // Assert
    Assert.Contains(ex.GetErrorMessages(), message => message == $"{NotConfigured};Segundo");
  }

  // Testa se o false de um esquema cala o aviso do outro esquema sem valor, em qualquer ordem
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void AddSso_WithOneSchemeFalseAndAnotherWithoutValue_ShouldNotWarn(bool falseFirst)
  {
    // Arrange
    var services = CreateServices();
    var configuration = Build(Provider("Primeiro", "false"), Provider("Segundo"));
    string[] order = falseFirst ? ["Primeiro", "Segundo"] : ["Segundo", "Primeiro"];

    foreach (var name in order)
    {
      AddSso(services, configuration, name, inContainer: true);
    }

    using var provider = services.BuildServiceProvider();
    var validator = provider.GetRequiredService<IStartupValidator>();

    // Act
    var ex = Record.Exception(validator.Validate);

    // Assert
    Assert.Null(ex);
    Assert.Empty(Warnings());
  }

  // Testa se dois esquemas sem valor em contêiner registram a conferência uma vez e geram um único aviso com os dois
  [Fact]
  public void AddSso_WithTwoSchemesWithoutValueInContainer_ShouldWarnOnceWithBoth()
  {
    // Arrange
    var services = CreateServices();
    var configuration = Build(Provider("Primeiro"), Provider("Segundo"));
    AddSso(services, configuration, "Primeiro", inContainer: true);
    AddSso(services, configuration, "Segundo", inContainer: true);
    using var provider = services.BuildServiceProvider();
    var validator = provider.GetRequiredService<IStartupValidator>();

    // Act
    validator.Validate();

    // Assert
    Assert.Single(provider.GetServices<IValidateOptions<KeyManagementOptions>>().OfType<OpenIdKeyStorageValidator>());
    var warning = Assert.Single(Warnings());
    Assert.Contains("(Primeiro, Segundo)", warning.Message);
  }

  #endregion

  #region Presets e Bearer

  // Testa se o registro público do provedor genérico lê a opção da subseção e liga a trava
  [Fact]
  public void AddTooarkOpenIdSso_WithRequiredStorageWithoutRepository_ShouldThrowOnStart()
  {
    // Arrange
    var services = CreateServices();
    services.AddTooarkOpenIdSso(Build(Provider("Keycloak", "true")), "Keycloak");
    using var provider = services.BuildServiceProvider();
    var validator = provider.GetRequiredService<IStartupValidator>();

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(validator.Validate);

    // Assert
    Assert.Contains(ex.GetErrorMessages(), message => message == $"{NotConfigured};Keycloak");
  }

  // Testa se o preset do Entra liga a trava pela opção da própria subseção
  [Fact]
  public void AddTooarkEntraSso_WithRequiredStorageWithoutRepository_ShouldThrowOnStart()
  {
    // Arrange
    var services = CreateServices();
    services.AddTooarkEntraSso(Build(new Dictionary<string, string?>
    {
      ["OpenId:Entra:TenantId"] = "11111111-2222-3333-4444-555555555555",
      ["OpenId:Entra:ClientId"] = "client-id",
      ["OpenId:Entra:ClientSecret"] = "client-secret",
      ["OpenId:Entra:RequirePersistentKeyStorage"] = "true"
    }));
    using var provider = services.BuildServiceProvider();

    // Act
    // O preset confere o segredo nas opções finais do handler, que montam o Data Protection: a trava falha já ao
    // resolver a conferência do início, dentro do StartAsync do host, como a própria validação
    var ex = Assert.Throws<InternalServerErrorException>(() => provider.GetRequiredService<IStartupValidator>().Validate());

    // Assert
    Assert.Contains(ex.GetErrorMessages(), message => message == $"{NotConfigured};Entra");
  }

  // Testa se o preset do Google liga a trava pela opção da própria subseção
  [Fact]
  public void AddTooarkGoogleSso_WithRequiredStorageWithoutRepository_ShouldThrowOnStart()
  {
    // Arrange
    var services = CreateServices();
    services.AddTooarkGoogleSso(Build(new Dictionary<string, string?>
    {
      ["OpenId:Google:ClientId"] = "client-id.apps.googleusercontent.com",
      ["OpenId:Google:ClientSecret"] = "client-secret",
      ["OpenId:Google:RequirePersistentKeyStorage"] = "true"
    }));
    using var provider = services.BuildServiceProvider();

    // Act
    // O preset confere o segredo nas opções finais do handler, que montam o Data Protection: a trava falha já ao
    // resolver a conferência do início, dentro do StartAsync do host, como a própria validação
    var ex = Assert.Throws<InternalServerErrorException>(() => provider.GetRequiredService<IStartupValidator>().Validate());

    // Assert
    Assert.Contains(ex.GetErrorMessages(), message => message == $"{NotConfigured};Google");
  }

  // Testa se a validação de token de API ignora a opção: o JwtBearer não usa Data Protection
  [Fact]
  public void AddTooarkOpenIdBearer_WithRequiredStorage_ShouldNotCheck()
  {
    // Arrange
    var services = CreateServices();

    // Act
    services.AddTooarkOpenIdBearer(Build(Provider("Keycloak", "true")), "Keycloak");
    services.AddTooarkEntraBearer(Build(new Dictionary<string, string?>
    {
      ["OpenId:Entra:TenantId"] = "11111111-2222-3333-4444-555555555555",
      ["OpenId:Entra:ClientId"] = "client-id",
      ["OpenId:Entra:RequirePersistentKeyStorage"] = "true"
    }));
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.False(HasCheck(provider));
    Assert.Null(Record.Exception(() => provider.GetRequiredService<IOptions<KeyManagementOptions>>().Value));
  }

  #endregion

  #region Convivência com o AddTooarkDataProtection

  // Testa se vale a trava mais restritiva: o false do Data Protection não desliga o true do provedor
  [Fact]
  public void AddSso_WithDataProtectionFalseAndRequiredStorage_ShouldThrowOnStart()
  {
    // Arrange
    var services = CreateServices();
    var configuration = Build(Provider("Keycloak", "true"), new() { ["DataProtection:RequirePersistentKeyStorage"] = "false" });
    services.AddTooarkDataProtection(configuration);
    AddSso(services, configuration, "Keycloak", inContainer: true);
    using var provider = services.BuildServiceProvider();
    var validator = provider.GetRequiredService<IStartupValidator>();

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(validator.Validate);

    // Assert
    Assert.Contains(ex.GetErrorMessages(), message => message == $"{NotConfigured};Keycloak");
  }

  // Testa se o KeysPath do AddTooarkDataProtection satisfaz a trava e cala o aviso do provedor
  [Theory]
  [InlineData("true")]
  [InlineData(null)]
  public void AddSso_WithDataProtectionKeysPath_ShouldStartWithoutWarning(string? required)
  {
    // Arrange
    var services = CreateServices();
    var configuration = Build(Provider("Keycloak", required), new() { ["DataProtection:KeysPath"] = _directory });
    services.AddTooarkDataProtection(configuration);
    AddSso(services, configuration, "Keycloak", inContainer: true);
    using var provider = services.BuildServiceProvider();
    var validator = provider.GetRequiredService<IStartupValidator>();

    // Act
    var ex = Record.Exception(validator.Validate);

    // Assert
    Assert.Null(ex);
    Assert.Empty(Warnings());
  }

  #endregion
}
