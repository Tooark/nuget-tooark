using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Tooark.Exceptions;
using Tooark.Securities.OpenId.Injections;
using Tooark.Securities.OpenId.Options;

namespace Tooark.Tests.Securities.OpenId.Injections;

/// <summary>
/// Testes das opções do OpenId que só o registro lê: um Configure à parte e uma fonte de configuração adicionada depois
/// do registro impedem o início, em vez de serem ignorados, e o segredo dos presets é conferido nas opções finais do
/// handler.
/// </summary>
public class TooarkDependencyInjectionOpenIdRegistrationOnlyTests
{
  #region Helpers

  /// <summary>
  /// Tenant de exemplo, específico.
  /// </summary>
  private const string TenantId = "11111111-2222-3333-4444-555555555555";

  /// <summary>
  /// Valores da subseção do Entra, com ou sem o segredo.
  /// </summary>
  /// <param name="includeSecret">Indica se o segredo entra na seção.</param>
  /// <returns>Os valores, relativos à subseção.</returns>
  private static Dictionary<string, string?> EntraValues(bool includeSecret = true)
  {
    var values = new Dictionary<string, string?>
    {
      ["TenantId"] = TenantId,
      ["ClientId"] = "client-id"
    };

    if (includeSecret)
    {
      values["ClientSecret"] = "client-secret";
    }

    return values;
  }

  /// <summary>
  /// Monta a configuração mutável, como a de um <c>WebApplicationBuilder</c>, com a subseção do provedor.
  /// </summary>
  /// <param name="name">Nome do provedor.</param>
  /// <param name="values">Valores relativos à subseção.</param>
  /// <returns>A configuração, que aceita fontes novas depois do registro.</returns>
  private static ConfigurationManager Manager(string name, Dictionary<string, string?> values)
  {
    var manager = new ConfigurationManager();
    manager.AddInMemoryCollection(values.ToDictionary(pair => $"OpenId:{name}:{pair.Key}", pair => pair.Value));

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

  // Testa se um Configure ou PostConfigure das opções do provedor, com ou sem nome, do tipo do preset ou do tipo base,
  // impede o início da aplicação: nada lê essas opções depois do registro, e o valor seria ignorado sem aviso
  [Theory]
  [InlineData("Configure", "EntraOptions")]
  [InlineData("ConfigureNamed", "EntraOptions")]
  [InlineData("PostConfigure", "EntraOptions")]
  [InlineData("ConfigureAll", "EntraOptions")]
  [InlineData("ConfigureBaseNamed", "OpenIdOptions")]
  [InlineData("PostConfigureBase", "OpenIdOptions")]
  public void AddTooarkEntraSso_WithASeparateConfigureOfTheProviderOptions_ShouldThrowOnStart(string kind, string type)
  {
    // Arrange
    var services = TooarkDependencyInjectionOpenIdTests.CreateServices();
    services.AddTooarkEntraSso(Manager("Entra", EntraValues()));

    switch (kind)
    {
      case "Configure":
        services.Configure<EntraOptions>(options => options.ClientId = "outro");
        break;
      case "ConfigureNamed":
        services.Configure<EntraOptions>("Entra", options => options.ClientId = "outro");
        break;
      case "PostConfigure":
        services.PostConfigure<EntraOptions>(options => options.ClientSecret = "do-cofre");
        break;
      case "ConfigureAll":
        services.ConfigureAll<EntraOptions>(options => options.ClientId = "outro");
        break;
      case "ConfigureBaseNamed":
        services.Configure<OpenIdOptions>("Entra", options => options.ClientId = "outro");
        break;
      default:
        services.PostConfigure<OpenIdOptions>(options => options.ClientSecret = "do-cofre");
        break;
    }

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Equal($"Options.OpenId.ConfigureNotRead;{type}", exception.Message);
  }

  // Testa se o handler de API também recusa um Configure à parte das opções do provedor genérico
  [Fact]
  public void AddTooarkOpenIdBearer_WithASeparateConfigure_ShouldThrowOnStart()
  {
    // Arrange
    var services = TooarkDependencyInjectionOpenIdTests.CreateServices();
    services.AddTooarkOpenIdBearer(Manager("Keycloak", new()
    {
      ["Authority"] = "https://idp.example.com/realms/tooark",
      ["ClientId"] = "api"
    }), "Keycloak");
    services.Configure<OpenIdOptions>("Keycloak", options => options.ClientId = "outra-api");

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Equal("Options.OpenId.ConfigureNotRead;OpenIdOptions", exception.Message);
  }

  // Testa se o registro de dois provedores, sem Configure à parte e sem fonte nova, sobe normalmente
  [Fact]
  public void AddTooarkOpenId_WithTwoProvidersAndNoSeparateConfigure_ShouldStart()
  {
    // Arrange
    var configuration = Manager("Entra", EntraValues());
    configuration.AddInMemoryCollection(new Dictionary<string, string?>
    {
      ["OpenId:Google:ClientId"] = "google-client",
      ["OpenId:Google:ClientSecret"] = "google-secret"
    });

    var services = TooarkDependencyInjectionOpenIdTests.CreateServices();
    services.AddTooarkEntraSso(configuration);
    services.AddTooarkGoogleSso(configuration);

    // Act
    var exception = Record.Exception(() => ValidateOnStart(services));

    // Assert
    Assert.Null(exception);
  }

  // Testa se, sem host, o Configure à parte é recusado quando as opções do handler interativo são montadas, no primeiro
  // login, em vez de ignorado
  [Fact]
  public void AddTooarkEntraSso_WithASeparateConfigureAndWithoutHost_ShouldThrowWhenTheHandlerOptionsAreBuilt()
  {
    // Arrange
    var services = TooarkDependencyInjectionOpenIdTests.CreateServices();
    services.AddTooarkEntraSso(Manager("Entra", EntraValues()));
    services.Configure<EntraOptions>("Entra", options => options.ClientId = "outro");
    using var provider = services.BuildServiceProvider();
    var monitor = provider.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => monitor.Get("Entra"));

    // Assert
    Assert.Equal("Options.OpenId.ConfigureNotRead;EntraOptions", exception.Message);
  }

