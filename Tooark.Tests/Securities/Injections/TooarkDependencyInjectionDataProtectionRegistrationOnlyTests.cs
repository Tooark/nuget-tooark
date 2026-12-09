using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Tooark.Exceptions;
using Tooark.Securities.Injections;
using Tooark.Securities.Options;

namespace Tooark.Tests.Securities.Injections;

/// <summary>
/// Testes das opções do Data Protection, que só o registro lê: um Configure à parte e uma fonte de configuração
/// adicionada depois do registro impedem o início, em vez de serem ignorados.
/// </summary>
public class TooarkDependencyInjectionDataProtectionRegistrationOnlyTests : IDisposable
{
  #region Helpers

  /// <summary>
  /// Diretório temporário do teste, removido ao final.
  /// </summary>
  private readonly string _directory = TooarkDependencyInjectionDataProtectionTests.CreateTempDirectory();

  /// <summary>
  /// Remove o diretório temporário do teste.
  /// </summary>
  public void Dispose()
  {
    TooarkDependencyInjectionDataProtectionTests.DeleteTempDirectory(_directory);
    GC.SuppressFinalize(this);
  }

  /// <summary>
  /// Monta a configuração mutável, como a de um <c>WebApplicationBuilder</c>, com a seção do Data Protection.
  /// </summary>
  /// <remarks>
  /// Sem <c>KeysPath</c> informado, a seção ganha um, para que a trava do armazenamento de chaves, ligada em contêiner,
  /// não mude o resultado conforme o ambiente que roda o teste.
  /// </remarks>
  /// <param name="values">Valores da seção, sem o prefixo.</param>
  /// <returns>A configuração, que aceita fontes novas depois do registro.</returns>
  private ConfigurationManager Manager(Dictionary<string, string?> values)
  {
    values.TryAdd("KeysPath", Path.Combine(_directory, "keys"));

    var manager = new ConfigurationManager();
    manager.AddInMemoryCollection(values.ToDictionary(pair => $"{KeyRingOptions.Section}:{pair.Key}", pair => pair.Value));

    return manager;
  }

  /// <summary>
  /// Executa a conferência do início da aplicação, como o host faz.
  /// </summary>
  /// <param name="services">Coleção de serviços.</param>
  private static void ValidateOnStart(IServiceCollection services)
  {
    using var provider = services.BuildServiceProvider();
    provider.GetRequiredService<IStartupValidator>().Validate();
  }

  #endregion

  #region Separate Configure

  // Testa se um Configure ou PostConfigure de KeyRingOptions, com ou sem nome, impede o início da aplicação: as opções
  // montam o builder no registro e nada as lê depois, então o valor seria ignorado sem aviso
  [Theory]
  [InlineData("Configure")]
  [InlineData("PostConfigure")]
  [InlineData("ConfigureNamed")]
  [InlineData("ConfigureAll")]
  public void AddTooarkDataProtection_WithASeparateConfigure_ShouldThrowOnStart(string kind)
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkDataProtection(Manager(new() { ["ApplicationName"] = "tooark-app" }));

