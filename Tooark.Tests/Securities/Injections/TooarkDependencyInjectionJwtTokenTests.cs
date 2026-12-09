using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Moq;
using Tooark.Exceptions;
using Tooark.Securities.Dtos;
using Tooark.Securities.Injections;
using Tooark.Securities.Interfaces;
using Tooark.Securities.Options;

namespace Tooark.Tests.Securities.Injections;

public class TooarkDependencyInjectionJwtTokenTests
{
  // Teste para verificar se o método AddTooarkJwtToken adiciona o serviço corretamente.
  [Fact]
  public void AddTooarkJwtToken_ShouldAddServices()
  {
    // Arrange
    var services = new ServiceCollection();
    var inMemorySettings = new Dictionary<string, string?>
    {
      { $"{JwtOptions.Section}:Algorithm", "HS256" },
      { $"{JwtOptions.Section}:Issuer", "issuer-test" },
      { $"{JwtOptions.Section}:Audience", "audience-test" },
      { $"{JwtOptions.Section}:Secret", "secret-test-1234567890-ABCDEFGHIJ" },
      { $"{JwtOptions.Section}:ExpirationTime", "60" }
    };

    IConfiguration configuration = new ConfigurationBuilder()
      .AddInMemoryCollection(inMemorySettings)
      .Build();

    // Act
    services.AddTooarkJwtToken(configuration);
    var provider = services.BuildServiceProvider();
    var jwtService = provider.GetService<IJwtTokenService>();
    var options = provider.GetService<Microsoft.Extensions.Options.IOptions<JwtOptions>>();

    // Assert
    Assert.NotNull(jwtService);
    Assert.NotNull(options);
    Assert.Equal("HS256", options.Value.Algorithm);
    Assert.Equal("issuer-test", options.Value.Issuer);
    Assert.Equal("audience-test", options.Value.Audience);
    Assert.Equal("secret-test-1234567890-ABCDEFGHIJ", options.Value.Secret);
    Assert.Equal(60, options.Value.ExpirationTime);
  }

  // Configuração HMAC válida
  private static IConfiguration ValidConfiguration() => new ConfigurationBuilder()
    .AddInMemoryCollection(new Dictionary<string, string?>
    {
      { $"{JwtOptions.Section}:Algorithm", "HS256" },
      { $"{JwtOptions.Section}:Secret", "secret-test-1234567890-ABCDEFGHIJ" }
    })
    .Build();

  // Roda a validação do início da aplicação, como o host faz ao subir
  private static void ValidateOnStart(IServiceCollection services)
  {
    using var provider = services.BuildServiceProvider();
    provider.GetRequiredService<IStartupValidator>().Validate();
  }

