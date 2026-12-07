using System.Diagnostics;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Tooark.Caching;
using Tooark.Caching.Distributed.Injections;
using Tooark.Caching.Distributed.Internal;
using Tooark.Caching.Distributed.Options;
using Tooark.Caching.Injections;
using Tooark.Caching.Internal;
using Tooark.Exceptions;
using Tooark.Tests.Moq.Caching;
using ZiggyCreatures.Caching.Fusion;
using ZiggyCreatures.Caching.Fusion.Backplane;
using ZiggyCreatures.Caching.Fusion.Backplane.StackExchangeRedis;
using ZiggyCreatures.Caching.Fusion.Locking.Distributed;
using ZiggyCreatures.Caching.Fusion.Locking.Distributed.Redis;
using ZiggyCreatures.Caching.Fusion.Serialization;
using ZiggyCreatures.Caching.Fusion.Serialization.SystemTextJson;
using DistributedInjection = Tooark.Caching.Distributed.Injections.TooarkDependencyInjection;

namespace Tooark.Tests.Caching.Distributed;

/// <summary>
/// Testes do registro do nível distribuído, sem servidor: a ligação dos serviços, as opções passadas ao motor e o
/// comportamento com o servidor fora do ar.
/// </summary>
public class DistributedCacheInjectionTests
{
  // Porta fechada no próprio computador: a conexão é recusada na hora, como um servidor fora do ar
  private const string ServidorForaDoAr = "127.0.0.1:1,connectTimeout=300,connectRetry=0";

  // Registra o cache e o nível distribuído com as opções informadas
  private static ServiceCollection Registrar(Action<DistributedCacheOptions>? configure = null)
  {
    var services = new ServiceCollection();

    services.AddTooarkCache(options => options.DefaultDurationSeconds = 60);
    services.AddTooarkCacheDistributed(options =>
    {
      options.ConnectionString = ServidorForaDoAr;
      options.InstanceName = "pedidos-tests";
      configure?.Invoke(options);
    });

    return services;
  }

  // Testa se o nível distribuído exige o cache registrado antes, que é quem usa estes serviços
  [Fact]
  public void AddTooarkCacheDistributed_ShouldRequireCacheRegistration()
  {
    // Arrange
    var services = new ServiceCollection();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => services.AddTooarkCacheDistributed(options =>
    {
      options.ConnectionString = "localhost:6379";
      options.InstanceName = "pedidos";
    }));

