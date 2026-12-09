using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Tooark.Caching.Injections;
using Tooark.Caching.Interfaces;
using Tooark.Caching.Internal;
using Tooark.Caching.Options;

namespace Tooark.Tests.Caching;

/// <summary>
/// Testes do registro do cache no contêiner.
/// </summary>
public class CacheInjectionTests
{
  // Testa os tempos de vida: o serviço com escopo, porque lê o tenant; o motor e o filtro, singletons
  [Fact]
  public void AddTooarkCache_ShouldRegisterServicesWithTheirLifetimes()
  {
    // Arrange
    var services = new ServiceCollection();

    // Act
    services.AddTooarkCache(options => options.DefaultDurationSeconds = 60);

    // Assert
    Assert.Equal(ServiceLifetime.Scoped, services.Single(d => d.ServiceType == typeof(ICacheService)).Lifetime);
    Assert.Equal(ServiceLifetime.Singleton, services.Single(d => d.ServiceType == typeof(CacheEngine)).Lifetime);
    Assert.Equal(ServiceLifetime.Singleton, services.Single(d => d.ServiceType == typeof(ICacheBloomFilter)).Lifetime);
  }

  // Testa se só o primeiro registro vale: um segundo não troca as opções nem cria outro motor
  [Fact]
  public void AddTooarkCache_ShouldKeepFirstRegistration()
  {
    // Arrange
    var services = new ServiceCollection();

    // Act
    services.AddTooarkCache(options => options.DefaultDurationSeconds = 60);
    services.AddTooarkCache(options => options.DefaultDurationSeconds = 120);
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.Single(services, d => d.ServiceType == typeof(ICacheService));
    Assert.Equal(60, provider.GetRequiredService<IOptions<CacheOptions>>().Value.DefaultDurationSeconds);
  }

  // Testa se o segundo registro confere só a própria seção: uma chave desconhecida falha no registro
  [Fact]
  public void AddTooarkCache_ShouldCheckTheSection_WhenCalledTwice()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkCache(options => options.DefaultDurationSeconds = 60);
    var configuracao = new ConfigurationBuilder()
      .AddInMemoryCollection(new Dictionary<string, string?> { ["Cache:Duracao"] = "60" })
      .Build();

    // Act
    var exception = Assert.Throws<Tooark.Exceptions.InternalServerErrorException>(() => services.AddTooarkCache(configuracao));

    // Assert
    Assert.Equal("Options.Configuration.UnknownKey;Cache;Duracao", exception.Message);
  }

  // Testa se a Action do segundo registro, descartada, não chega às opções nem impede o início com um valor inválido
  [Fact]
  public void AddTooarkCache_ShouldIgnoreTheActionOfTheSecondCall_OnStart()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkCache(options => options.DefaultDurationSeconds = 60);
    services.AddTooarkCache(options => options.DefaultDurationSeconds = -1);
    using var provider = services.BuildServiceProvider();

    // Act
    var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

    // Assert
    Assert.Null(exception);
    Assert.Equal(60, provider.GetRequiredService<IOptions<CacheOptions>>().Value.DefaultDurationSeconds);
  }

  // Testa se os argumentos nulos são recusados
  [Fact]
  public void AddTooarkCache_ShouldRejectNullArguments()
  {
    // Arrange
    var services = new ServiceCollection();
    var configuracao = new ConfigurationBuilder().Build();

    // Act & Assert
    Assert.Throws<ArgumentNullException>(() => TooarkDependencyInjection.AddTooarkCache(null!, configuracao));
    Assert.Throws<ArgumentNullException>(() => services.AddTooarkCache((IConfiguration)null!));
    Assert.Throws<ArgumentNullException>(() => TooarkDependencyInjection.AddTooarkCache(null!, _ => { }));
    Assert.Throws<ArgumentNullException>(() => services.AddTooarkCache((Action<CacheOptions>)null!));
  }

  // Testa se o filtro ligado é o filtro em memória e o desligado, o que não guarda nada
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void AddTooarkCache_ShouldPickBloomFilterByOption(bool ligado)
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkCache(options =>
    {
      options.DefaultDurationSeconds = 60;
      options.Bloom.Enabled = ligado;
    });
    using var provider = services.BuildServiceProvider();

    // Act
    var filtro = provider.GetRequiredService<ICacheBloomFilter>();

    // Assert
    Assert.Equal(ligado, filtro.IsEnabled);
    Assert.IsType(ligado ? typeof(BloomFilter) : typeof(DisabledBloomFilter), filtro);
  }

  // Testa se o descarte do contêiner descarta o motor
  [Fact]
  public async Task Dispose_ShouldDisposeEngine()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkCache(options => options.DefaultDurationSeconds = 60);
    var provider = services.BuildServiceProvider();
    var motor = provider.GetRequiredService<CacheEngine>();

    // Act
    await provider.DisposeAsync();

    // Assert: o motor descartado recusa novas operações
    await Assert.ThrowsAnyAsync<Exception>(() => motor.Cache.SetAsync("k", 1, token: TestContext.Current.CancellationToken).AsTask());
  }
}