  // Testa se chamar duas vezes, como AddTooarkSecurities seguido de AddTooarkJwtToken, não repete o serviço
  [Fact]
  public void AddTooarkJwtToken_CalledTwice_ShouldRegisterServiceOnce()
  {
    // Arrange
    var services = new ServiceCollection();
    var configuration = ValidConfiguration();

    // Act
    services.AddTooarkJwtToken(configuration);
    services.AddTooarkJwtToken(configuration);

    // Assert
    Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IJwtTokenService));
  }

  // Testa se o serviço que a aplicação registrou antes vence o do pacote
  [Fact]
  public void AddTooarkJwtToken_AfterApplicationRegistration_ShouldKeepTheApplicationService()
  {
    // Arrange
    var services = new ServiceCollection();
    var own = new Mock<IJwtTokenService>().Object;
    services.AddSingleton(own);

    // Act
    services.AddTooarkJwtToken(ValidConfiguration());
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IJwtTokenService));
    Assert.Same(own, provider.GetRequiredService<IJwtTokenService>());
  }

  // Testa se um algoritmo não suportado falha no registro com a chave de mensagem, e não com a
  // TargetInvocationException do binder, também com a configuração estrita desligada
  [Fact]
  public void AddTooarkJwtToken_WithUnsupportedAlgorithm_ShouldThrowAtRegistration_WhenStrictConfigurationIsOff()
  {
    // Arrange
    var services = new ServiceCollection();
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      { "Tooark:StrictConfiguration", "false" },
      { $"{JwtOptions.Section}:Algorithm", "RS999" }
    }).Build();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => services.AddTooarkJwtToken(configuration));

    // Assert
    Assert.Equal("Options.Jwt.AlgorithmNotSupported;RS999", exception.Message);
    Assert.Empty(services);
  }

  // Testa se a validade zero com chave de assinatura impede o início da aplicação, e não espera a primeira injeção
  [Fact]
  public void AddTooarkJwtToken_WithExpirationTimeZero_ShouldThrowOnStart()
  {
    // Arrange
    var services = new ServiceCollection();
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      { $"{JwtOptions.Section}:Algorithm", "HS256" },
      { $"{JwtOptions.Section}:Secret", "secret-test-1234567890-ABCDEFGHIJ" },
      { $"{JwtOptions.Section}:ExpirationTime", "0" }
    }).Build();
    services.AddTooarkJwtToken(configuration);

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Equal("Options.Jwt.ExpirationTimeInvalid;0", exception.Message);
  }

  // Testa se a chave que falta não falha no registro, que um Configure à parte ainda pode completar, e impede o
  // início da aplicação, com a configuração estrita ligada ou desligada
  [Theory]
  [InlineData("true")]
  [InlineData("false")]
  public void AddTooarkJwtToken_WithoutKeys_ShouldThrowOnStart(string strict)
  {
    // Arrange
    var services = new ServiceCollection();
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      { "Tooark:StrictConfiguration", strict },
      { $"{JwtOptions.Section}:Algorithm", "HS256" }
    }).Build();
    var registration = Record.Exception(() => services.AddTooarkJwtToken(configuration));

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Null(registration);
    Assert.Equal("Options.Jwt.SecretNotConfigured", exception.Message);
  }

  // Testa se os dois conjuntos de claims desligados impedem o início da aplicação
  [Fact]
  public void AddTooarkJwtToken_WithoutClaims_ShouldThrowOnStart()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkJwtToken(ValidConfiguration(), options =>
    {
      options.EmitLegacyClaims = false;
      options.EmitStandardClaims = false;
    });

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Equal("Options.Jwt.ClaimsNotConfigured", exception.Message);
  }

  // Testa se a ação roda depois da leitura da seção, no registro e nas opções registradas
  [Fact]
  public void AddTooarkJwtToken_WithConfigure_ShouldApplyOverridesAfterTheSection()
  {
    // Arrange
    var services = new ServiceCollection();

    // Act
    services.AddTooarkJwtToken(ValidConfiguration(), options =>
    {
      options.Issuer = "configured-issuer";
      options.ExpirationTime = 30;
    });
    using var provider = services.BuildServiceProvider();
    var options = provider.GetRequiredService<IOptions<JwtOptions>>().Value;
    var token = provider.GetRequiredService<IJwtTokenService>().Create(new JwtTokenDto("1", "ana", "7"));

    // Assert
    Assert.Equal("HS256", options.Algorithm);
    Assert.Equal("configured-issuer", options.Issuer);
    Assert.Equal(30, options.ExpirationTime);
    Assert.Equal("configured-issuer", new JsonWebToken(token).Issuer);
  }

  // Testa se a ação completa uma seção incompleta: a conferência do início vê as opções já com a ação
  [Fact]
  public void AddTooarkJwtToken_WithConfigure_ShouldValidateTheConfiguredOptions()
  {
    // Arrange
    var services = new ServiceCollection();
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      { $"{JwtOptions.Section}:Algorithm", "HS256" }
    }).Build();

    // Act
    services.AddTooarkJwtToken(configuration, options => options.Secret = "secret-test-1234567890-ABCDEFGHIJ");
    using var provider = services.BuildServiceProvider();
    provider.GetRequiredService<IStartupValidator>().Validate();

    // Assert
    Assert.NotNull(provider.GetRequiredService<IJwtTokenService>());
  }

  // Testa se a ação que recusa o valor impede o início da aplicação, com a chave de mensagem da opção
  [Fact]
  public void AddTooarkJwtToken_WithConfigureThatBreaksTheOptions_ShouldThrowOnStart()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkJwtToken(ValidConfiguration(), options => options.Secret = "short");

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Equal("Options.Jwt.SecretTooShort;32", exception.Message);
  }

  // Seção do cenário do review: algoritmo e emissor na seção, o segredo informado pela aplicação à parte
  private static IConfiguration SectionWithoutSecret() => new ConfigurationBuilder()
    .AddInMemoryCollection(new Dictionary<string, string?>
    {
      { $"{JwtOptions.Section}:Algorithm", "HS256" },
      { $"{JwtOptions.Section}:Issuer", "x" }
    })
    .Build();

  // Testa se o segredo informado por um PostConfigure ou Configure à parte, antes ou depois do AddTooarkSecurities,
  // chega ao serviço e passa na conferência do início, como na 5.0.0
  [Theory]
  [InlineData("PostConfigure", true)]
  [InlineData("PostConfigure", false)]
  [InlineData("Configure", true)]
  [InlineData("Configure", false)]
  public void AddTooarkSecurities_WithSecretFromASeparateConfigure_ShouldStart(string kind, bool before)
  {
    // Arrange
    var services = new ServiceCollection();
    void Secret()
    {
      if (kind == "PostConfigure")
      {
        services.PostConfigure<JwtOptions>(options => options.Secret = "secret-test-1234567890-ABCDEFGHIJ");
      }
      else
      {
        services.Configure<JwtOptions>(options => options.Secret = "secret-test-1234567890-ABCDEFGHIJ");
      }
    }

    // Act
    if (before)
    {
      Secret();
    }

    services.AddTooarkSecurities(SectionWithoutSecret());

    if (!before)
    {
      Secret();
    }

    using var provider = services.BuildServiceProvider();
    provider.GetRequiredService<IStartupValidator>().Validate();
    var token = provider.GetRequiredService<IJwtTokenService>().Create(new JwtTokenDto("1", "ana", "7"));

    // Assert
    Assert.Equal("x", new JsonWebToken(token).Issuer);
  }

  // Testa se o PostConfigure que estraga opções válidas da seção também é conferido no início: a conferência vê as
  // opções finais, e não só a seção
  [Fact]
  public void AddTooarkSecurities_WithPostConfigureThatBreaksTheOptions_ShouldThrowOnStart()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkSecurities(ValidConfiguration());
    services.PostConfigure<JwtOptions>(options => options.Secret = "short");

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Equal("Options.Jwt.SecretTooShort;32", exception.Message);
  }

  // Testa se a conferência das chaves vale só para as opções sem nome, as que o serviço recebe: opções nomeadas, que o
  // pacote não usa, não são conferidas
  [Fact]
  public void AddTooarkJwtToken_WithNamedOptions_ShouldNotValidateThem()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkJwtToken(ValidConfiguration());
    services.Configure<JwtOptions>("outro", options => options.Secret = "short");
    using var provider = services.BuildServiceProvider();

    // Act
    var named = provider.GetRequiredService<IOptionsMonitor<JwtOptions>>().Get("outro");

    // Assert
    Assert.Equal("short", named.Secret);
  }

  // Testa se, sem host para rodar a conferência do início, a chave que falta falha na primeira injeção do serviço,
  // como na 5.0.0
  [Fact]
  public void AddTooarkSecurities_WithoutSecretAndWithoutHost_ShouldThrowOnFirstInjection()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkSecurities(SectionWithoutSecret());
    using var provider = services.BuildServiceProvider();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => provider.GetRequiredService<IJwtTokenService>());

    // Assert
    Assert.Equal("Options.Jwt.SecretNotConfigured", exception.Message);
  }

  // Testa se as ações de duas chamadas rodam na ordem das chamadas, sobre uma única leitura da seção
  [Fact]
  public void AddTooarkJwtToken_CalledTwiceWithConfigure_ShouldStackTheActionsInOrder()
  {
    // Arrange
    var services = new ServiceCollection();
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      { $"{JwtOptions.Section}:Algorithm", "HS256" },
      { $"{JwtOptions.Section}:Secret", "secret-test-1234567890-ABCDEFGHIJ" },
      { $"{JwtOptions.Section}:Audiences:0", "web-app" }
    }).Build();

    // Act
    services.AddTooarkJwtToken(configuration, options => options.Issuer = "first");
    services.AddTooarkJwtToken(configuration, options =>
    {
      options.Issuer = $"{options.Issuer}-second";
      options.ExpirationTime = 15;
    });
    using var provider = services.BuildServiceProvider();
    var options = provider.GetRequiredService<IOptions<JwtOptions>>().Value;

    // Assert
    Assert.Equal("first-second", options.Issuer);
    Assert.Equal(15, options.ExpirationTime);
    Assert.Equal<string[]>(["web-app"], options.Audiences!);
  }

  // Testa se duas configurações diferentes são lidas as duas, como antes: só a mesma configuração é lida uma vez
  [Fact]
  public void AddTooarkJwtToken_WithAnotherConfiguration_ShouldReadBoth()
  {
    // Arrange
    var services = new ServiceCollection();
    var other = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      { $"{JwtOptions.Section}:Algorithm", "HS256" },
      { $"{JwtOptions.Section}:Secret", "secret-test-1234567890-ABCDEFGHIJ" },
      { $"{JwtOptions.Section}:Issuer", "other-issuer" }
    }).Build();

    // Act
    services.AddTooarkJwtToken(ValidConfiguration());
    services.AddTooarkJwtToken(other);
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.Equal("other-issuer", provider.GetRequiredService<IOptions<JwtOptions>>().Value.Issuer);
  }

  // Testa se a troca da configuração em tempo de execução não chega ao IOptionsMonitor nem ao IOptions: o primeiro
  // valor montado e conferido fica congelado
  [Fact]
  public void AddTooarkJwtToken_WhenTheConfigurationReloads_ShouldKeepTheFirstValue()
  {
    // Arrange
    var services = new ServiceCollection();
    var configuration = (IConfigurationRoot)ValidConfiguration();
    services.AddTooarkJwtToken(configuration);
    using var provider = services.BuildServiceProvider();
    var monitor = provider.GetRequiredService<IOptionsMonitor<JwtOptions>>();
    var before = monitor.CurrentValue.Issuer;

    // Act
    configuration[$"{JwtOptions.Section}:Issuer"] = "reloaded";
    configuration.Reload();

    // Assert
    Assert.Null(before);
    Assert.Null(monitor.CurrentValue.Issuer);
    Assert.Null(provider.GetRequiredService<IOptions<JwtOptions>>().Value.Issuer);
  }

  // Testa se a sobrecarga sem ação continua sendo escolhida pela chamada de dois argumentos, e a nova pela de três
  [Fact]
  public void AddTooarkJwtToken_Overloads_ShouldKeepTheOriginalSignature()
  {
    // Arrange
    var original = typeof(TooarkDependencyInjection).GetMethod(
      nameof(TooarkDependencyInjection.AddTooarkJwtToken), [typeof(IServiceCollection), typeof(IConfiguration)]);
    var withConfigure = typeof(TooarkDependencyInjection).GetMethod(
      nameof(TooarkDependencyInjection.AddTooarkJwtToken), [typeof(IServiceCollection), typeof(IConfiguration), typeof(Action<JwtOptions>)]);

    // Act
    var result = new ServiceCollection().AddTooarkJwtToken(ValidConfiguration(), null);

    // Assert
    Assert.NotNull(original);
    Assert.NotNull(withConfigure);
    Assert.False(withConfigure.GetParameters()[2].HasDefaultValue);
    Assert.Single(result, descriptor => descriptor.ServiceType == typeof(IJwtTokenService));
  }
}
