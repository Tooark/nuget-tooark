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

  // Testa se a validade zero com chave de assinatura falha no registro, e não na primeira injeção do serviço
  [Fact]
  public void AddTooarkJwtToken_WithExpirationTimeZero_ShouldThrowAtRegistration()
  {
    // Arrange
    var services = new ServiceCollection();
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      { $"{JwtOptions.Section}:Algorithm", "HS256" },
      { $"{JwtOptions.Section}:Secret", "secret-test-1234567890-ABCDEFGHIJ" },
      { $"{JwtOptions.Section}:ExpirationTime", "0" }
    }).Build();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => services.AddTooarkJwtToken(configuration));

    // Assert
    Assert.Equal("Options.Jwt.ExpirationTimeInvalid;0", exception.Message);
  }

  // Testa se a chave que falta falha no registro, com a configuração estrita ligada ou desligada
  [Theory]
  [InlineData("true")]
  [InlineData("false")]
  public void AddTooarkJwtToken_WithoutKeys_ShouldThrowAtRegistration(string strict)
  {
    // Arrange
    var services = new ServiceCollection();
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      { "Tooark:StrictConfiguration", strict },
      { $"{JwtOptions.Section}:Algorithm", "HS256" }
    }).Build();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => services.AddTooarkJwtToken(configuration));

    // Assert
    Assert.Equal("Options.Jwt.SecretNotConfigured", exception.Message);
  }

  // Testa se os dois conjuntos de claims desligados falham no registro
  [Fact]
  public void AddTooarkJwtToken_WithoutClaims_ShouldThrowAtRegistration()
  {
    // Arrange
    var services = new ServiceCollection();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => services.AddTooarkJwtToken(ValidConfiguration(), options =>
    {
      options.EmitLegacyClaims = false;
      options.EmitStandardClaims = false;
    }));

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

  // Testa se a ação completa uma seção incompleta: a conferência do registro vê as opções já com a ação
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

    // Assert
    Assert.NotNull(provider.GetRequiredService<IJwtTokenService>());
  }

  // Testa se a ação que recusa o valor falha no registro, com a chave de mensagem da opção
  [Fact]
  public void AddTooarkJwtToken_WithConfigureThatBreaksTheOptions_ShouldThrowAtRegistration()
  {
    // Arrange
    var services = new ServiceCollection();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() =>
      services.AddTooarkJwtToken(ValidConfiguration(), options => options.Secret = "short"));

    // Assert
    Assert.Equal("Options.Jwt.SecretTooShort;32", exception.Message);
    Assert.Empty(services);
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

  // Testa se a troca da configuração em tempo de execução chega ao IOptionsMonitor, como no Configure(section)
  [Fact]
  public void AddTooarkJwtToken_WhenTheConfigurationReloads_ShouldUpdateTheMonitor()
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
    Assert.Equal("reloaded", monitor.CurrentValue.Issuer);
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