  // Testa se, sem host, o handler de API de um preset recusa um Configure à parte do tipo base quando as opções dele são
  // montadas, na primeira requisição autenticada
  [Fact]
  public void AddTooarkEntraBearer_WithASeparateConfigureOfTheBaseTypeAndWithoutHost_ShouldThrowWhenTheHandlerOptionsAreBuilt()
  {
    // Arrange
    var services = TooarkDependencyInjectionOpenIdTests.CreateServices();
    services.AddTooarkEntraBearer(Manager("Entra", EntraValues(includeSecret: false)));
    services.PostConfigure<OpenIdOptions>("Entra", options => options.ClientId = "outra-api");
    using var provider = services.BuildServiceProvider();
    var monitor = provider.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => monitor.Get("Entra"));

    // Assert
    Assert.Equal("Options.OpenId.ConfigureNotRead;OpenIdOptions", exception.Message);
  }

  // Testa se, sem host, uma fonte adicionada depois do registro que muda a subseção do provedor genérico é recusada
  // quando as opções do handler de API são montadas, e se o IStartupValidator a recusa antes disso
  [Fact]
  public void AddTooarkOpenIdBearer_WithTheSectionChangedAfterTheRegistrationAndWithoutHost_ShouldThrowBeforeUse()
  {
    // Arrange
    var configuration = Manager("Keycloak", new()
    {
      ["Authority"] = "https://idp.example.com/realms/tooark",
      ["ClientId"] = "api"
    });
    var services = TooarkDependencyInjectionOpenIdTests.CreateServices();
    services.AddTooarkOpenIdBearer(configuration, "Keycloak");
    configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["OpenId:Keycloak:ClientId"] = "outra-api" });
    using var provider = services.BuildServiceProvider();
    using var validated = services.BuildServiceProvider();

    // Act
    var handler = Assert.Throws<InternalServerErrorException>(() =>
      provider.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>().Get("Keycloak"));
    var startup = Assert.Throws<InternalServerErrorException>(() => validated.GetService<IStartupValidator>()?.Validate());

    // Assert
    Assert.Equal("Options.OpenId.RegistrationOnly;OpenId:Keycloak:ClientId", handler.Message);
    Assert.Equal(handler.Message, startup.Message);
  }

  // Testa se, sem host e sem Configure à parte, as opções do handler são montadas com as do registro
  [Fact]
  public void AddTooarkEntraSso_WithoutHostAndWithoutASeparateConfigure_ShouldBuildTheHandlerOptions()
  {
    // Arrange
    var services = TooarkDependencyInjectionOpenIdTests.CreateServices();
    services.AddTooarkEntraSso(Manager("Entra", EntraValues()));
    using var provider = services.BuildServiceProvider();

    // Act
    var handler = provider.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>().Get("Entra");

    // Assert
    Assert.Equal("client-id", handler.ClientId);
  }

  // Testa se, com host, a conferência do início vale para o primeiro login: uma fonte que muda a subseção depois do
  // início não é conferida de novo quando as opções do handler são montadas
  [Fact]
  public void AddTooarkEntraSso_WithTheSectionChangedAfterTheStart_ShouldBuildTheHandlerOptions()
  {
    // Arrange
    var configuration = Manager("Entra", EntraValues());
    var services = TooarkDependencyInjectionOpenIdTests.CreateServices();
    services.AddTooarkEntraSso(configuration);
    using var provider = services.BuildServiceProvider();
    provider.GetRequiredService<IStartupValidator>().Validate();
    configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["OpenId:Entra:ClientId"] = "outro" });

    // Act
    var exception = Record.Exception(() => provider.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>().Get("Entra"));

    // Assert
    Assert.Null(exception);
  }

  #endregion

  #region Configuration source added later

  // Testa se uma fonte de configuração adicionada depois do registro, que muda a subseção do provedor, impede o início
  // da aplicação, com a chave que mudou: o handler já foi montado com o valor anterior
  [Fact]
  public void AddTooarkEntraSso_WithAKeyChangedInASourceAddedAfterTheRegistration_ShouldThrowOnStart()
  {
    // Arrange
    var configuration = Manager("Entra", EntraValues());
    var services = TooarkDependencyInjectionOpenIdTests.CreateServices();
    services.AddTooarkEntraSso(configuration);
    configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["OpenId:Entra:ClientId"] = "outro" });

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Equal("Options.OpenId.RegistrationOnly;OpenId:Entra:ClientId", exception.Message);
  }

  // Testa se a subseção é conferida uma vez, nas opções sem nome que o início monta: a leitura com o nome do provedor,
  // que nada faz, não repete a conferência
  [Fact]
  public void AddTooarkEntraSso_WithANamedReadAfterTheSectionChanged_ShouldNotCheckTheSectionAgain()
  {
    // Arrange
    var configuration = Manager("Entra", EntraValues());
    var services = TooarkDependencyInjectionOpenIdTests.CreateServices();
    services.AddTooarkEntraSso(configuration);
    configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["OpenId:Entra:ClientId"] = "outro" });
    using var provider = services.BuildServiceProvider();

    // Act
    var exception = Record.Exception(() => provider.GetRequiredService<IOptionsMonitor<EntraOptions>>().Get("Entra"));

    // Assert
    Assert.Null(exception);
  }

  // Testa se uma fonte adicionada depois do registro, sem tocar a subseção do provedor, não impede o início
  [Fact]
  public void AddTooarkEntraSso_WithASourceAddedAfterTheRegistrationOutsideTheSection_ShouldStart()
  {
    // Arrange
    var configuration = Manager("Entra", EntraValues());
    var services = TooarkDependencyInjectionOpenIdTests.CreateServices();
    services.AddTooarkEntraSso(configuration);
    configuration.AddInMemoryCollection(new Dictionary<string, string?>
    {
      ["OpenId:Outro:ClientId"] = "outro",
      ["Logging:LogLevel:Default"] = "Warning"
    });

    // Act
    var exception = Record.Exception(() => ValidateOnStart(services));

    // Assert
    Assert.Null(exception);
  }

  #endregion

  #region Client secret

  // Testa se o segredo de um preset pode vir só de um PostConfigure das opções do handler, como um valor lido de um
  // cofre: o registro não falha, o início confere as opções finais e o handler usa o segredo
  [Fact]
  public void AddTooarkEntraSso_WithTheClientSecretOnlyInAPostConfigureOfTheHandler_ShouldStartAndUseIt()
  {
    // Arrange
    var services = TooarkDependencyInjectionOpenIdTests.CreateServices();
    services.AddTooarkEntraSso(Manager("Entra", EntraValues(includeSecret: false)));
    services.PostConfigure<OpenIdConnectOptions>("Entra", options => options.ClientSecret = "do-cofre");
    using var provider = services.BuildServiceProvider();

    // Act
    var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);
    var handler = provider.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>().Get("Entra");

    // Assert
    Assert.Null(exception);
    Assert.Equal("do-cofre", handler.ClientSecret);
  }

  // Testa se o segredo de um Configure do handler registrado antes do preset é mantido quando a seção não tem segredo,
  // e se o segredo da seção vence o desse Configure, pela ordem do sistema de options
  [Theory]
  [InlineData(false, "do-configure")]
  [InlineData(true, "client-secret")]
  public void AddTooarkEntraSso_WithAHandlerConfigureRegisteredBefore_ShouldKeepItsSecretUnlessTheSectionHasOne(bool sectionSecret, string expected)
  {
    // Arrange
    var services = TooarkDependencyInjectionOpenIdTests.CreateServices();
    services.Configure<OpenIdConnectOptions>("Entra", options => options.ClientSecret = "do-configure");
    services.AddTooarkEntraSso(Manager("Entra", EntraValues(sectionSecret)));
    using var provider = services.BuildServiceProvider();

    // Act
    provider.GetRequiredService<IStartupValidator>().Validate();
    var handler = provider.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>().Get("Entra");

    // Assert
    Assert.Equal(expected, handler.ClientSecret);
  }

  // Testa se, sem host, a falta do segredo aparece quando as opções do handler são montadas, no primeiro login
  [Fact]
  public void AddTooarkGoogleSso_WithoutClientSecretAndWithoutHost_ShouldThrowWhenTheHandlerOptionsAreBuilt()
  {
    // Arrange
    var services = TooarkDependencyInjectionOpenIdTests.CreateServices();
    services.AddTooarkGoogleSso(Manager("Google", new() { ["ClientId"] = "google-client" }));
    using var provider = services.BuildServiceProvider();
    var monitor = provider.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => monitor.Get("Google"));

    // Assert
    Assert.Equal("Options.OpenId.ClientSecretNotConfigured", exception.Message);
  }

  // Testa se o provedor genérico, que aceita o PKCE sem segredo, sobe sem segredo
  [Fact]
  public void AddTooarkOpenIdSso_WithoutClientSecret_ShouldStart()
  {
    // Arrange
    var services = TooarkDependencyInjectionOpenIdTests.CreateServices();
    services.AddTooarkOpenIdSso(Manager("Keycloak", new()
    {
      ["Authority"] = "https://idp.example.com/realms/tooark",
      ["ClientId"] = "public-client"
    }), "Keycloak");

    // Act
    var exception = Record.Exception(() => ValidateOnStart(services));

    // Assert
    Assert.Null(exception);
  }

  // Testa se o Validate dos presets, chamado fora do registro, continua exigindo o segredo no handler interativo
  [Fact]
  public void EntraOptionsValidate_OutsideTheRegistrationWithoutClientSecret_ShouldThrow()
  {
    // Arrange
    var options = new EntraOptions { TenantId = TenantId, ClientId = "client-id" };

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => options.Validate(interactive: true));

    // Assert
    Assert.Equal("Options.OpenId.ClientSecretNotConfigured", exception.Message);
  }

  #endregion
}
