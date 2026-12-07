using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Tooark.Exceptions;
using Tooark.Securities.OpenId.Injections;
using Tooark.Securities.OpenId.Internal;
using Tooark.Securities.OpenId.Options;

namespace Tooark.Tests.Securities.OpenId.Injections;

public class TooarkDependencyInjectionOpenIdTests
{
  #region Helpers

  /// <summary>
  /// Monta a configuração em memória de um provedor na subseção <c>OpenId:{nome}</c>.
  /// </summary>
  /// <param name="name">Nome do provedor.</param>
  /// <param name="values">Chaves relativas à subseção e seus valores.</param>
  /// <returns>Configuração pronta para o registro.</returns>
  internal static IConfiguration BuildConfiguration(string name, Dictionary<string, string?> values)
  {
    var settings = values.ToDictionary(pair => $"OpenId:{name}:{pair.Key}", pair => pair.Value);

    return new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
  }

  /// <summary>
  /// Configuração mínima de um provedor genérico.
  /// </summary>
  /// <param name="name">Nome do provedor.</param>
  /// <returns>Configuração com Authority, ClientId e ClientSecret.</returns>
  private static IConfiguration GenericConfiguration(string name = "Keycloak") => BuildConfiguration(name, new()
  {
    ["Authority"] = "https://idp.example.com/realms/tooark",
    ["ClientId"] = "client-id",
    ["ClientSecret"] = "client-secret"
  });

  /// <summary>
  /// Cria a coleção de serviços com o mínimo que os handlers exigem para resolver as opções.
  /// </summary>
  /// <returns>Coleção de serviços com logging.</returns>
  internal static ServiceCollection CreateServices()
  {
    var services = new ServiceCollection();
    services.AddLogging();

    return services;
  }

  /// <summary>
  /// Obtém os marcadores de caminho de retorno registrados na coleção.
  /// </summary>
  /// <param name="services">Coleção de serviços.</param>
  /// <returns>Marcadores, na ordem de registro.</returns>
  private static List<OpenIdCallbackPathMarker> PathMarkers(IServiceCollection services) => services
    .Where(descriptor => descriptor.ServiceType == typeof(OpenIdCallbackPathMarker))
    .Select(descriptor => descriptor.ImplementationInstance)
    .OfType<OpenIdCallbackPathMarker>()
    .ToList();

  #endregion

  #region SectionName / BindOptions

  // Teste para verificar o caminho da subseção do provedor
  [Fact]
  public void SectionName_ShouldPrefixWithOpenId()
  {
    // Act & Assert
    Assert.Equal("OpenId:Keycloak", TooarkDependencyInjection.SectionName("Keycloak"));
  }

  // Teste para verificar que o nome do provedor é obrigatório
  [Theory]
  [InlineData(null)]
  [InlineData("")]
  [InlineData("   ")]
  public void BindOptions_WithoutName_ShouldThrow(string? name)
  {
    // Arrange
    var configuration = GenericConfiguration();

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() =>
      TooarkDependencyInjection.BindOptions<OpenIdOptions>(configuration, name!, null, interactive: true));

