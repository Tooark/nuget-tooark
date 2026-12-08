using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Tooark.Exceptions;
using Tooark.Securities.Dtos;
using Tooark.Securities.Injections;
using Tooark.Securities.Interfaces;
using Tooark.Securities.Options;

namespace Tooark.Tests.Securities.Injections;

public class TooarkDependencyInjectionJwtBearerTests
{
  #region Helpers

  // Coleção de serviços com logging, como a aplicação tem
  private static ServiceCollection CreateServices()
  {
    var services = new ServiceCollection();
    services.AddLogging();

    return services;
  }

  // Configuração simétrica da seção Jwt
  private static IConfiguration SymmetricConfiguration(Dictionary<string, string?>? extra = null)
  {
    var settings = new Dictionary<string, string?>
    {
      { $"{JwtOptions.Section}:Algorithm", "HS256" },
      { $"{JwtOptions.Section}:Secret", "mysupersecretkey1234567890ABCDEF" },
      { $"{JwtOptions.Section}:Issuer", "TestIssuer" },
      { $"{JwtOptions.Section}:Audience", "TestAudience" },
      { $"{JwtOptions.Section}:ExpirationTime", "10" }
    };

    foreach (var (key, value) in extra ?? [])
    {
      settings[key] = value;
    }

    return new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
  }

