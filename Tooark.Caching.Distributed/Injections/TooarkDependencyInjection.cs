using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Tooark.Caching.Distributed.Internal;
using Tooark.Caching.Distributed.Options;
using Tooark.Caching.Interfaces;
using Tooark.Exceptions;
using ZiggyCreatures.Caching.Fusion;
using ZiggyCreatures.Caching.Fusion.Backplane;
using ZiggyCreatures.Caching.Fusion.Backplane.StackExchangeRedis;
using ZiggyCreatures.Caching.Fusion.Locking.Distributed;
using ZiggyCreatures.Caching.Fusion.Locking.Distributed.Redis;
using ZiggyCreatures.Caching.Fusion.Serialization;
using ZiggyCreatures.Caching.Fusion.Serialization.SystemTextJson;
using MicrosoftOptions = Microsoft.Extensions.Options.Options;

namespace Tooark.Caching.Distributed.Injections;

/// <summary>
/// Classe para adicionar o nível distribuído ao cache do Tooark no container de injeção de dependência.
/// </summary>
public static partial class TooarkDependencyInjection
{
  /// <summary>
  /// Nome do motor do <c>Tooark.Caching</c> e chave dos serviços do nível distribuído no contêiner: o motor usa os
  /// serviços registrados com esta chave quando existem.
  /// </summary>
  internal const string EngineName = "Tooark.Caching";

  /// <summary>
  /// Quanto tempo a marca de uma remoção por tag fica na memória de cada instância sem o backplane, antes de ser relida
  /// do servidor.
  /// </summary>
  internal static readonly TimeSpan TagMemoryDurationWithoutBackplane = TimeSpan.FromSeconds(5);

  /// <summary>
  /// Adiciona o nível distribuído ao cache, com as opções lidas da seção <c>Cache:Distributed</c>.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Chame depois do <c>AddTooarkCache</c>. Uma única conexão com o servidor atende o cache compartilhado, o backplane
  /// e a trava distribuída; os valores vão serializados em JSON (<c>System.Text.Json</c>). A conexão não é aberta
  /// aqui, e sim quando o cache a usa pela primeira vez, e a aplicação sobe com o servidor fora do ar.
  /// </para>
  /// <para>
  /// As opções são lidas com a configuração estrita e validadas aqui, no registro, para que uma configuração inválida
  /// falhe no startup. A <c>Action</c> é aplicada por cima da seção. Só o primeiro registro vale.
  /// </para>
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções.</param>
  /// <returns>A coleção de serviços com o nível distribuído adicionado.</returns>
  /// <exception cref="ArgumentNullException">Quando a coleção de serviços ou a configuração é nula.</exception>
  /// <exception cref="InternalServerErrorException">Quando o cache não está registrado (<c>Cache.NotRegistered</c>) ou as opções são inválidas.</exception>
  public static IServiceCollection AddTooarkCacheDistributed(
    this IServiceCollection services,
    IConfiguration configuration,
    Action<DistributedCacheOptions>? configure = null
  )
  {
    ArgumentNullException.ThrowIfNull(services);
    ArgumentNullException.ThrowIfNull(configuration);

    return AddDistributed(services, configuration, configure);
  }

  /// <summary>
  /// Adiciona o nível distribuído ao cache, sem ler a configuração da aplicação.
  /// </summary>
  /// <remarks>
  /// Faz o mesmo que a sobrecarga com a configuração; a <c>Action</c> precisa informar
  /// <see cref="DistributedCacheOptions.ConnectionString"/> e <see cref="DistributedCacheOptions.InstanceName"/>.
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configure">Ação para configurar as opções.</param>
  /// <returns>A coleção de serviços com o nível distribuído adicionado.</returns>
  /// <exception cref="ArgumentNullException">Quando a coleção de serviços ou a ação é nula.</exception>
  /// <exception cref="InternalServerErrorException">Quando o cache não está registrado (<c>Cache.NotRegistered</c>) ou as opções são inválidas.</exception>
  public static IServiceCollection AddTooarkCacheDistributed(this IServiceCollection services, Action<DistributedCacheOptions> configure)
  {
    ArgumentNullException.ThrowIfNull(services);
    ArgumentNullException.ThrowIfNull(configure);

    return AddDistributed(services, null, configure);
  }

