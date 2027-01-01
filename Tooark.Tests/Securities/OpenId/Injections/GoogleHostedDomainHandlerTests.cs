using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Tooark.Securities.OpenId.Injections;
using JwtMessageContext = Microsoft.AspNetCore.Authentication.JwtBearer.TokenValidatedContext;
using OidcMessageContext = Microsoft.AspNetCore.Authentication.OpenIdConnect.TokenValidatedContext;

namespace Tooark.Tests.Securities.OpenId.Injections;

// A restrição do HostedDomain, de ponta a ponta, pelos handlers do ASP.NET Core
public class GoogleHostedDomainHandlerTests
{
  private const string ClientId = "client-id.apps.googleusercontent.com";
  private const string Refused = "OpenId.HostedDomain.Invalid";

  private static readonly RsaSecurityKey Key = new(RSA.Create(2048)) { KeyId = "chave" };

  // As formas de a aplicação informar os próprios eventos, dentro e fora do callback do pacote
  public static TheoryData<string> Customizations =>
  [
    "nenhuma",
    "EventsType no callback",
    "EventsType no PostConfigure",
    "classe que não chama a base",
    "OnTokenValidated no PostConfigure",
    "OnTokenValidated no Configure de antes",
    "OnTokenValidated no Configure de depois",
    "OnTokenValidated no ConfigureAll"
  ];

  // Testa se a API aceita só a conta do domínio, qualquer que seja o jeito de a aplicação informar os eventos
  [Theory]
  [MemberData(nameof(Customizations))]
  public async Task Bearer_ShouldAcceptOnlyTheHostedDomain(string customization)
  {
    // Arrange
    using var provider = BuildBearer(customization);

    // Act
    var own = await AuthenticateAsync(provider, CreateToken("tooark.com"));
    var other = await AuthenticateAsync(provider, CreateToken("outro.com"));
    var personal = await AuthenticateAsync(provider, CreateToken(null));

    // Assert
    Assert.True(own.Succeeded, own.Failure?.Message);
    Assert.Equal(Refused, Assert.IsType<AuthenticationFailureException>(other.Failure).Message);
    Assert.Equal(Refused, Assert.IsType<AuthenticationFailureException>(personal.Failure).Message);
  }

  // Testa o mesmo no login interativo, do desafio ao retorno do provedor
  [Theory]
  [MemberData(nameof(Customizations))]
  public async Task Sso_ShouldAcceptOnlyTheHostedDomain(string customization)
  {
    // Arrange
    using var provider = BuildSso(customization, out var backchannel);

    // Act
    var own = await SignInAsync(provider, backchannel, "tooark.com");
    var other = await SignInAsync(provider, backchannel, "outro.com");
    var personal = await SignInAsync(provider, backchannel, null);

    // Assert - a exceção que chega à aplicação é a mesma de quando a recusa era só do evento
    Assert.Null(own);
    Assert.Equal(Refused, Assert.IsType<AuthenticationFailureException>(other).Message);
    Assert.Equal(Refused, Assert.IsType<AuthenticationFailureException>(personal).Message);
  }

  // Testa se o token vencido, ou de outro destinatário, continua recusado pelo próprio motivo, e não pelo domínio
  [Theory]
  [InlineData("outra-aplicacao", 30, typeof(SecurityTokenInvalidAudienceException))]
  [InlineData(ClientId, -30, typeof(SecurityTokenExpiredException))]
  public async Task Bearer_ShouldKeepTheReason_WhenTheTokenIsInvalid(string audience, int expiresInMinutes, Type expected)
  {
    // Arrange
    using var provider = BuildBearer("nenhuma");

    // Act
    var result = await AuthenticateAsync(provider, CreateToken("outro.com", audience, expiresInMinutes));

    // Assert
    Assert.IsType(expected, result.Failure);
  }

  // Testa se a conferência do tipo do token, da aplicação ou a padrão, continua valendo com o domínio aceito
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task Bearer_ShouldKeepTheTokenTypeValidation(bool validator)
  {
    // Arrange
    using var provider = BuildBearer("nenhuma", jwt =>
    {
      if (validator)
      {
        jwt.TokenValidationParameters.TypeValidator = (type, _, _) => throw new SecurityTokenInvalidTypeException(type);
      }
      else
      {
        jwt.TokenValidationParameters.ValidTypes = ["at+jwt"];
      }
    });

    // Act
    var result = await AuthenticateAsync(provider, CreateToken("tooark.com"));

    // Assert
    Assert.IsType<SecurityTokenInvalidTypeException>(result.Failure);
  }

