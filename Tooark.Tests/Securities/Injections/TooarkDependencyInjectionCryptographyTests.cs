using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Tooark.Exceptions;
using Tooark.Securities;
using Tooark.Securities.Injections;
using Tooark.Securities.Interfaces;
using Tooark.Securities.Options;

namespace Tooark.Tests.Securities.Injections;

public class TooarkDependencyInjectionCryptographyTests
{
  // Teste para verificar se o método AddTooarkCryptography adiciona o serviço corretamente.
  [Fact]
  public void AddTooarkCryptography_ShouldAddServices()
  {
    // Arrange
    var services = new ServiceCollection();
    var inMemorySettings = new Dictionary<string, string?>
    {
      { $"{CryptographyOptions.Section}:Algorithm", "GCM" },
      { $"{CryptographyOptions.Section}:SecretBase64", Tooark.Tests.Securities.CryptographyTestKeys.FromText("initialization-vector-test") }
    };

    IConfiguration configuration = new ConfigurationBuilder()
      .AddInMemoryCollection(inMemorySettings)
      .Build();

    // Act
    services.AddTooarkCryptography(configuration);
    var provider = services.BuildServiceProvider();
    var cryptographyService = provider.GetService<ICryptographyService>();
    var options = provider.GetService<Microsoft.Extensions.Options.IOptions<CryptographyOptions>>();

    // Assert
    Assert.NotNull(cryptographyService);
    Assert.NotNull(options);
    Assert.Equal("GCM", options.Value.Algorithm);
    Assert.Equal(CryptographyTestKeys.FromText("initialization-vector-test"), options.Value.SecretBase64);
  }

  // Testa se um Secret em texto esquecido na configuração, removido na v5, é apontado no registro pela
  // configuração estrita, que é o padrão: a mensagem diz a seção e a chave que sobrou
  [Fact]
  public void AddTooarkCryptography_WithOnlyTheRemovedTextSecret_ShouldFailAtRegistration()
  {
    // Arrange
    var services = new ServiceCollection();
    IConfiguration configuration = new ConfigurationBuilder()
      .AddInMemoryCollection(new Dictionary<string, string?>
      {
        { $"{CryptographyOptions.Section}:Secret", "initialization-vector-test" }
      })
      .Build();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => services.AddTooarkCryptography(configuration));