  /// <summary>
  /// Valida as opções e registra o nível distribuído para o motor do cache.
  /// </summary>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">A configuração da aplicação, quando houver.</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções.</param>
  /// <returns>A coleção de serviços com o nível distribuído adicionado.</returns>
  private static IServiceCollection AddDistributed(
    IServiceCollection services,
    IConfiguration? configuration,
    Action<DistributedCacheOptions>? configure
  )
  {
    // O nível distribuído complementa o motor do Tooark.Caching: sem ele, nada usaria estes serviços
    if (!services.Any(descriptor => descriptor.ServiceType == typeof(ICacheService)))
    {
      throw new InternalServerErrorException("Cache.NotRegistered;AddTooarkCacheDistributed");
    }

    // Carrega da configuração e aplica os overrides programáticos por cima
    void Apply(DistributedCacheOptions options)
    {
      if (configuration is not null)
      {
        StrictConfiguration.Bind(configuration, DistributedCacheOptions.Section, options);
      }

      configure?.Invoke(options);
    }

    // Valida no startup, e não na primeira leitura
    var options = new DistributedCacheOptions();
    Apply(options);
    options.Validate();

    // Um segundo registro não abre outra conexão nem troca as opções
    if (services.Any(descriptor => descriptor.ServiceType == typeof(DistributedRegistration)))
    {
      return services;
    }

    services.AddSingleton<DistributedRegistration>();
    services.AddOptions<DistributedCacheOptions>().Configure(Apply);

    var redis = options.CreateConfiguration();

    // A conexão única, aberta no primeiro pedido e descartada com o contêiner
    services.AddSingleton(_ => new RedisConnection(redis));

    // O motor lê estas opções nomeadas e aplica as do núcleo por cima: prefixo, canal, tempos limite e circuito são
    // do nível distribuído
    services.AddOptions<FusionCacheOptions>(EngineName).Configure(engine => Configure(engine, options));

    services.AddKeyedSingleton<IDistributedCache>(EngineName, (provider, _) => new RedisCache(
      MicrosoftOptions.Create(new RedisCacheOptions
      {
        ConnectionMultiplexerFactory = provider.GetRequiredService<RedisConnection>().GetAsync
      })));

    services.AddKeyedSingleton<IFusionCacheSerializer>(EngineName, (_, _) => new FusionCacheSystemTextJsonSerializer());

    if (options.Backplane)
    {
      services.AddKeyedSingleton<IFusionCacheBackplane>(EngineName, (provider, _) => new RedisBackplane(
        new RedisBackplaneOptions { ConnectionMultiplexerFactory = provider.GetRequiredService<RedisConnection>().GetAsync },
        provider.GetService<ILogger<RedisBackplane>>()));
    }

    if (options.DistributedLock)
    {
      services.AddKeyedSingleton<IFusionCacheDistributedLocker>(EngineName, (provider, _) => new RedisDistributedLocker(
        new RedisDistributedLockerOptions { ConnectionMultiplexerFactory = provider.GetRequiredService<RedisConnection>().GetAsync },
        provider.GetService<ILogger<RedisDistributedLocker>>()));
    }

    return services;
  }

  /// <summary>
  /// Passa as opções do nível distribuído para o motor.
  /// </summary>
  /// <param name="engine">As opções nomeadas do motor.</param>
  /// <param name="options">As opções já validadas.</param>
  internal static void Configure(FusionCacheOptions engine, DistributedCacheOptions options)
  {
    // O nome da instância separa as aplicações no mesmo servidor: nas chaves (inclusive as das tags e das travas) e no
    // canal do backplane
    engine.CacheKeyPrefix = options.InstanceName + ":";
    engine.BackplaneChannelPrefix = options.InstanceName;

    var circuit = TimeSpan.FromSeconds(options.CircuitBreakerSeconds);

    engine.DistributedCacheCircuitBreakerDuration = circuit;
    engine.BackplaneCircuitBreakerDuration = circuit;

    var entry = engine.DefaultEntryOptions;

    entry.DistributedCacheHardTimeout = TimeSpan.FromMilliseconds(options.TimeoutMilliseconds);
    entry.DistributedLockTimeout = TimeSpan.FromMilliseconds(options.LockTimeoutMilliseconds);

    // Uma entrada que não volta pelo JSON (o tipo mudou entre dois deploys) é lida como ausente e gravada de novo, em
    // vez de falhar a chamada
    entry.ReThrowSerializationExceptions = false;

    // Sem o backplane, nenhuma instância é avisada de uma remoção por tag feita em outra: a marca da remoção fica pouco
    // tempo na memória e é relida do servidor, e a remoção chega às demais instâncias nesse tempo
    if (!options.Backplane)
    {
      engine.TagsDefaultEntryOptions.MemoryCacheDuration = TagMemoryDurationWithoutBackplane;
    }
  }

  /// <summary>
  /// Marca que o nível distribuído já foi registrado na coleção de serviços.
  /// </summary>
  private sealed class DistributedRegistration;
}