  // Testa se a conferência vale com os validadores antigos, que entregam o token em outro tipo
  [Theory]
  [InlineData("tooark.com", true)]
  [InlineData("outro.com", false)]
  public async Task Bearer_ShouldCheckTheHostedDomain_WithTheLegacyValidators(string hostedDomain, bool accepted)
  {
    // Arrange
    using var provider = BuildBearer("EventsType no callback", jwt => jwt.UseSecurityTokenValidators = true);

    // Act
    var result = await AuthenticateAsync(provider, CreateToken(hostedDomain));

    // Assert
    Assert.Equal(accepted, result.Succeeded);
  }

  // Testa se, com os parâmetros de validação substituídos depois do registro, a recusa pelo evento continua valendo
  [Fact]
  public async Task Bearer_ShouldRefuse_WhenTheValidationParametersAreReplaced()
  {
    // Arrange
    using var provider = BuildBearer("nenhuma", after: services => services.PostConfigure<JwtBearerOptions>("Google", jwt =>
      jwt.TokenValidationParameters = new TokenValidationParameters { ValidAudience = ClientId, ValidIssuer = "https://accounts.google.com" }));

    // Act
    var result = await AuthenticateAsync(provider, CreateToken("outro.com"));

    // Assert
    Assert.Equal(Refused, result.Failure?.Message);
  }

  #region Helpers

  // Monta a API com os eventos informados do jeito pedido
  private static ServiceProvider BuildBearer(string customization, Action<JwtBearerOptions>? callback = null, Action<IServiceCollection>? after = null)
  {
    static Task Accept(JwtMessageContext _) => Task.CompletedTask;

    var services = TooarkDependencyInjectionOpenIdTests.CreateServices();
    services.AddScoped<BearerEvents>();

    if (customization == "OnTokenValidated no Configure de antes")
    {
      services.Configure<JwtBearerOptions>("Google", jwt => jwt.Events = new JwtBearerEvents { OnTokenValidated = Accept });
    }

    services.AddTooarkGoogleBearer(CreateConfiguration(), configure: options => options.ConfigureJwtBearer = jwt =>
    {
      jwt.Configuration = CreateProviderConfiguration();
      callback?.Invoke(jwt);

      switch (customization)
      {
        case "EventsType no callback": jwt.EventsType = typeof(BearerEvents); break;
        case "classe que não chama a base": jwt.Events = new BearerEvents(); break;
      }
    });

    switch (customization)
    {
      case "EventsType no PostConfigure": services.PostConfigure<JwtBearerOptions>("Google", jwt => jwt.EventsType = typeof(BearerEvents)); break;
      case "OnTokenValidated no PostConfigure": services.PostConfigure<JwtBearerOptions>("Google", jwt => jwt.Events.OnTokenValidated = Accept); break;
      case "OnTokenValidated no Configure de depois": services.Configure<JwtBearerOptions>("Google", jwt => jwt.Events.OnTokenValidated = Accept); break;
      case "OnTokenValidated no ConfigureAll": services.ConfigureAll<JwtBearerOptions>(jwt => (jwt.Events ??= new JwtBearerEvents()).OnTokenValidated = Accept); break;
    }

    after?.Invoke(services);

    return services.BuildServiceProvider();
  }

  // Monta o login com os eventos informados do jeito pedido e o canal de troca do código em memória
  private static ServiceProvider BuildSso(string customization, out Backchannel backchannel)
  {
    static Task Accept(OidcMessageContext _) => Task.CompletedTask;

    var handler = backchannel = new Backchannel();
    var services = TooarkDependencyInjectionOpenIdTests.CreateServices();
    services.AddDataProtection().UseEphemeralDataProtectionProvider();
    services.AddScoped<SsoEvents>();

    if (customization == "OnTokenValidated no Configure de antes")
    {
      services.Configure<OpenIdConnectOptions>("Google", oidc => oidc.Events.OnTokenValidated = Accept);
    }

    services.AddTooarkGoogleSso(CreateConfiguration(), configure: options => options.ConfigureOpenIdConnect = oidc =>
    {
      oidc.Configuration = CreateProviderConfiguration();
      oidc.BackchannelHttpHandler = handler;

      switch (customization)
      {
        case "EventsType no callback": oidc.EventsType = typeof(SsoEvents); break;
        case "classe que não chama a base": oidc.Events = new SsoEvents(); break;
      }
    });

    switch (customization)
    {
      case "EventsType no PostConfigure": services.PostConfigure<OpenIdConnectOptions>("Google", oidc => oidc.EventsType = typeof(SsoEvents)); break;
      case "OnTokenValidated no PostConfigure": services.PostConfigure<OpenIdConnectOptions>("Google", oidc => oidc.Events.OnTokenValidated = Accept); break;
      case "OnTokenValidated no Configure de depois": services.Configure<OpenIdConnectOptions>("Google", oidc => oidc.Events.OnTokenValidated = Accept); break;
      case "OnTokenValidated no ConfigureAll": services.ConfigureAll<OpenIdConnectOptions>(oidc => oidc.Events.OnTokenValidated = Accept); break;
    }

    return services.BuildServiceProvider();
  }