    // Assert
    Assert.Equal("Options.Configuration.UnknownKey;Cryptography;Secret", exception.Message);
  }

  // Testa se, com a configuração estrita desligada, o Secret em texto esquecido é ignorado e o serviço falha
  // por falta de chave, em vez de cifrar com uma chave que ninguém configurou
  [Fact]
  public void AddTooarkCryptography_WithOnlyTheRemovedTextSecret_ShouldFailForMissingKey_WhenStrictConfigurationIsOff()
  {
    // Arrange
    var services = new ServiceCollection();
    IConfiguration configuration = new ConfigurationBuilder()
      .AddInMemoryCollection(new Dictionary<string, string?>
      {
        { "Tooark:StrictConfiguration", "false" },
        { $"{CryptographyOptions.Section}:Secret", "initialization-vector-test" }
      })
      .Build();

    services.AddTooarkCryptography(configuration);
    using var provider = services.BuildServiceProvider();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => provider.GetRequiredService<ICryptographyService>());

    // Assert
    Assert.Equal("Options.Cryptography.SecretNotConfigured", exception.Message);
  }

  // Testa se um algoritmo digitado errado na configuração falha no registro, em vez de cair em GCM em silêncio
  [Fact]
  public void AddTooarkCryptography_WithUnknownAlgorithm_ShouldFailAtRegistration()
  {
    // Arrange
    var services = new ServiceCollection();
    IConfiguration configuration = new ConfigurationBuilder()
      .AddInMemoryCollection(new Dictionary<string, string?>
      {
        { $"{CryptographyOptions.Section}:Algorithm", "GMC" },
        { $"{CryptographyOptions.Section}:SecretBase64", CryptographyTestKeys.FromText("initialization-vector-test") }
      })
      .Build();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => services.AddTooarkCryptography(configuration));

    // Assert
    Assert.Equal("Options.Cryptography.AlgorithmNotSupported;GMC", exception.Message);
  }

  // Testa se, com a configuração estrita desligada, o algoritmo digitado errado também falha no registro com a
  // chave de mensagem, e não com a TargetInvocationException do binder
  [Fact]
  public void AddTooarkCryptography_WithUnknownAlgorithm_ShouldFailAtRegistration_WhenStrictConfigurationIsOff()
  {
    // Arrange
    var services = new ServiceCollection();
    IConfiguration configuration = new ConfigurationBuilder()
      .AddInMemoryCollection(new Dictionary<string, string?>
      {
        { "Tooark:StrictConfiguration", "false" },
        { $"{CryptographyOptions.Section}:Algorithm", "GMC" },
        { $"{CryptographyOptions.Section}:SecretBase64", CryptographyTestKeys.FromText("initialization-vector-test") }
      })
      .Build();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => services.AddTooarkCryptography(configuration));

    // Assert
    Assert.Equal("Options.Cryptography.AlgorithmNotSupported;GMC", exception.Message);
  }

  // Testa se sem chaves identificadas o serviço de chave única é registrado e o identificado não existe
  [Fact]
  public void AddTooarkCryptography_WithoutKeys_ShouldRegisterSingleKeyServiceOnly()
  {
    // Arrange
    var services = new ServiceCollection();
    IConfiguration configuration = new ConfigurationBuilder()
      .AddInMemoryCollection(new Dictionary<string, string?>
      {
        { $"{CryptographyOptions.Section}:SecretBase64", Tooark.Tests.Securities.CryptographyTestKeys.FromText("initialization-vector-test") }
      })
      .Build();

    // Act
    services.AddTooarkCryptography(configuration);
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.IsType<CryptographyService>(provider.GetRequiredService<ICryptographyService>());
    Assert.Null(provider.GetService<IKeyedCryptographyService>());
  }

  // Testa se com chaves identificadas um único serviço atende às duas interfaces e cifra com a chave corrente
  [Fact]
  public void AddTooarkCryptography_WithKeys_ShouldRegisterKeyedServiceForBothInterfaces()
  {
    // Arrange
    var services = new ServiceCollection();
    IConfiguration configuration = new ConfigurationBuilder()
      .AddInMemoryCollection(new Dictionary<string, string?>
      {
        { $"{CryptographyOptions.Section}:Algorithm", "GCM" },
        { $"{CryptographyOptions.Section}:CurrentKeyId", "k2" },
        { $"{CryptographyOptions.Section}:Keys:k1", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) },
        { $"{CryptographyOptions.Section}:Keys:k2", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) }
      })
      .Build();

    // Act
    services.AddTooarkCryptography(configuration);
    using var provider = services.BuildServiceProvider();
    var cryptography = provider.GetRequiredService<ICryptographyService>();
    var keyed = provider.GetRequiredService<IKeyedCryptographyService>();

    // Assert
    Assert.IsType<KeyedCryptographyService>(cryptography);
    Assert.Same(cryptography, keyed);
    Assert.Equal("k2", keyed.CurrentKeyId);
    Assert.StartsWith("tk1.k2.", cryptography.Encrypt("texto"));
  }

  // Configuração com a chave única
  private static IConfiguration SingleKeyConfiguration() => new ConfigurationBuilder()
    .AddInMemoryCollection(new Dictionary<string, string?>
    {
      { $"{CryptographyOptions.Section}:SecretBase64", CryptographyTestKeys.FromText("initialization-vector-test") }
    })
    .Build();

  // Configuração com chaves identificadas
  private static IConfiguration KeyedConfiguration() => new ConfigurationBuilder()
    .AddInMemoryCollection(new Dictionary<string, string?>
    {
      { $"{CryptographyOptions.Section}:CurrentKeyId", "k1" },
      { $"{CryptographyOptions.Section}:Keys:k1", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) }
    })
    .Build();

  // Quantos descritores não identificados por chave há para o serviço
  private static int Count<T>(IServiceCollection services) =>
    services.Count(descriptor => descriptor.ServiceType == typeof(T) && !descriptor.IsKeyedService);

  // Testa se chamar duas vezes, como AddTooarkSecurities seguido de AddTooarkCryptography, não repete o serviço de
  // chave única
  [Fact]
  public void AddTooarkCryptography_CalledTwice_ShouldRegisterSingleKeyServiceOnce()
  {
    // Arrange
    var services = new ServiceCollection();
    var configuration = SingleKeyConfiguration();

    // Act
    services.AddTooarkCryptography(configuration);
    services.AddTooarkCryptography(configuration);
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.Equal(1, Count<ICryptographyService>(services));
    Assert.IsType<CryptographyService>(provider.GetRequiredService<ICryptographyService>());
  }

  // Testa se chamar duas vezes com chaves identificadas não repete nenhum dos três registros
  [Fact]
  public void AddTooarkCryptography_CalledTwiceWithKeys_ShouldRegisterKeyedServicesOnce()
  {
    // Arrange
    var services = new ServiceCollection();
    var configuration = KeyedConfiguration();

    // Act
    services.AddTooarkCryptography(configuration);
    services.AddTooarkCryptography(configuration);
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.Equal(1, Count<ICryptographyService>(services));
    Assert.Equal(1, Count<IKeyedCryptographyService>(services));
    Assert.Equal(1, Count<KeyedCryptographyService>(services));
    Assert.Same(provider.GetRequiredService<IKeyedCryptographyService>(), provider.GetRequiredService<ICryptographyService>());
  }

  // Testa se o serviço que a aplicação registrou antes vence o do pacote, nos dois modos
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void AddTooarkCryptography_AfterApplicationRegistration_ShouldKeepTheApplicationService(bool keyed)
  {
    // Arrange
    var services = new ServiceCollection();
    var own = new Mock<ICryptographyService>().Object;
    services.AddSingleton(own);

    // Act
    services.AddTooarkCryptography(keyed ? KeyedConfiguration() : SingleKeyConfiguration());
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.Equal(1, Count<ICryptographyService>(services));
    Assert.Same(own, provider.GetRequiredService<ICryptographyService>());
  }

  // Testa se a chamada seguinte que passa para chaves identificadas troca o serviço de chave única registrado pelo
  // pacote, para as duas interfaces responderem com o mesmo serviço
  [Fact]
  public void AddTooarkCryptography_SwitchingToKeys_ShouldReplaceThePackageSingleKeyService()
  {
    // Arrange
    var services = new ServiceCollection();

    // Act
    services.AddTooarkCryptography(SingleKeyConfiguration());
    services.AddTooarkCryptography(KeyedConfiguration());
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.Equal(1, Count<ICryptographyService>(services));
    Assert.IsType<KeyedCryptographyService>(provider.GetRequiredService<ICryptographyService>());
    Assert.Same(provider.GetRequiredService<IKeyedCryptographyService>(), provider.GetRequiredService<ICryptographyService>());
  }

  // Testa se a chamada seguinte que volta para a chave única troca os três registros das chaves identificadas
  [Fact]
  public void AddTooarkCryptography_SwitchingToSingleKey_ShouldReplaceThePackageKeyedServices()
  {
    // Arrange
    var services = new ServiceCollection();

    // Act
    services.AddTooarkCryptography(KeyedConfiguration());
    services.AddTooarkCryptography(SingleKeyConfiguration());

    // Assert
    Assert.Equal(1, Count<ICryptographyService>(services));
    Assert.Equal(0, Count<IKeyedCryptographyService>(services));
    Assert.Equal(0, Count<KeyedCryptographyService>(services));
    Assert.Equal(typeof(CryptographyService), services.Single(descriptor => descriptor.ServiceType == typeof(ICryptographyService)).ImplementationType);
  }

  // Testa se a troca de modo não remove o serviço que a aplicação registrou antes
  [Fact]
  public void AddTooarkCryptography_SwitchingMode_ShouldKeepTheApplicationService()
  {
    // Arrange
    var services = new ServiceCollection();
    var own = new Mock<ICryptographyService>().Object;
    services.AddSingleton(own);

    // Act
    services.AddTooarkCryptography(SingleKeyConfiguration());
    services.AddTooarkCryptography(KeyedConfiguration());
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.Same(own, provider.GetRequiredService<ICryptographyService>());
    Assert.IsType<KeyedCryptographyService>(provider.GetRequiredService<IKeyedCryptographyService>());
  }

  // Testa se chaves identificadas inválidas falham no registro, e não na primeira cifra
  [Fact]
  public void AddTooarkCryptography_WithInvalidKeys_ShouldThrowAtRegistration()
  {
    // Arrange
    var services = new ServiceCollection();
    IConfiguration configuration = new ConfigurationBuilder()
      .AddInMemoryCollection(new Dictionary<string, string?>
      {
        { $"{CryptographyOptions.Section}:Keys:k1", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) }
      })
      .Build();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => services.AddTooarkCryptography(configuration));

    // Assert
    Assert.Equal("Options.Cryptography.CurrentKeyId.NotConfigured", exception.Message);
  }
}