    // Assert
    Assert.Contains(ex.GetErrorMessages(), message => message == "Options.OpenId.NameNotConfigured");
  }

  // Teste para verificar que a configuração é lida da subseção e o override programático vem por cima
  [Fact]
  public void BindOptions_ShouldBindSectionAndApplyConfigure()
  {
    // Arrange
    var configuration = BuildConfiguration("Keycloak", new()
    {
      ["Authority"] = "https://idp.example.com/realms/tooark",
      ["ClientId"] = "from-configuration",
      ["Scopes:0"] = "openid",
      ["Scopes:1"] = "offline_access",
      ["ClockSkewSeconds"] = "30"
    });

    // Act
    var options = TooarkDependencyInjection.BindOptions<OpenIdOptions>(
      configuration,
      "Keycloak",
      configure: options => options.ClientId = "from-code",
      interactive: true
    );

    // Assert
    Assert.Equal("https://idp.example.com/realms/tooark", options.Authority);
    Assert.Equal("from-code", options.ClientId);
    Assert.Equal(["openid", "offline_access"], options.Scopes!);
    Assert.Equal(30, options.ClockSkewSeconds);
  }

  // Teste para verificar que a validação roda no registro, não no primeiro login
  [Fact]
  public void BindOptions_WithInvalidOptions_ShouldThrow()
  {
    // Arrange - sem ClientId
    var configuration = BuildConfiguration("Keycloak", new()
    {
      ["Authority"] = "https://idp.example.com/realms/tooark"
    });

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() =>
      TooarkDependencyInjection.BindOptions<OpenIdOptions>(configuration, "Keycloak", null, interactive: true));

    // Assert
    Assert.Contains(ex.GetErrorMessages(), message => message == "Options.OpenId.ClientIdNotConfigured");
  }

  // Teste para verificar que o nome do provedor é atribuído antes da ação configure e não vem da configuração
  [Fact]
  public void BindOptions_ShouldSetNameBeforeConfigure()
  {
    // Arrange - a chave "Name" na seção não troca o nome nem é recusada pela configuração estrita
    var configuration = BuildConfiguration("Keycloak", new()
    {
      ["Authority"] = "https://idp.example.com/realms/tooark",
      ["ClientId"] = "client-id",
      ["Name"] = "Outro"
    });
    string? seen = null;

    // Act
    var options = TooarkDependencyInjection.BindOptions<OpenIdOptions>(
      configuration,
      "Keycloak",
      configure: options => seen = options.Name,
      interactive: true
    );

    // Assert
    Assert.Equal("Keycloak", seen);
    Assert.Equal("Keycloak", options.Name);
    Assert.Equal("/signin-keycloak", options.ResolveCallbackPath());
  }

  #endregion

  #region AddTooarkOpenIdSso

  // Teste para verificar que o login interativo registra o esquema, o cookie e os padrões
  [Fact]
  public async Task AddTooarkOpenIdSso_ShouldRegisterSchemeCookieAndDefaults()
  {
    // Arrange
    var services = CreateServices();

    // Act
    services.AddTooarkOpenIdSso(GenericConfiguration(), "Keycloak");
    using var provider = services.BuildServiceProvider();
    var schemes = provider.GetRequiredService<IAuthenticationSchemeProvider>();
    var authentication = provider.GetRequiredService<IOptions<AuthenticationOptions>>().Value;
    var oidc = provider.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>().Get("Keycloak");

    // Assert - esquemas
    var scheme = await schemes.GetSchemeAsync("Keycloak");
    Assert.NotNull(scheme);
    Assert.Equal("Keycloak", scheme.DisplayName);
    Assert.Equal(typeof(OpenIdConnectHandler), scheme.HandlerType);
    Assert.NotNull(await schemes.GetSchemeAsync(CookieAuthenticationDefaults.AuthenticationScheme));
    Assert.Equal(CookieAuthenticationDefaults.AuthenticationScheme, authentication.DefaultScheme);
    Assert.Equal("Keycloak", authentication.DefaultChallengeScheme);

    // Assert - handler
    Assert.Equal("https://idp.example.com/realms/tooark", oidc.Authority);
    Assert.Equal("client-id", oidc.ClientId);
    Assert.Equal("client-secret", oidc.ClientSecret);
    Assert.Equal(OpenIdConnectResponseType.Code, oidc.ResponseType);
    Assert.True(oidc.UsePkce);
    Assert.False(oidc.MapInboundClaims);
    Assert.Equal(CookieAuthenticationDefaults.AuthenticationScheme, oidc.SignInScheme);

    // Assert - caminhos derivados do nome do esquema
    Assert.Equal("/signin-keycloak", oidc.CallbackPath.Value);
    Assert.Equal("/signout-callback-keycloak", oidc.SignedOutCallbackPath.Value);
    Assert.Equal("/signout-keycloak", oidc.RemoteSignOutPath.Value);
  }

  // Teste para verificar que os caminhos informados na configuração chegam ao handler
  [Fact]
  public void AddTooarkOpenIdSso_WithConfiguredPaths_ShouldUseThem()
  {
    // Arrange
    var services = CreateServices();
    var configuration = BuildConfiguration("Keycloak", new()
    {
      ["Authority"] = "https://idp.example.com/realms/tooark",
      ["ClientId"] = "client-id",
      ["CallbackPath"] = "/signin-oidc",
      ["SignedOutCallbackPath"] = "/signout-callback-oidc",
      ["RemoteSignOutPath"] = "/signout-oidc"
    });

    // Act
    services.AddTooarkOpenIdSso(configuration, "Keycloak");
    using var provider = services.BuildServiceProvider();
    var oidc = provider.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>().Get("Keycloak");

    // Assert
    Assert.Equal("/signin-oidc", oidc.CallbackPath.Value);
    Assert.Equal("/signout-callback-oidc", oidc.SignedOutCallbackPath.Value);
    Assert.Equal("/signout-oidc", oidc.RemoteSignOutPath.Value);
  }

  // Teste para verificar que o nome de exibição configurado é usado no esquema
  [Fact]
  public async Task AddTooarkOpenIdSso_WithDisplayName_ShouldUseIt()
  {
    // Arrange
    var services = CreateServices();

    // Act
    services.AddTooarkOpenIdSso(GenericConfiguration(), "Keycloak", options => options.DisplayName = "Keycloak Corporativo");
    using var provider = services.BuildServiceProvider();
    var scheme = await provider.GetRequiredService<IAuthenticationSchemeProvider>().GetSchemeAsync("Keycloak");

    // Assert
    Assert.NotNull(scheme);
    Assert.Equal("Keycloak Corporativo", scheme.DisplayName);
  }

  // Teste para verificar que dois provedores compartilham um único cookie e o primeiro define o desafio padrão
  [Fact]
  public async Task AddTooarkOpenIdSso_WithTwoProviders_ShouldRegisterCookieOnce()
  {
    // Arrange
    var services = CreateServices();

    // Act
    services.AddTooarkOpenIdSso(GenericConfiguration("Primeiro"), "Primeiro");
    services.AddTooarkOpenIdSso(GenericConfiguration("Segundo"), "Segundo");
    using var provider = services.BuildServiceProvider();
    var schemes = provider.GetRequiredService<IAuthenticationSchemeProvider>();
    var authentication = provider.GetRequiredService<IOptions<AuthenticationOptions>>().Value;

    // Assert - um segundo AddCookie lançaria "Scheme already exists" ao construir as opções
    var all = (await schemes.GetAllSchemesAsync()).Select(scheme => scheme.Name).ToList();
    Assert.Contains("Primeiro", all);
    Assert.Contains("Segundo", all);
    Assert.Single(all, name => name == CookieAuthenticationDefaults.AuthenticationScheme);
    Assert.Equal("Primeiro", authentication.DefaultChallengeScheme);

    // Assert - cada handler responde nos próprios caminhos
    var options = provider.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>();
    Assert.Equal("/signin-primeiro", options.Get("Primeiro").CallbackPath.Value);
    Assert.Equal("/signin-segundo", options.Get("Segundo").CallbackPath.Value);
  }

  // Teste para verificar que dois provedores com o mesmo caminho informado falham no registro
  [Fact]
  public void AddTooarkOpenIdSso_WithTwoProvidersOnSameCallbackPath_ShouldThrow()
  {
    // Arrange
    var services = CreateServices();
    services.AddTooarkOpenIdSso(GenericConfiguration("Primeiro"), "Primeiro", options => options.CallbackPath = "/signin-oidc");

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() =>
      services.AddTooarkOpenIdSso(GenericConfiguration("Segundo"), "Segundo", options => options.CallbackPath = "/signin-oidc"));

    // Assert
    Assert.Contains(ex.GetErrorMessages(), message => message == "Options.OpenId.CallbackPath.Duplicate;/signin-oidc;Primeiro");
  }

  // Teste para verificar que a comparação ignora maiúsculas e cruza os três tipos de caminho
  [Fact]
  public void AddTooarkOpenIdSso_WithPathOfAnotherKind_ShouldThrow()
  {
    // Arrange - o logout remoto do primeiro cai no retorno do login do segundo
    var services = CreateServices();
    services.AddTooarkOpenIdSso(GenericConfiguration("Primeiro"), "Primeiro", options => options.RemoteSignOutPath = "/auth/Retorno");

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() =>
      services.AddTooarkOpenIdSso(GenericConfiguration("Segundo"), "Segundo", options => options.CallbackPath = "/auth/retorno"));

    // Assert
    Assert.Contains(ex.GetErrorMessages(), message => message == "Options.OpenId.CallbackPath.Duplicate;/auth/retorno;Primeiro");
  }

  // Teste para verificar que um caminho informado que coincide com o derivado de outro provedor também falha
  [Fact]
  public void AddTooarkOpenIdSso_WithExplicitPathEqualToDerived_ShouldThrow()
  {
    // Arrange
    var services = CreateServices();
    services.AddTooarkOpenIdSso(GenericConfiguration("Entra"), "Entra");

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() =>
      services.AddTooarkOpenIdSso(GenericConfiguration("Corp"), "Corp", options => options.CallbackPath = "/signin-entra"));

    // Assert
    Assert.Contains(ex.GetErrorMessages(), message => message == "Options.OpenId.CallbackPath.Duplicate;/signin-entra;Entra");
  }

  // Teste para verificar que dois caminhos iguais no mesmo provedor também falham
  [Fact]
  public void AddTooarkOpenIdSso_WithSamePathTwiceInOneProvider_ShouldThrow()
  {
    // Arrange
    var services = CreateServices();

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() =>
      services.AddTooarkOpenIdSso(GenericConfiguration(), "Keycloak", options =>
      {
        options.CallbackPath = "/auth";
        options.SignedOutCallbackPath = "/auth";
      }));

    // Assert
    Assert.Contains(ex.GetErrorMessages(), message => message == "Options.OpenId.CallbackPath.Duplicate;/auth;Keycloak");
  }

  // Teste para verificar que o provedor recusado não deixa marcadores para trás
  [Fact]
  public void AddTooarkOpenIdSso_WhenRejected_ShouldNotLeaveMarkers()
  {
    // Arrange
    var services = CreateServices();
    services.AddTooarkOpenIdSso(GenericConfiguration("Primeiro"), "Primeiro");

    // Act - o segundo colide só no último caminho; os dois primeiros não podem ficar registrados
    Assert.Throws<InternalServerErrorException>(() =>
      services.AddTooarkOpenIdSso(GenericConfiguration("Segundo"), "Segundo", options => options.RemoteSignOutPath = "/signin-primeiro"));

    // Assert
    var markers = PathMarkers(services);
    Assert.Equal(3, markers.Count);
    Assert.All(markers, marker => Assert.Equal("Primeiro", marker.Scheme));
  }

  // Teste para verificar que um nome que não cabe no caminho falha no registro do login interativo
  [Fact]
  public void AddTooarkOpenIdSso_WithNameInvalidForPath_ShouldThrow()
  {
    // Arrange
    var services = CreateServices();

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() =>
      services.AddTooarkOpenIdSso(GenericConfiguration("Entra Corp"), "Entra Corp"));

    // Assert
    Assert.Contains(ex.GetErrorMessages(), message => message == "Options.OpenId.Name.Invalid;Entra Corp");
  }

  // Teste para verificar que um SignInScheme próprio dispensa o cookie do pacote
  [Fact]
  public async Task AddTooarkOpenIdSso_WithSignInScheme_ShouldNotRegisterCookie()
  {
    // Arrange
    var services = CreateServices();
    services.AddAuthentication().AddCookie("AppCookie");

    // Act
    services.AddTooarkOpenIdSso(GenericConfiguration(), "Keycloak", options => options.SignInScheme = "AppCookie");
    using var provider = services.BuildServiceProvider();
    var schemes = provider.GetRequiredService<IAuthenticationSchemeProvider>();
    var authentication = provider.GetRequiredService<IOptions<AuthenticationOptions>>().Value;
    var oidc = provider.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>().Get("Keycloak");

    // Assert
    Assert.Null(await schemes.GetSchemeAsync(CookieAuthenticationDefaults.AuthenticationScheme));
    Assert.NotNull(await schemes.GetSchemeAsync("AppCookie"));
    Assert.Equal("AppCookie", authentication.DefaultScheme);
    Assert.Equal("AppCookie", oidc.SignInScheme);
  }

  // Teste para verificar que os esquemas padrão definidos pela aplicação são preservados
  [Fact]
  public void AddTooarkOpenIdSso_WhenDefaultsAlreadySet_ShouldPreserveThem()
  {
    // Arrange
    var services = CreateServices();
    services.AddAuthentication(options =>
    {
      options.DefaultScheme = "Custom";
      options.DefaultChallengeScheme = "CustomChallenge";
    });

    // Act
    services.AddTooarkOpenIdSso(GenericConfiguration(), "Keycloak");
    using var provider = services.BuildServiceProvider();
    var authentication = provider.GetRequiredService<IOptions<AuthenticationOptions>>().Value;

    // Assert
    Assert.Equal("Custom", authentication.DefaultScheme);
    Assert.Equal("CustomChallenge", authentication.DefaultChallengeScheme);
  }

  // Teste para verificar que configuração inválida falha no registro
  [Fact]
  public void AddTooarkOpenIdSso_WithInvalidConfiguration_ShouldThrowAtRegistration()
  {
    // Arrange
    var services = CreateServices();
    var configuration = BuildConfiguration("Keycloak", new() { ["ClientId"] = "client-id" });

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => services.AddTooarkOpenIdSso(configuration, "Keycloak"));

    // Assert
    Assert.Contains(ex.GetErrorMessages(), message => message == "Options.OpenId.AuthorityNotConfigured");
  }

  // Teste para verificar que uma subclasse de opções pode ser usada como preset próprio
  [Fact]
  public void AddTooarkOpenIdSso_WithCustomOptions_ShouldUseSubclass()
  {
    // Arrange
    var services = CreateServices();
    var configuration = BuildConfiguration("Custom", new()
    {
      ["Realm"] = "tooark",
      ["ClientId"] = "client-id"
    });

    // Act
    services.AddTooarkOpenIdSso<CustomProviderOptions>(configuration, "Custom");
    using var provider = services.BuildServiceProvider();
    var oidc = provider.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>().Get("Custom");

    // Assert
    Assert.Equal("https://custom.example.com/realms/tooark", oidc.Authority);
    Assert.Equal("Custom Provider", (oidc.Events as CustomProviderOptions.MarkerEvents)?.Origin);
  }

  #endregion

  #region AddTooarkOpenIdBearer

  // Teste para verificar que a validação de token registra o esquema como padrão e aplica os padrões
  [Fact]
  public async Task AddTooarkOpenIdBearer_ShouldRegisterSchemeAndDefaults()
  {
    // Arrange
    var services = CreateServices();

    // Act
    services.AddTooarkOpenIdBearer(GenericConfiguration(), "Keycloak");
    using var provider = services.BuildServiceProvider();
    var schemes = provider.GetRequiredService<IAuthenticationSchemeProvider>();
    var authentication = provider.GetRequiredService<IOptions<AuthenticationOptions>>().Value;
    var jwt = provider.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>().Get("Keycloak");

    // Assert
    var scheme = await schemes.GetSchemeAsync("Keycloak");
    Assert.NotNull(scheme);
    Assert.Equal(typeof(JwtBearerHandler), scheme.HandlerType);
    Assert.Null(await schemes.GetSchemeAsync(CookieAuthenticationDefaults.AuthenticationScheme));
    Assert.Equal("Keycloak", authentication.DefaultScheme);
    Assert.Equal("https://idp.example.com/realms/tooark", jwt.Authority);
    Assert.False(jwt.MapInboundClaims);
    Assert.Equal(["client-id"], jwt.TokenValidationParameters.ValidAudiences);
  }

  // Teste para verificar que login interativo e validação de token convivem com nomes diferentes
  [Fact]
  public async Task AddTooarkOpenIdSsoAndBearer_WithDifferentNames_ShouldCoexist()
  {
    // Arrange
    var services = CreateServices();

    // Act
    services.AddTooarkOpenIdSso(GenericConfiguration("Web"), "Web");
    services.AddTooarkOpenIdBearer(GenericConfiguration("Api"), "Api");
    using var provider = services.BuildServiceProvider();
    var schemes = provider.GetRequiredService<IAuthenticationSchemeProvider>();
    var authentication = provider.GetRequiredService<IOptions<AuthenticationOptions>>().Value;

    // Assert - o primeiro registrado define os padrões
    Assert.NotNull(await schemes.GetSchemeAsync("Web"));
    Assert.NotNull(await schemes.GetSchemeAsync("Api"));
    Assert.Equal(CookieAuthenticationDefaults.AuthenticationScheme, authentication.DefaultScheme);
    Assert.Equal("Web", authentication.DefaultChallengeScheme);
  }

  // Teste para verificar que o handler de API não entra na conferência de caminhos
  [Fact]
  public void AddTooarkOpenIdSsoAndBearer_WithSameName_ShouldNotReportDuplicatePath()
  {
    // Arrange
    var services = CreateServices();
    var configuration = GenericConfiguration();

    // Act - o JwtBearer não tem caminhos de retorno e não deixa marcador, nem com caminhos na mesma seção
    services.AddTooarkOpenIdSso(configuration, "Keycloak");
    services.AddTooarkOpenIdBearer(configuration, "Keycloak", options => options.CallbackPath = "/signin-keycloak");

    // Assert
    Assert.Equal(3, PathMarkers(services).Count);
  }

  // Teste para documentar que o ASP.NET Core recusa dois handlers com o mesmo nome de esquema, com ou sem Tooark
  [Fact]
  public async Task AddTooarkOpenIdSsoAndBearer_WithSameName_SchemeIsRejectedByAspNetCore()
  {
    // Arrange
    var services = CreateServices();
    var configuration = GenericConfiguration();
    services.AddTooarkOpenIdSso(configuration, "Keycloak");
    services.AddTooarkOpenIdBearer(configuration, "Keycloak");
    using var provider = services.BuildServiceProvider();

    // Act - o site e a API usam nomes diferentes (veja o exemplo do BFF no README)
    var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
      provider.GetRequiredService<IAuthenticationSchemeProvider>().GetSchemeAsync("Keycloak"));

    // Assert
    Assert.Contains("Scheme already exists", ex.Message);
  }

  // Teste para verificar que o override programático chega ao handler de API
  [Fact]
  public void AddTooarkOpenIdBearer_WithConfigure_ShouldApplyOverrides()
  {
    // Arrange
    var services = CreateServices();

    // Act
    services.AddTooarkOpenIdBearer(GenericConfiguration(), "Keycloak", options =>
    {
      options.ValidAudiences = ["api-a", "api-b"];
      options.ConfigureJwtBearer = jwt => jwt.Challenge = "Bearer realm=\"tooark\"";
    });
    using var provider = services.BuildServiceProvider();
    var jwt = provider.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>().Get("Keycloak");

    // Assert
    Assert.Equal(["api-a", "api-b"], jwt.TokenValidationParameters.ValidAudiences);
    Assert.Equal("Bearer realm=\"tooark\"", jwt.Challenge);
  }

  #endregion

  #region Custom Provider

  /// <summary>
  /// Preset de exemplo: deriva a Authority de um realm e marca os eventos para o teste reconhecer.
  /// </summary>
  public class CustomProviderOptions : OpenIdOptions
  {
    /// <summary>
    /// Eventos marcados com a origem, para o teste confirmar que o preset configurou o handler.
    /// </summary>
    public class MarkerEvents : OpenIdConnectEvents
    {
      /// <summary>
      /// Origem da configuração.
      /// </summary>
      public string Origin { get; init; } = string.Empty;
    }

    /// <summary>
    /// Realm do provedor.
    /// </summary>
    public string? Realm { get; set; }

    /// <summary>
    /// Authority derivada do realm.
    /// </summary>
    public override string? Authority
    {
      get => base.Authority ?? (Realm is null ? null : $"https://custom.example.com/realms/{Realm}");
      set => base.Authority = value;
    }

    /// <summary>
    /// Marca os eventos do handler.
    /// </summary>
    /// <param name="target">Opções do handler.</param>
    public override void ConfigureHandler(OpenIdConnectOptions target)
    {
      base.ConfigureHandler(target);
      target.Events = new MarkerEvents { Origin = "Custom Provider" };
    }
  }

  #endregion
}