  // Configuração ES256 só com a chave privada: emite, mas não valida
  private static IConfiguration PrivateOnlyConfiguration()
  {
    using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    return new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      { $"{JwtOptions.Section}:Algorithm", "ES256" },
      { $"{JwtOptions.Section}:PrivateKey", Convert.ToBase64String(ecdsa.ExportPkcs8PrivateKey()) }
    }).Build();
  }

  // Roda a validação do início da aplicação, como o host faz ao subir
  private static void ValidateOnStart(IServiceCollection services)
  {
    using var provider = services.BuildServiceProvider();
    provider.GetRequiredService<IStartupValidator>().Validate();
  }

  // Seção HS256 sem o segredo, que a aplicação informa à parte, como um valor lido de um cofre
  private static IConfiguration SectionWithoutSecret() => new ConfigurationBuilder()
    .AddInMemoryCollection(new Dictionary<string, string?>
    {
      { $"{JwtOptions.Section}:Algorithm", "HS256" },
      { $"{JwtOptions.Section}:Issuer", "TestIssuer" },
      { $"{JwtOptions.Section}:Audience", "TestAudience" }
    })
    .Build();

  #endregion

  // Testa se o esquema Bearer é registrado como padrão, com a chave e os parâmetros das opções Jwt
  [Fact]
  public async Task AddTooarkJwtBearer_ShouldRegisterBearerScheme_WithJwtOptions()
  {
    // Arrange
    var services = CreateServices();

    // Act
    services.AddTooarkJwtBearer(SymmetricConfiguration());
    using var provider = services.BuildServiceProvider();
    var schemes = provider.GetRequiredService<IAuthenticationSchemeProvider>();
    var authentication = provider.GetRequiredService<IOptions<AuthenticationOptions>>().Value;
    var bearer = provider.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>().Get(JwtBearerDefaults.AuthenticationScheme);

    // Assert
    var scheme = await schemes.GetSchemeAsync(JwtBearerDefaults.AuthenticationScheme);
    Assert.NotNull(scheme);
    Assert.Equal(typeof(JwtBearerHandler), scheme.HandlerType);
    Assert.Equal(JwtBearerDefaults.AuthenticationScheme, authentication.DefaultScheme);
    Assert.False(bearer.MapInboundClaims);
    Assert.NotNull(bearer.TokenValidationParameters.IssuerSigningKey);
    Assert.Equal("TestIssuer", bearer.TokenValidationParameters.ValidIssuer);
    Assert.Equal("TestAudience", bearer.TokenValidationParameters.ValidAudience);
    Assert.True(bearer.TokenValidationParameters.ValidateIssuer);
    Assert.True(bearer.TokenValidationParameters.ValidateAudience);
    Assert.True(bearer.TokenValidationParameters.ValidateLifetime);
    Assert.Equal(TimeSpan.Zero, bearer.TokenValidationParameters.ClockSkew);
  }

  // Testa se um token emitido pelo JwtTokenService passa nos parâmetros do handler, e um de outra chave não
  [Fact]
  public async Task AddTooarkJwtBearer_ShouldAcceptTokensFromJwtTokenService()
  {
    // Arrange
    var services = CreateServices();
    var configuration = SymmetricConfiguration();
    services.AddTooarkJwtToken(configuration);
    services.AddTooarkJwtBearer(configuration);
    using var provider = services.BuildServiceProvider();
    var tokenService = provider.GetRequiredService<IJwtTokenService>();
    var bearer = provider.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>().Get(JwtBearerDefaults.AuthenticationScheme);
    var handler = new JsonWebTokenHandler();

    var otherServices = CreateServices();
    otherServices.AddTooarkJwtToken(SymmetricConfiguration(new Dictionary<string, string?>
    {
      { $"{JwtOptions.Section}:Secret", "anothersecretkey1234567890ABCDEF" }
    }));
    using var otherProvider = otherServices.BuildServiceProvider();
    var otherToken = otherProvider.GetRequiredService<IJwtTokenService>().Create(new JwtTokenDto("1", "ana", "7"));

    // Act
    var valid = await handler.ValidateTokenAsync(tokenService.Create(new JwtTokenDto("1", "ana", "7")), bearer.TokenValidationParameters);
    var invalid = await handler.ValidateTokenAsync(otherToken, bearer.TokenValidationParameters);

    // Assert
    Assert.True(valid.IsValid);
    Assert.Equal("1", valid.Claims["sub"]);
    Assert.False(invalid.IsValid);
  }

  // Testa se um esquema padrão já definido pela aplicação é preservado
  [Fact]
  public void AddTooarkJwtBearer_ShouldKeepExistingDefaultScheme()
  {
    // Arrange
    var services = CreateServices();
    services.AddAuthentication("Custom");

    // Act
    services.AddTooarkJwtBearer(SymmetricConfiguration());
    using var provider = services.BuildServiceProvider();
    var authentication = provider.GetRequiredService<IOptions<AuthenticationOptions>>().Value;

    // Assert
    Assert.Equal("Custom", authentication.DefaultScheme);
  }

  // Testa se o ajuste do consumidor é aplicado por último, inclusive sobre os padrões Tooark
  [Fact]
  public void AddTooarkJwtBearer_WithConfigure_ShouldApplyOverridesLast()
  {
    // Arrange
    var services = CreateServices();

    // Act
    services.AddTooarkJwtBearer(SymmetricConfiguration(), bearer =>
    {
      bearer.Challenge = "Bearer realm=\"tooark\"";
      bearer.MapInboundClaims = true;
    });
    using var provider = services.BuildServiceProvider();
    var bearer = provider.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>().Get(JwtBearerDefaults.AuthenticationScheme);

    // Assert
    Assert.Equal("Bearer realm=\"tooark\"", bearer.Challenge);
    Assert.True(bearer.MapInboundClaims);
  }

  // Testa se as opções Jwt ficam disponíveis no container, como em AddTooarkJwtToken
  [Fact]
  public void AddTooarkJwtBearer_ShouldRegisterJwtOptions()
  {
    // Arrange
    var services = CreateServices();

    // Act
    services.AddTooarkJwtBearer(SymmetricConfiguration());
    using var provider = services.BuildServiceProvider();
    var options = provider.GetRequiredService<IOptions<JwtOptions>>().Value;

    // Assert
    Assert.Equal("TestIssuer", options.Issuer);
    Assert.Equal(10, options.ExpirationTime);
  }

  // Testa se AddTooarkSecurities seguido de AddTooarkJwtBearer lê a seção uma vez só: o binder acrescenta itens
  // em arrays, e uma segunda leitura repetiria os emissores e os destinatários
  [Fact]
  public void AddTooarkJwtBearer_AfterAddTooarkSecurities_ShouldNotRepeatIssuersAndAudiences()
  {
    // Arrange
    var services = CreateServices();
    var configuration = SymmetricConfiguration(new Dictionary<string, string?>
    {
      { $"{JwtOptions.Section}:Issuers:0", "legacy-api" },
      { $"{JwtOptions.Section}:Issuers:1", "new-api" },
      { $"{JwtOptions.Section}:Audiences:0", "web-app" }
    });

    // Act
    services.AddTooarkSecurities(configuration);
    services.AddTooarkJwtBearer(configuration);
    using var provider = services.BuildServiceProvider();
    var options = provider.GetRequiredService<IOptions<JwtOptions>>().Value;

    // Assert
    Assert.Equal<string[]>(["legacy-api", "new-api"], options.Issuers!);
    Assert.Equal<string[]>(["web-app"], options.Audiences!);
  }

  // Testa se a ação das opções do JWT entra nos parâmetros do handler e nas opções registradas, e a do handler roda
  // por último
  [Fact]
  public void AddTooarkJwtBearer_WithConfigureJwt_ShouldApplyItToTheParametersAndTheOptions()
  {
    // Arrange
    var services = CreateServices();

    // Act
    services.AddTooarkJwtBearer(
      SymmetricConfiguration(),
      jwt => jwt.Audience = "configured-audience",
      bearer => bearer.Challenge = "Bearer realm=\"tooark\"");
    using var provider = services.BuildServiceProvider();
    var bearer = provider.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>().Get(JwtBearerDefaults.AuthenticationScheme);
    var options = provider.GetRequiredService<IOptions<JwtOptions>>().Value;

    // Assert
    Assert.Equal("configured-audience", bearer.TokenValidationParameters.ValidAudience);
    Assert.Equal("configured-audience", options.Audience);
    Assert.Equal("Bearer realm=\"tooark\"", bearer.Challenge);
  }

  // Testa se a ação que deixa a chave inválida impede o início da aplicação, mesmo com a seção válida
  [Fact]
  public void AddTooarkJwtBearer_WithConfigureJwtThatBreaksTheKey_ShouldThrowOnStart()
  {
    // Arrange
    var services = CreateServices();
    var registration = Record.Exception(() =>
      services.AddTooarkJwtBearer(SymmetricConfiguration(), jwt => jwt.Secret = "short", null));

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Null(registration);
    Assert.Equal("Options.Jwt.SecretTooShort;32", exception.Message);
  }

  // Testa se o segredo informado por um Configure ou PostConfigure à parte, antes ou depois dos registros, chega ao
  // JwtTokenService e ao esquema Bearer: a aplicação sobe, e o token emitido pelo serviço passa no handler
  [Theory]
  [InlineData("PostConfigure", true)]
  [InlineData("PostConfigure", false)]
  [InlineData("Configure", true)]
  [InlineData("Configure", false)]
  public async Task AddTooarkJwtBearer_WithSecretFromASeparateConfigure_ShouldStartAndAcceptTheTokens(string kind, bool before)
  {
    // Arrange
    var services = CreateServices();
    var configuration = SectionWithoutSecret();
    void Secret()
    {
      if (kind == "PostConfigure")
      {
        services.PostConfigure<JwtOptions>(options => options.Secret = "mysupersecretkey1234567890ABCDEF");
      }
      else
      {
        services.Configure<JwtOptions>(options => options.Secret = "mysupersecretkey1234567890ABCDEF");
      }
    }

    if (before)
    {
      Secret();
    }

    services.AddTooarkSecurities(configuration);
    services.AddTooarkJwtBearer(configuration);

    if (!before)
    {
      Secret();
    }

    using var provider = services.BuildServiceProvider();
    provider.GetRequiredService<IStartupValidator>().Validate();
    var token = provider.GetRequiredService<IJwtTokenService>().Create(new JwtTokenDto("1", "ana", "7"));
    var bearer = provider.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>().Get(JwtBearerDefaults.AuthenticationScheme);

    // Act
    var result = await new JsonWebTokenHandler().ValidateTokenAsync(token, bearer.TokenValidationParameters);

    // Assert
    Assert.True(result.IsValid);
  }

  // Testa se o PostConfigure que estraga a chave válida da seção também é conferido no início
  [Fact]
  public void AddTooarkJwtBearer_WithPostConfigureThatBreaksTheKey_ShouldThrowOnStart()
  {
    // Arrange
    var services = CreateServices();
    services.AddTooarkJwtBearer(SymmetricConfiguration());
    services.PostConfigure<JwtOptions>(options => options.Secret = "short");

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Equal("Options.Jwt.SecretTooShort;32", exception.Message);
  }

  // Testa se a ação passada só ao AddTooarkJwtToken também chega ao esquema Bearer: os dois leem as mesmas opções
  // finais, e o token emitido pelo serviço passa no handler
  [Fact]
  public async Task AddTooarkJwtBearer_WithConfigureOnlyOnTheTokenService_ShouldAcceptItsTokens()
  {
    // Arrange
    var services = CreateServices();
    var configuration = SymmetricConfiguration();
    services.AddTooarkJwtToken(configuration, jwt => jwt.Audience = "configured-audience");
    services.AddTooarkJwtBearer(configuration);
    using var provider = services.BuildServiceProvider();
    var token = provider.GetRequiredService<IJwtTokenService>().Create(new JwtTokenDto("1", "ana", "7"));
    var bearer = provider.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>().Get(JwtBearerDefaults.AuthenticationScheme);

    // Act
    var result = await new JsonWebTokenHandler().ValidateTokenAsync(token, bearer.TokenValidationParameters);

    // Assert
    Assert.True(result.IsValid);
    Assert.Equal("configured-audience", bearer.TokenValidationParameters.ValidAudience);
  }

  // Testa se a conferência da chave de validação vale só para as opções sem nome, as que o esquema recebe
  [Fact]
  public void AddTooarkJwtBearer_WithNamedOptions_ShouldNotValidateThem()
  {
    // Arrange
    var services = CreateServices();
    services.AddTooarkJwtBearer(SymmetricConfiguration());
    services.Configure<JwtOptions>("outro", options => options.Secret = "short");
    using var provider = services.BuildServiceProvider();

    // Act
    var named = provider.GetRequiredService<IOptionsMonitor<JwtOptions>>().Get("outro");

    // Assert
    Assert.Equal("short", named.Secret);
  }

  // Testa se, com a mesma ação passada aos dois métodos, o token emitido pelo serviço passa no handler
  [Fact]
  public async Task AddTooarkJwtBearer_WithTheSameConfigureAsTheTokenService_ShouldAcceptItsTokens()
  {
    // Arrange
    var services = CreateServices();
    var configuration = SymmetricConfiguration();
    void ConfigureJwt(JwtOptions jwt) => jwt.Audience = "configured-audience";

    services.AddTooarkJwtToken(configuration, ConfigureJwt);
    services.AddTooarkJwtBearer(configuration, ConfigureJwt, null);
    using var provider = services.BuildServiceProvider();
    var token = provider.GetRequiredService<IJwtTokenService>().Create(new JwtTokenDto("1", "ana", "7"));
    var bearer = provider.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>().Get(JwtBearerDefaults.AuthenticationScheme);

    // Act
    var result = await new JsonWebTokenHandler().ValidateTokenAsync(token, bearer.TokenValidationParameters);

    // Assert
    Assert.True(result.IsValid);
    Assert.Equal("configured-audience", result.Claims["aud"]);
  }

  // Testa se as duas sobrecargas convivem: a original continua com a ação do handler opcional, e a nova exige as
  // duas ações, para que uma lambda nunca fique ambígua entre elas
  [Fact]
  public void AddTooarkJwtBearer_Overloads_ShouldKeepTheOriginalSignature()
  {
    // Arrange
    var original = typeof(TooarkDependencyInjection).GetMethod(
      nameof(TooarkDependencyInjection.AddTooarkJwtBearer),
      [typeof(IServiceCollection), typeof(IConfiguration), typeof(Action<JwtBearerOptions>)]);
    var withConfigure = typeof(TooarkDependencyInjection).GetMethod(
      nameof(TooarkDependencyInjection.AddTooarkJwtBearer),
      [typeof(IServiceCollection), typeof(IConfiguration), typeof(Action<JwtOptions>), typeof(Action<JwtBearerOptions>)]);

    // Act
    var services = CreateServices();
    services.AddTooarkJwtBearer(SymmetricConfiguration(), bearer => bearer.SaveToken = true);
    using var provider = services.BuildServiceProvider();
    var bearer = provider.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>().Get(JwtBearerDefaults.AuthenticationScheme);

    // Assert
    Assert.NotNull(original);
    Assert.True(original.GetParameters()[2].HasDefaultValue);
    Assert.NotNull(withConfigure);
    Assert.All(withConfigure.GetParameters().Skip(2), parameter => Assert.False(parameter.HasDefaultValue));
    Assert.True(bearer.SaveToken);
  }

  // Testa se a falta da chave de validação impede o início da aplicação, e não espera a primeira requisição
  [Fact]
  public void AddTooarkJwtBearer_ShouldThrowOnStart_WhenValidationKeyIsMissing()
  {
    // Arrange
    var services = CreateServices();
    services.AddTooarkJwtBearer(PrivateOnlyConfiguration());

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Equal("Options.Jwt.KeyNotConfigured;PublicKey", exception.Message);
  }

  // Testa se um segredo curto impede o início da aplicação com a mesma regra do JwtTokenService
  [Fact]
  public void AddTooarkJwtBearer_ShouldThrowOnStart_WhenSecretIsTooShort()
  {
    // Arrange
    var services = CreateServices();
    services.AddTooarkJwtBearer(SymmetricConfiguration(new Dictionary<string, string?>
    {
      { $"{JwtOptions.Section}:Secret", "short" }
    }));

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Equal("Options.Jwt.SecretTooShort;32", exception.Message);
  }

  // Testa se uma chave pública fora do Base64 impede o início da aplicação com o nome da chave, e não com
  // FormatException
  [Fact]
  public void AddTooarkJwtBearer_ShouldThrowOnStart_WhenPublicKeyIsNotBase64()
  {
    // Arrange - PEM PKCS#1 (BEGIN RSA PUBLIC KEY), que as opções não removem
    using var rsa = RSA.Create(2048);
    var services = CreateServices();
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      { $"{JwtOptions.Section}:Algorithm", "RS256" },
      { $"{JwtOptions.Section}:PublicKey", rsa.ExportRSAPublicKeyPem() }
    }).Build();
    services.AddTooarkJwtBearer(configuration);

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Equal("Options.Jwt.PublicKey.InvalidFormat", exception.Message);
  }

  // Testa se um algoritmo não suportado ou em branco falha no registro com a chave de mensagem, e não com a
  // TargetInvocationException do binder, com a configuração estrita ligada ou desligada
  [Theory]
  [InlineData("RS999", "true", "Options.Jwt.AlgorithmNotSupported;RS999")]
  [InlineData("RS999", "false", "Options.Jwt.AlgorithmNotSupported;RS999")]
  [InlineData("", "false", "Options.Jwt.AlgorithmNotSupported;")]
  [InlineData("   ", "false", "Options.Jwt.AlgorithmNotSupported;")]
  public void AddTooarkJwtBearer_ShouldThrowAtRegistration_WhenAlgorithmIsNotSupported(string algorithm, string strict, string expected)
  {
    // Arrange
    var services = CreateServices();
    var configuration = SymmetricConfiguration(new Dictionary<string, string?>
    {
      { $"{JwtOptions.Section}:Algorithm", algorithm },
      { "Tooark:StrictConfiguration", strict }
    });

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => services.AddTooarkJwtBearer(configuration));

    // Assert
    Assert.Equal(expected, exception.Message);
  }

  // Testa se o algoritmo com espaços nas pontas é aceito
  [Fact]
  public void AddTooarkJwtBearer_WithAlgorithmSurroundedBySpaces_ShouldRegister()
  {
    // Arrange
    var services = CreateServices();
    var configuration = SymmetricConfiguration(new Dictionary<string, string?>
    {
      { $"{JwtOptions.Section}:Algorithm", " hs256 " }
    });

    // Act
    services.AddTooarkJwtBearer(configuration);
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.Equal("HS256", provider.GetRequiredService<IOptions<JwtOptions>>().Value.Algorithm);
  }

  // Testa se a validade não é conferida pelo esquema Bearer, que só valida tokens: a aplicação sobe
  [Fact]
  public void AddTooarkJwtBearer_WithExpirationTimeZero_ShouldStart()
  {
    // Arrange
    var services = CreateServices();
    services.AddTooarkJwtBearer(SymmetricConfiguration(new Dictionary<string, string?>
    {
      { $"{JwtOptions.Section}:ExpirationTime", "0" }
    }));

    // Act
    var exception = Record.Exception(() => ValidateOnStart(services));

    // Assert
    Assert.Null(exception);
  }

  // Testa se o método devolve a mesma coleção para encadeamento
  [Fact]
  public void AddTooarkJwtBearer_ShouldReturnSameServiceCollection()
  {
    // Arrange
    var services = CreateServices();

    // Act
    var result = services.AddTooarkJwtBearer(SymmetricConfiguration());

    // Assert
    Assert.Same(services, result);
  }
}