    // Assert
    Assert.Equal("Cache.NotRegistered;AddTooarkCacheDistributed", exception.Message);
  }

  // Testa se o nome do motor é o mesmo nos dois pacotes: é a ponte entre eles no contêiner, sem tipo compartilhado
  [Fact]
  public void EngineName_ShouldMatchCore()
  {
    // Assert
    Assert.Equal(CacheEngine.Name, DistributedInjection.EngineName);
  }

  // Testa a ligação: o cache compartilhado, o serializador JSON, o backplane e a trava, registrados para o motor
  [Fact]
  public void AddTooarkCacheDistributed_ShouldRegisterEngineServices()
  {
    // Arrange
    using var provider = Registrar().BuildServiceProvider();

    // Act
    var distribuido = provider.GetRequiredKeyedService<IDistributedCache>(CacheEngine.Name);
    var serializador = provider.GetRequiredKeyedService<IFusionCacheSerializer>(CacheEngine.Name);
    var backplane = provider.GetRequiredKeyedService<IFusionCacheBackplane>(CacheEngine.Name);
    var trava = provider.GetRequiredKeyedService<IFusionCacheDistributedLocker>(CacheEngine.Name);

    // Assert
    Assert.IsType<RedisCache>(distribuido);
    Assert.IsType<FusionCacheSystemTextJsonSerializer>(serializador);
    Assert.IsType<RedisBackplane>(backplane);
    Assert.IsType<RedisDistributedLocker>(trava);
    Assert.Null(provider.GetService<IDistributedCache>());
  }

  // Testa se, sem o backplane, a marca da remoção por tag fica pouco tempo na memória: ninguém avisa as demais instâncias,
  // e elas precisam reler a marca do servidor para enxergar a remoção; com o backplane, o aviso chega na hora
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void AddTooarkCacheDistributed_ShouldShortenTagMemory_WithoutBackplane(bool backplane)
  {
    // Arrange
    using var provider = Registrar(options => options.Backplane = backplane).BuildServiceProvider();

    // Act
    var motor = provider.GetRequiredService<IOptionsMonitor<FusionCacheOptions>>().Get(CacheEngine.Name);

    // Assert
    Assert.Equal(backplane ? null : TimeSpan.FromSeconds(5), motor.TagsDefaultEntryOptions.MemoryCacheDuration);
  }

  // Testa se o backplane e a trava desligados não são registrados
  [Fact]
  public void AddTooarkCacheDistributed_ShouldSkipBackplaneAndLock_WhenTurnedOff()
  {
    // Arrange
    using var provider = Registrar(options =>
    {
      options.Backplane = false;
      options.DistributedLock = false;
    }).BuildServiceProvider();

    // Act & Assert
    Assert.NotNull(provider.GetKeyedService<IDistributedCache>(CacheEngine.Name));
    Assert.Null(provider.GetKeyedService<IFusionCacheBackplane>(CacheEngine.Name));
    Assert.Null(provider.GetKeyedService<IFusionCacheDistributedLocker>(CacheEngine.Name));
  }

  // Testa as opções passadas ao motor: prefixo e canal pelo nome da instância, tempos limite, circuito e a leitura
  // tolerante de uma entrada que não volta pelo JSON
  [Fact]
  public void AddTooarkCacheDistributed_ShouldConfigureEngineOptions()
  {
    // Arrange
    using var provider = Registrar(options =>
    {
      options.TimeoutMilliseconds = 750;
      options.LockTimeoutMilliseconds = 2_500;
      options.CircuitBreakerSeconds = 9;
    }).BuildServiceProvider();

    // Act
    var motor = provider.GetRequiredService<IOptionsMonitor<FusionCacheOptions>>().Get(CacheEngine.Name);

    // Assert
    Assert.Equal("pedidos-tests:", motor.CacheKeyPrefix);
    Assert.Equal("pedidos-tests", motor.BackplaneChannelPrefix);
    Assert.Equal(TimeSpan.FromSeconds(9), motor.DistributedCacheCircuitBreakerDuration);
    Assert.Equal(TimeSpan.FromSeconds(9), motor.BackplaneCircuitBreakerDuration);
    Assert.Equal(TimeSpan.FromMilliseconds(750), motor.DefaultEntryOptions.DistributedCacheHardTimeout);
    Assert.Equal(TimeSpan.FromMilliseconds(2_500), motor.DefaultEntryOptions.DistributedLockTimeout);
    Assert.False(motor.DefaultEntryOptions.ReThrowSerializationExceptions);
  }

  // Testa se as opções do núcleo prevalecem sobre as do nível distribuído no motor criado, e as do nível distribuído
  // sobrevivem à configuração do núcleo
  [Fact]
  public void Engine_ShouldCombineCoreAndDistributedOptions()
  {
    // Arrange
    using var provider = Registrar().BuildServiceProvider();

    // Act
    var motor = provider.GetRequiredService<CacheEngine>();

    // Assert
    Assert.Equal(TimeSpan.FromSeconds(60), motor.Cache.DefaultEntryOptions.Duration);
    Assert.True(motor.Cache.DefaultEntryOptions.IsFailSafeEnabled);
    Assert.Equal(TimeSpan.FromMilliseconds(1_000), motor.Cache.DefaultEntryOptions.DistributedCacheHardTimeout);
    Assert.Equal(CacheEngine.Name, motor.Cache.CacheName);
  }

  // Testa se o cache, o backplane e a trava recebem a mesma conexão, aberta uma vez só
  [Fact]
  public async Task RedisConnection_ShouldBeSharedAndOpenedOnce()
  {
    // Arrange
    using var provider = Registrar().BuildServiceProvider();
    var conexao = provider.GetRequiredService<RedisConnection>();

    // Act
    var conexoes = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => conexao.GetAsync()));

    // Assert
    Assert.All(conexoes, item => Assert.Same(conexoes[0], item));
    Assert.False(conexao.Configuration.AbortOnConnectFail);
  }

  // Testa se, com o servidor fora do ar, o cache segue com a memória: a aplicação não falha e não espera o servidor a
  // cada chamada
  [Fact]
  public async Task Cache_ShouldKeepWorkingFromMemory_WhenServerIsDown()
  {
    // Arrange
    using var provider = Registrar().BuildServiceProvider();
    using var escopo = provider.CreateScope();
    var cache = escopo.Cache();
    var relogio = Stopwatch.StartNew();

    // Act
    var primeiro = await cache.GetOrSetAsync("produto:1", _ => Task.FromResult("Caneta"), cancellationToken: TestContext.Current.CancellationToken);
    var segundo = await cache.GetOrSetAsync("produto:1", _ => Task.FromResult("outro"), cancellationToken: TestContext.Current.CancellationToken);
    var negativo = await cache.GetOrSetAsync("produto:404", _ => Task.FromResult(CacheResult<string>.NotFound), cancellationToken: TestContext.Current.CancellationToken);
    await cache.RemoveAsync("produto:1", cancellationToken: TestContext.Current.CancellationToken);
    relogio.Stop();

    // Assert
    Assert.Equal("Caneta", primeiro);
    Assert.Equal("Caneta", segundo);
    Assert.True(negativo.IsNotFound);
    Assert.True(relogio.Elapsed < TimeSpan.FromSeconds(10), $"Demorou {relogio.Elapsed}");
  }

  // Testa, sem servidor, o nome da instância aplicado pelas opções nomeadas: um nível distribuído em memória no lugar
  // do Redis, compartilhado por três instâncias, duas da mesma aplicação e uma de outra
  [Fact]
  public async Task InstanceName_ShouldSeparateApplicationsInSharedLevel()
  {
    // Arrange
    var compartilhado = new MemoryDistributedCache(Options.Create(new Microsoft.Extensions.Caching.Memory.MemoryDistributedCacheOptions()));

    ServiceProvider Instancia(string nome)
    {
      var services = Registrar(options =>
      {
        options.InstanceName = nome;
        options.Backplane = false;
        options.DistributedLock = false;
      });

      // O último registro com a chave do motor prevalece: o nível em memória no lugar do Redis
      services.AddKeyedSingleton<IDistributedCache>(CacheEngine.Name, compartilhado);

      return services.BuildServiceProvider();
    }

    using var pedidos1 = Instancia("pedidos");
    using var pedidos2 = Instancia("pedidos");
    using var estoque = Instancia("estoque");
    using var escopo1 = pedidos1.CreateScope();
    using var escopo2 = pedidos2.CreateScope();
    using var escopo3 = estoque.CreateScope();

    // Act
    await escopo1.Cache().SetAsync("produto:1", "Caneta", cancellationToken: TestContext.Current.CancellationToken);
    var mesmaAplicacao = await escopo2.Cache().TryGetAsync<string>("produto:1", cancellationToken: TestContext.Current.CancellationToken);
    var outraAplicacao = await escopo3.Cache().TryGetAsync<string>("produto:1", cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("Caneta", mesmaAplicacao.Value);
    Assert.True(outraAplicacao.IsMiss);
  }

  // Testa se o descarte do contêiner, com a conexão compartilhada entre o cache, o backplane e a trava, não falha
  [Fact]
  public async Task Dispose_ShouldReleaseSharedConnection()
  {
    // Arrange
    var provider = Registrar().BuildServiceProvider();
    using (var escopo = provider.CreateScope())
    {
      await escopo.Cache().SetAsync("k", 1, cancellationToken: TestContext.Current.CancellationToken);
    }

    // Act
    var exception = await Record.ExceptionAsync(() => provider.DisposeAsync().AsTask());

    // Assert
    Assert.Null(exception);
  }

  // Testa se só o primeiro registro vale: um segundo não abre outra conexão nem troca as opções
  [Fact]
  public void AddTooarkCacheDistributed_ShouldKeepFirstRegistration()
  {
    // Arrange
    var services = Registrar();

    // Act
    services.AddTooarkCacheDistributed(options =>
    {
      options.ConnectionString = "outro:6379";
      options.InstanceName = "outro";
    });
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.Single(services, descriptor => descriptor.ServiceType == typeof(RedisConnection));
    Assert.Equal("pedidos-tests", provider.GetRequiredService<IOptions<DistributedCacheOptions>>().Value.InstanceName);
  }

  // Testa se um Configure posterior ao registro chega à conexão e ao motor, e não só ao IOptions
  [Fact]
  public void AddTooarkCacheDistributed_ShouldApplyLaterConfigure()
  {
    // Arrange
    var services = Registrar();

    services.Configure<DistributedCacheOptions>(options =>
    {
      options.ConnectionString = "127.0.0.1:2,connectTimeout=300,connectRetry=0";
      options.InstanceName = "pedidos-v2";
      options.TimeoutMilliseconds = 600;
    });
    using var provider = services.BuildServiceProvider();

    // Act
    var motor = provider.GetRequiredService<IOptionsMonitor<FusionCacheOptions>>().Get(CacheEngine.Name);
    var conexao = provider.GetRequiredService<RedisConnection>();

    // Assert
    Assert.Equal("pedidos-v2:", motor.CacheKeyPrefix);
    Assert.Equal("pedidos-v2", motor.BackplaneChannelPrefix);
    Assert.Equal(TimeSpan.FromMilliseconds(600), motor.DefaultEntryOptions.DistributedCacheHardTimeout);
    Assert.Equal("127.0.0.1:2", Assert.Single(conexao.Configuration.EndPoints).ToString());
    Assert.False(conexao.Configuration.AbortOnConnectFail);
  }

  // Testa se um Configure posterior inválido é recusado na criação do motor e da conexão, em vez de ignorado
  [Fact]
  public void AddTooarkCacheDistributed_ShouldRevalidateLaterConfigure()
  {
    // Arrange
    var services = Registrar();

    services.Configure<DistributedCacheOptions>(options => options.TimeoutMilliseconds = 10);
    using var provider = services.BuildServiceProvider();

    // Act
    var motor = Assert.Throws<InternalServerErrorException>(() => provider.GetRequiredService<IOptionsMonitor<FusionCacheOptions>>().Get(CacheEngine.Name));
    var conexao = Assert.Throws<InternalServerErrorException>(() => provider.GetRequiredService<RedisConnection>());

    // Assert
    Assert.Equal("Options.Cache.Distributed.TimeoutInvalid;100;60000", motor.Message);
    Assert.Equal("Options.Cache.Distributed.TimeoutInvalid;100;60000", conexao.Message);
  }

  // Testa se o backplane e a trava, decididos no registro, recusam a mudança por um Configure à parte, antes ou depois
  // do registro: o serviço registrado, ou a falta dele, não acompanharia a opção
  [Theory]
  [InlineData(nameof(DistributedCacheOptions.Backplane), false)]
  [InlineData(nameof(DistributedCacheOptions.Backplane), true)]
  [InlineData(nameof(DistributedCacheOptions.DistributedLock), false)]
  [InlineData(nameof(DistributedCacheOptions.DistributedLock), true)]
  public void AddTooarkCacheDistributed_ShouldRejectRegistrationOnlyOptionsChangedApart(string opcao, bool antes)
  {
    // Arrange
    var services = new ServiceCollection();

    void Mudar(DistributedCacheOptions options)
    {
      if (opcao == nameof(DistributedCacheOptions.Backplane))
      {
        options.Backplane = false;
      }
      else
      {
        options.DistributedLock = false;
      }
    }

    if (antes)
    {
      services.Configure<DistributedCacheOptions>(Mudar);
    }

    services.AddTooarkCache(options => options.DefaultDurationSeconds = 60);
    services.AddTooarkCacheDistributed(options =>
    {
      options.ConnectionString = ServidorForaDoAr;
      options.InstanceName = "pedidos-tests";
    });

    if (!antes)
    {
      services.Configure<DistributedCacheOptions>(Mudar);
    }

    using var provider = services.BuildServiceProvider();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => provider.GetRequiredService<CacheEngine>());

    // Assert
    Assert.Equal($"Options.Cache.Distributed.RegistrationOnly;{opcao}", exception.Message);
  }

  // Testa se o backplane e a trava repetidos com o mesmo valor por um Configure à parte são aceitos
  [Fact]
  public void AddTooarkCacheDistributed_ShouldAcceptRegistrationOnlyOptionsWithSameValue()
  {
    // Arrange
    var services = Registrar(options => options.Backplane = false);

    services.Configure<DistributedCacheOptions>(options =>
    {
      options.Backplane = false;
      options.DistributedLock = true;
    });
    using var provider = services.BuildServiceProvider();

    // Act
    var motor = provider.GetRequiredService<IOptionsMonitor<FusionCacheOptions>>().Get(CacheEngine.Name);

    // Assert
    Assert.Equal(TimeSpan.FromSeconds(5), motor.TagsDefaultEntryOptions.MemoryCacheDuration);
    Assert.Null(provider.GetKeyedService<IFusionCacheBackplane>(CacheEngine.Name));
    Assert.NotNull(provider.GetKeyedService<IFusionCacheDistributedLocker>(CacheEngine.Name));
  }

  // Testa se a seção Cache:Distributed é lida, com a Action por cima, junto com a seção Cache do núcleo
  [Fact]
  public void AddTooarkCacheDistributed_ShouldBindSectionAndApplyActionOnTop()
  {
    // Arrange
    var configuracao = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      ["Tooark:StrictConfiguration"] = "true",
      ["Cache:DefaultDurationSeconds"] = "120",
      ["Cache:Distributed:ConnectionString"] = ServidorForaDoAr,
      ["Cache:Distributed:InstanceName"] = "pedidos-prod",
      ["Cache:Distributed:DistributedLock"] = "false",
      ["Cache:Distributed:TimeoutMilliseconds"] = "500"
    }).Build();
    var services = new ServiceCollection();

    // Act
    services.AddTooarkCache(configuracao).AddTooarkCacheDistributed(configuracao, options => options.TimeoutMilliseconds = 400);
    using var provider = services.BuildServiceProvider();
    var options = provider.GetRequiredService<IOptions<DistributedCacheOptions>>().Value;

    // Assert
    Assert.Equal("pedidos-prod", options.InstanceName);
    Assert.False(options.DistributedLock);
    Assert.Equal(400, options.TimeoutMilliseconds);
    Assert.Null(provider.GetKeyedService<IFusionCacheDistributedLocker>(CacheEngine.Name));
  }

  // Testa se os argumentos nulos são recusados
  [Fact]
  public void AddTooarkCacheDistributed_ShouldRejectNullArguments()
  {
    // Arrange
    var services = new ServiceCollection();
    var configuracao = new ConfigurationBuilder().Build();

    // Act & Assert
    Assert.Throws<ArgumentNullException>(() => DistributedInjection.AddTooarkCacheDistributed(null!, configuracao));
    Assert.Throws<ArgumentNullException>(() => services.AddTooarkCacheDistributed((IConfiguration)null!));
    Assert.Throws<ArgumentNullException>(() => DistributedInjection.AddTooarkCacheDistributed(null!, _ => { }));
    Assert.Throws<ArgumentNullException>(() => services.AddTooarkCacheDistributed((Action<DistributedCacheOptions>)null!));
  }
}
