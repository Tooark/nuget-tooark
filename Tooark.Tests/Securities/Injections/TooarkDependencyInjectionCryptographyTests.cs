using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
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

  // Roda a validação do início da aplicação, como o host faz ao subir
  private static void ValidateOnStart(IServiceCollection services)
  {
    using var provider = services.BuildServiceProvider();
    provider.GetRequiredService<IStartupValidator>().Validate();
  }

  // Testa se, com a configuração estrita desligada, o Secret em texto esquecido é ignorado e o início da aplicação
  // falha por falta de chave, em vez de cifrar com uma chave que ninguém configurou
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
    var registration = Record.Exception(() => services.AddTooarkCryptography(configuration));

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Null(registration);
    Assert.Equal("Options.Cryptography.SecretNotConfigured", exception.Message);
  }

  // Testa se a chave única fora do formato impede o início da aplicação, e não espera a primeira injeção do serviço
  [Theory]
  [InlineData("not-base64!", "Options.Cryptography.SecretBase64Invalid")]
  [InlineData("AAAA", "Options.Cryptography.SecretBase64InvalidSize")]
  public void AddTooarkCryptography_WithInvalidSecretBase64_ShouldThrowOnStart(string secret, string expected)
  {
    // Arrange
    var services = new ServiceCollection();
    IConfiguration configuration = new ConfigurationBuilder()
      .AddInMemoryCollection(new Dictionary<string, string?>
      {
        { $"{CryptographyOptions.Section}:SecretBase64", secret }
      })
      .Build();
    services.AddTooarkCryptography(configuration);

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Equal(expected, exception.Message);
  }

  // Testa se a chave legada informada junto com as chaves identificadas também é conferida no início
  [Fact]
  public void AddTooarkCryptography_WithKeysAndInvalidLegacyKey_ShouldThrowOnStart()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkCryptography(KeyedConfiguration(), options => options.SecretBase64 = "AAAA");

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Equal("Options.Cryptography.SecretBase64InvalidSize", exception.Message);
  }

  // Testa se a ação roda depois da leitura da seção e decide o modo: chaves acrescentadas por código registram o
  // serviço de chaves identificadas, com a chave da seção como legada
  [Fact]
  public void AddTooarkCryptography_WithConfigure_ShouldDecideTheModeWithTheConfiguredOptions()
  {
    // Arrange
    var services = new ServiceCollection();
    var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    // Act
    services.AddTooarkCryptography(SingleKeyConfiguration(), options =>
    {
      options.Keys["k9"] = key;
      options.CurrentKeyId = "k9";
    });
    using var provider = services.BuildServiceProvider();
    var cryptography = provider.GetRequiredService<ICryptographyService>();
    var options = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<CryptographyOptions>>().Value;

    // Assert
    Assert.IsType<KeyedCryptographyService>(cryptography);
    Assert.StartsWith("tk1.k9.", cryptography.Encrypt("texto"));
    Assert.Equal(CryptographyTestKeys.FromText("initialization-vector-test"), options.SecretBase64);
  }

  // Testa se a ação completa uma seção sem chave: a conferência do início vê as opções já com a ação
  [Fact]
  public void AddTooarkCryptography_WithConfigure_ShouldValidateTheConfiguredOptions()
  {
    // Arrange
    var services = new ServiceCollection();
    var configuration = new ConfigurationBuilder()
      .AddInMemoryCollection(new Dictionary<string, string?>
      {
        { $"{CryptographyOptions.Section}:Algorithm", "CBC" }
      })
      .Build();

    // Act
    services.AddTooarkCryptography(configuration, options =>
      options.SecretBase64 = CryptographyTestKeys.FromText("initialization-vector-test"));
    using var provider = services.BuildServiceProvider();
    provider.GetRequiredService<IStartupValidator>().Validate();
    var cryptography = provider.GetRequiredService<ICryptographyService>();

    // Assert
    Assert.Equal("texto", cryptography.Decrypt(cryptography.Encrypt("texto")));
    Assert.Equal("CBC", provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<CryptographyOptions>>().Value.Algorithm);
  }

  // Testa se a sobrecarga sem ação continua com a assinatura original, e a nova não tem valor padrão
  [Fact]
  public void AddTooarkCryptography_Overloads_ShouldKeepTheOriginalSignature()
  {
    // Arrange
    var original = typeof(TooarkDependencyInjection).GetMethod(
      nameof(TooarkDependencyInjection.AddTooarkCryptography), [typeof(IServiceCollection), typeof(IConfiguration)]);
    var withConfigure = typeof(TooarkDependencyInjection).GetMethod(
      nameof(TooarkDependencyInjection.AddTooarkCryptography), [typeof(IServiceCollection), typeof(IConfiguration), typeof(Action<CryptographyOptions>)]);

    // Act
    var result = new ServiceCollection().AddTooarkCryptography(SingleKeyConfiguration(), null);

    // Assert
    Assert.NotNull(original);
    Assert.NotNull(withConfigure);
    Assert.False(withConfigure.GetParameters()[2].HasDefaultValue);
    Assert.Single(result, descriptor => descriptor.ServiceType == typeof(ICryptographyService));
  }

  // Testa se AddTooarkSecurities seguido de AddTooarkCryptography lê a seção uma vez só
  [Fact]
  public void AddTooarkCryptography_AfterAddTooarkSecurities_ShouldReadTheSectionOnce()
  {
    // Arrange
    var services = new ServiceCollection();
    var configuration = SingleKeyConfiguration();

    // Act
    services.AddTooarkSecurities(configuration);
    services.AddTooarkCryptography(configuration);

    // Assert
    Assert.Single(services, descriptor =>
      descriptor.ServiceType == typeof(Microsoft.Extensions.Options.IConfigureOptions<CryptographyOptions>));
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

  // Testa se chaves identificadas inválidas impedem o início da aplicação, e não esperam a primeira cifra
  [Fact]
  public void AddTooarkCryptography_WithInvalidKeys_ShouldThrowOnStart()
  {
    // Arrange
    var services = new ServiceCollection();
    IConfiguration configuration = new ConfigurationBuilder()
      .AddInMemoryCollection(new Dictionary<string, string?>
      {
        { $"{CryptographyOptions.Section}:Keys:k1", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) }
      })
      .Build();
    services.AddTooarkCryptography(configuration);

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Equal("Options.Cryptography.CurrentKeyId.NotConfigured", exception.Message);
  }

  // Testa se a chave identificada que falta, completada por um Configure à parte, passa na conferência do início:
  // a conferência vê as opções finais
  [Fact]
  public void AddTooarkCryptography_WithCurrentKeyIdFromASeparateConfigure_ShouldStart()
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
    services.AddTooarkCryptography(configuration);
    services.Configure<CryptographyOptions>(options => options.CurrentKeyId = "k1");
    using var provider = services.BuildServiceProvider();
    provider.GetRequiredService<IStartupValidator>().Validate();

    // Assert
    Assert.StartsWith("tk1.k1.", provider.GetRequiredService<ICryptographyService>().Encrypt("texto"));
  }

  // Seção do cenário do review: só o algoritmo, com a chave única informada pela aplicação à parte
  private static IConfiguration SectionWithoutKey() => new ConfigurationBuilder()
    .AddInMemoryCollection(new Dictionary<string, string?>
    {
      { $"{CryptographyOptions.Section}:Algorithm", "GCM" }
    })
    .Build();

  // Testa se a chave única informada por um Configure ou PostConfigure à parte, antes ou depois do
  // AddTooarkSecurities, chega ao serviço e passa na conferência do início, como na 5.0.0
  [Theory]
  [InlineData("PostConfigure", true)]
  [InlineData("PostConfigure", false)]
  [InlineData("Configure", true)]
  [InlineData("Configure", false)]
  public void AddTooarkSecurities_WithSecretBase64FromASeparateConfigure_ShouldStart(string kind, bool before)
  {
    // Arrange
    var services = new ServiceCollection();
    var key = CryptographyTestKeys.FromText("initialization-vector-test");
    void Key()
    {
      if (kind == "PostConfigure")
      {
        services.PostConfigure<CryptographyOptions>(options => options.SecretBase64 = key);
      }
      else
      {
        services.Configure<CryptographyOptions>(options => options.SecretBase64 = key);
      }
    }

    // Act
    if (before)
    {
      Key();
    }

    services.AddTooarkSecurities(SectionWithoutKey());

    if (!before)
    {
      Key();
    }

    using var provider = services.BuildServiceProvider();
    provider.GetRequiredService<IStartupValidator>().Validate();
    var cryptography = provider.GetRequiredService<ICryptographyService>();

    // Assert
    Assert.IsType<CryptographyService>(cryptography);
    Assert.Equal("texto", cryptography.Decrypt(cryptography.Encrypt("texto")));
  }

  // Testa se as chaves identificadas informadas só por um Configure ou PostConfigure à parte, com o serviço de chave
  // única registrado pela seção, impedem o início da aplicação: a 5.0.0 as ignorava, e a aplicação seguia sem rotação
  [Theory]
  [InlineData("PostConfigure")]
  [InlineData("Configure")]
  public void AddTooarkSecurities_WithKeysOnlyFromASeparateConfigure_ShouldThrowOnStart(string kind)
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkSecurities(SingleKeyConfiguration());

    if (kind == "PostConfigure")
    {
      services.PostConfigure<CryptographyOptions>(AddKeys);
    }
    else
    {
      services.Configure<CryptographyOptions>(AddKeys);
    }

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Equal("Options.Cryptography.RegistrationOnly;Keys", exception.Message);
  }

  // Testa se, sem host, as chaves identificadas informadas só por um Configure à parte falham na primeira injeção do
  // serviço, e não deixam o serviço de chave única cifrar como se houvesse rotação
  [Fact]
  public void AddTooarkCryptography_WithKeysOnlyFromASeparateConfigureAndWithoutHost_ShouldThrowOnFirstInjection()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkCryptography(SingleKeyConfiguration());
    services.Configure<CryptographyOptions>(AddKeys);
    using var provider = services.BuildServiceProvider();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => provider.GetRequiredService<ICryptographyService>());

    // Assert
    Assert.Equal("Options.Cryptography.RegistrationOnly;Keys", exception.Message);
  }

  // Chaves identificadas válidas, com a corrente apontada
  private static void AddKeys(CryptographyOptions options)
  {
    options.Keys["k1"] = CryptographyTestKeys.FromText("chave-k1");
    options.CurrentKeyId = "k1";
  }

  // Testa se o Configure que estraga a chave válida da seção também é conferido no início
  [Fact]
  public void AddTooarkSecurities_WithConfigureThatBreaksTheKey_ShouldThrowOnStart()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkSecurities(SingleKeyConfiguration());
    services.Configure<CryptographyOptions>(options => options.SecretBase64 = "AAAA");

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Equal("Options.Cryptography.SecretBase64InvalidSize", exception.Message);
  }

  // Testa se a conferência das chaves vale só para as opções sem nome, as que o serviço recebe: opções nomeadas, que o
  // pacote não usa, não são conferidas
  [Fact]
  public void AddTooarkCryptography_WithNamedOptions_ShouldNotValidateThem()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkCryptography(SingleKeyConfiguration());
    services.Configure<CryptographyOptions>("outro", options => options.SecretBase64 = "AAAA");
    using var provider = services.BuildServiceProvider();

    // Act
    var named = provider.GetRequiredService<IOptionsMonitor<CryptographyOptions>>().Get("outro");

    // Assert
    Assert.Equal("AAAA", named.SecretBase64);
  }

  // Testa se, sem host para rodar a conferência do início, a chave que falta falha na primeira injeção do serviço,
  // como na 5.0.0
  [Fact]
  public void AddTooarkSecurities_WithoutKeyAndWithoutHost_ShouldThrowOnFirstInjection()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkSecurities(SectionWithoutKey());
    using var provider = services.BuildServiceProvider();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => provider.GetRequiredService<ICryptographyService>());

    // Assert
    Assert.Equal("Options.Cryptography.SecretNotConfigured", exception.Message);
  }
}