  private static Microsoft.Extensions.Configuration.IConfiguration CreateConfiguration() =>
    TooarkDependencyInjectionOpenIdTests.BuildConfiguration("Google", new Dictionary<string, string?>
    {
      ["ClientId"] = ClientId,
      ["ClientSecret"] = "client-secret",
      ["CallbackPath"] = "/signin-google",
      ["HostedDomain"] = "tooark.com"
    });

  // O documento de descoberta, sem ir à rede
  private static OpenIdConnectConfiguration CreateProviderConfiguration() => new()
  {
    Issuer = "https://accounts.google.com",
    AuthorizationEndpoint = "https://accounts.google.test/authorize",
    TokenEndpoint = "https://accounts.google.test/token",
    SigningKeys = { Key }
  };

  private static string CreateToken(string? hostedDomain, string audience = ClientId, int expiresInMinutes = 30, string? nonce = null)
  {
    var claims = new Dictionary<string, object> { ["sub"] = "1", ["email"] = "ana@example.com" };

    if (hostedDomain is not null)
    {
      claims["hd"] = hostedDomain;
    }

    if (nonce is not null)
    {
      claims["nonce"] = nonce;
    }

    return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
    {
      Issuer = "https://accounts.google.com",
      Audience = audience,
      Claims = claims,
      NotBefore = DateTime.UtcNow.AddHours(-1),
      Expires = DateTime.UtcNow.AddMinutes(expiresInMinutes),
      SigningCredentials = new SigningCredentials(Key, SecurityAlgorithms.RsaSha256)
    });
  }

  // Autentica uma chamada à API com o token informado
  private static async Task<AuthenticateResult> AuthenticateAsync(ServiceProvider provider, string token)
  {
    await using var scope = provider.CreateAsyncScope();
    var context = CreateContext(scope, "/api/pedidos");
    context.Request.Headers.Authorization = $"Bearer {token}";

    return await context.AuthenticateAsync("Google");
  }

  // Faz o desafio e o retorno do provedor, e devolve a falha que chega à aplicação
  private static async Task<Exception?> SignInAsync(ServiceProvider provider, Backchannel backchannel, string? hostedDomain)
  {
    // Um escopo por requisição, porque o handler é guardado no escopo com a requisição dele
    await using var challengeScope = provider.CreateAsyncScope();
    await using var callbackScope = provider.CreateAsyncScope();
    var challenge = CreateContext(challengeScope, "/");
    await challenge.ChallengeAsync("Google");
    var query = QueryHelpers.ParseQuery(new Uri(challenge.Response.Headers.Location.ToString()).Query);
    backchannel.IdToken = CreateToken(hostedDomain, nonce: query["nonce"]);

    var callback = CreateContext(callbackScope, "/signin-google");
    callback.Request.QueryString = QueryString.Create("code", "codigo").Add("state", query["state"].ToString());
    callback.Request.Headers.Cookie = string.Join("; ", challenge.Response.Headers.SetCookie.Select(cookie => cookie!.Split(';')[0]));

    var handler = await callbackScope.ServiceProvider.GetRequiredService<IAuthenticationHandlerProvider>().GetHandlerAsync(callback, "Google");

    try
    {
      Assert.True(await ((IAuthenticationRequestHandler)handler!).HandleRequestAsync());
      Assert.Equal("/", callback.Response.Headers.Location);

      return null;
    }
    catch (AuthenticationFailureException exception)
    {
      return exception.InnerException;
    }
  }

  private static DefaultHttpContext CreateContext(IServiceScope scope, string path)
  {
    var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
    context.Request.Scheme = "https";
    context.Request.Host = new HostString("app.test");
    context.Request.Path = path;
    context.Request.Method = HttpMethods.Get;

    return context;
  }

  // Eventos da aplicação que não chamam a base, como faz quem só quer registrar o login
  private sealed class BearerEvents : JwtBearerEvents
  {
    public override Task TokenValidated(JwtMessageContext context) => Task.CompletedTask;
  }

  private sealed class SsoEvents : OpenIdConnectEvents
  {
    public override Task TokenValidated(OidcMessageContext context) => Task.CompletedTask;
  }

  // Responde à troca do código com o token do teste
  private sealed class Backchannel : HttpMessageHandler
  {
    public string IdToken { get; set; } = string.Empty;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
      Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
      {
        Content = new StringContent(JsonSerializer.Serialize(new { id_token = IdToken, access_token = "acesso", token_type = "Bearer" }), Encoding.UTF8, "application/json")
      });
  }

  #endregion
}