    switch (kind)
    {
      case "Configure":
        services.Configure<KeyRingOptions>(options => options.ApplicationName = "outra");
        break;
      case "PostConfigure":
        services.PostConfigure<KeyRingOptions>(options => options.CertificatePassword = "do-cofre");
        break;
      case "ConfigureNamed":
        services.Configure<KeyRingOptions>("outro", options => options.ApplicationName = "outra");
        break;
      default:
        services.ConfigureAll<KeyRingOptions>(options => options.ApplicationName = "outra");
        break;
    }

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Equal("Options.DataProtection.ConfigureNotRead;KeyRingOptions", exception.Message);
  }

  // Testa se duas chamadas ao registro, com ações diferentes, e o agregador com a seção sobem normalmente: cada
  // registro confere a própria seção, e nenhum deles é um Configure da aplicação
  [Fact]
  public void AddTooarkDataProtection_CalledTwiceAndThroughTheAggregator_ShouldStart()
  {
    // Arrange
    var configuration = Manager(new() { ["ApplicationName"] = "tooark-app" });
    var services = new ServiceCollection();
    services.AddTooarkDataProtection(configuration, options => options.KeysPath = Path.Combine(_directory, "a"));
    services.AddTooarkDataProtection(configuration, options => options.KeysPath = Path.Combine(_directory, "b"));
    services.AddTooarkSecurities(configuration);

    // Act
    var exception = Record.Exception(() => ValidateOnStart(services));

    // Assert
    Assert.Null(exception);
  }

  // Testa se o agregador, que registra o Data Protection quando a seção existe, também recusa um Configure à parte
  [Fact]
  public void AddTooarkSecurities_WithTheSectionAndASeparateConfigure_ShouldThrowOnStart()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkSecurities(Manager(new() { ["ApplicationName"] = "tooark-app" }));
    services.Configure<KeyRingOptions>(options => options.KeysPath = "/chaves");

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Equal("Options.DataProtection.ConfigureNotRead;KeyRingOptions", exception.Message);
  }

  // Testa se, sem host, o Configure à parte é recusado no primeiro uso do Data Protection, em vez de ignorado: nenhuma
  // chave é gravada, nem no caminho do registro nem no do Configure
  [Fact]
  public void AddTooarkDataProtection_WithASeparateConfigureAndWithoutHost_ShouldThrowOnTheFirstUse()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkDataProtection(Manager(new() { ["KeysPath"] = Path.Combine(_directory, "keys") }));
    services.Configure<KeyRingOptions>(options => options.KeysPath = Path.Combine(_directory, "outra"));
    using var provider = services.BuildServiceProvider();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => provider.GetDataProtector("tests").Protect("payload"));

    // Assert
    Assert.Equal("Options.DataProtection.ConfigureNotRead;KeyRingOptions", exception.Message);
    Assert.False(Directory.Exists(Path.Combine(_directory, "keys")));
    Assert.False(Directory.Exists(Path.Combine(_directory, "outra")));
  }

  // Testa se, sem host, a aplicação que chama o IStartupValidator logo depois de montar o container recebe a falha ali,
  // antes do primeiro uso
  [Fact]
  public void AddTooarkDataProtection_WithASeparateConfigureAndTheStartupValidatorWithoutHost_ShouldThrowBeforeTheFirstUse()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkDataProtection(Manager(new() { ["ApplicationName"] = "tooark-app" }));
    services.PostConfigure<KeyRingOptions>(options => options.ApplicationName = "outra");
    using var provider = services.BuildServiceProvider();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => provider.GetService<IStartupValidator>()?.Validate());

    // Assert
    Assert.Equal("Options.DataProtection.ConfigureNotRead;KeyRingOptions", exception.Message);
  }

  // Testa se, sem host, uma fonte adicionada depois do registro que muda a seção é recusada no primeiro uso
  [Fact]
  public void AddTooarkDataProtection_WithTheSectionChangedAfterTheRegistrationAndWithoutHost_ShouldThrowOnTheFirstUse()
  {
    // Arrange
    var configuration = Manager(new() { ["ApplicationName"] = "tooark-app" });
    var services = new ServiceCollection();
    services.AddTooarkDataProtection(configuration);
    configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["DataProtection:ApplicationName"] = "outra" });
    using var provider = services.BuildServiceProvider();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => provider.GetDataProtector("tests").Protect("payload"));

    // Assert
    Assert.Equal("Options.DataProtection.RegistrationOnly;DataProtection:ApplicationName", exception.Message);
  }

  // Testa se, sem host e sem Configure à parte, o primeiro uso segue normalmente, com as opções do registro
  [Fact]
  public void AddTooarkDataProtection_WithoutHostAndWithoutASeparateConfigure_ShouldProtectOnTheFirstUse()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkDataProtection(Manager(new() { ["KeysPath"] = Path.Combine(_directory, "keys") }));
    using var provider = services.BuildServiceProvider();
    var protector = provider.GetDataProtector("tests");

    // Act
    var payload = protector.Unprotect(protector.Protect("payload"));

    // Assert
    Assert.Equal("payload", payload);
    Assert.NotEmpty(Directory.GetFiles(Path.Combine(_directory, "keys")));
  }

  // Testa se, com host, a conferência do início vale para o primeiro uso: uma fonte que muda a seção depois do início
  // não é conferida de novo e não derruba o primeiro uso do Data Protection
  [Fact]
  public void AddTooarkDataProtection_WithTheSectionChangedAfterTheStart_ShouldNotThrowOnTheFirstUse()
  {
    // Arrange
    var configuration = Manager(new() { ["ApplicationName"] = "tooark-app" });
    var services = new ServiceCollection();
    services.AddTooarkDataProtection(configuration);
    using var provider = services.BuildServiceProvider();
    provider.GetRequiredService<IStartupValidator>().Validate();
    configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["DataProtection:ApplicationName"] = "outra" });

    // Act
    var exception = Record.Exception(() => provider.GetDataProtector("tests").Protect("payload"));

    // Assert
    Assert.Null(exception);
  }

  // Testa se a senha do certificado informada só num PostConfigure não chega ao registro, que carrega o certificado:
  // o registro falha com CertificateInvalid, cuja mensagem diz de onde a senha é lida
  [Fact]
  public void AddTooarkDataProtection_WithTheCertificatePasswordOnlyInAPostConfigure_ShouldThrowCertificateInvalidAtRegistration()
  {
    // Arrange
    var configuration = Manager(new()
    {
      ["CertificatePath"] = TooarkDependencyInjectionDataProtectionTests.CreateCertificateFile(_directory)
    });

    var services = new ServiceCollection();
    services.PostConfigure<KeyRingOptions>(options =>
      options.CertificatePassword = TooarkDependencyInjectionDataProtectionTests.CertificatePassword);

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => services.AddTooarkDataProtection(configuration));

    // Assert
    Assert.Equal("Options.DataProtection.CertificateInvalid", exception.Message);
  }

  #endregion

  #region Configuration source added later

  // Testa se uma fonte de configuração adicionada depois do registro que muda, acrescenta ou tira uma chave da seção
  // impede o início da aplicação, com a chave: o builder já foi montado com a seção anterior
  [Theory]
  [InlineData("Changed", "DataProtection:ApplicationName")]
  [InlineData("Added", "DataProtection:KeyLifetimeDays")]
  [InlineData("Removed", "DataProtection:ApplicationName")]
  public void AddTooarkDataProtection_WithTheSectionChangedAfterTheRegistration_ShouldThrowOnStart(string kind, string key)
  {
    // Arrange
    var configuration = Manager(new() { ["ApplicationName"] = "tooark-app" });
    var services = new ServiceCollection();
    services.AddTooarkDataProtection(configuration);

    switch (kind)
    {
      case "Changed":
        configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["DataProtection:ApplicationName"] = "outra" });
        break;
      case "Added":
        configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["DataProtection:KeyLifetimeDays"] = "30" });
        break;
      default:
        ((IConfigurationBuilder)configuration).Sources.Clear();
        break;
    }

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Equal($"Options.DataProtection.RegistrationOnly;{key}", exception.Message);
  }

  // Testa se uma fonte adicionada depois do registro, sem tocar a seção do Data Protection, não impede o início
  [Fact]
  public void AddTooarkDataProtection_WithASourceAddedAfterTheRegistrationOutsideTheSection_ShouldStart()
  {
    // Arrange
    var configuration = Manager(new() { ["ApplicationName"] = "tooark-app" });
    var services = new ServiceCollection();
    services.AddTooarkDataProtection(configuration);
    configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Logging:LogLevel:Default"] = "Warning" });

    // Act
    var exception = Record.Exception(() => ValidateOnStart(services));

    // Assert
    Assert.Null(exception);
  }

  // Testa se a seção é conferida uma vez, nas opções sem nome que o início monta: a leitura de um nome qualquer, que
  // nada faz, não repete a conferência
  [Fact]
  public void AddTooarkDataProtection_WithANamedReadAfterTheSectionChanged_ShouldNotCheckTheSectionAgain()
  {
    // Arrange
    var configuration = Manager(new() { ["ApplicationName"] = "tooark-app" });
    var services = new ServiceCollection();
    services.AddTooarkDataProtection(configuration);
    configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["DataProtection:ApplicationName"] = "outra" });
    using var provider = services.BuildServiceProvider();

    // Act
    var exception = Record.Exception(() => provider.GetRequiredService<IOptionsMonitor<KeyRingOptions>>().Get("outro"));

    // Assert
    Assert.Null(exception);
  }

  // Testa se a chave da configuração com ; entra na mensagem sem ele, que separa os parâmetros
  [Fact]
  public void AddTooarkDataProtection_WithAChangedKeyThatHasASemicolon_ShouldReplaceIt()
  {
    // Arrange
    var configuration = Manager(new() { ["ApplicationName"] = "tooark-app" });
    var services = new ServiceCollection();
    services.AddTooarkDataProtection(configuration);
    configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["DataProtection:a;b"] = "x" });

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Equal("Options.DataProtection.RegistrationOnly;DataProtection:a_b", exception.Message);
  }

  #endregion
}
