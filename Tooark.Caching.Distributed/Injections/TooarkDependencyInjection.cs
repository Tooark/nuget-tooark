using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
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
  /// A seção é lida com a configuração estrita aqui, no registro, e a <c>Action</c> é aplicada por cima dela. Os
  /// valores são conferidos no início da aplicação (<c>ValidateOnStart</c>), com as opções finais: a seção, a
  /// <c>Action</c> e qualquer <c>services.Configure&lt;DistributedCacheOptions&gt;</c> ou <c>PostConfigure</c> da
  /// aplicação, que pode informar a <see cref="DistributedCacheOptions.ConnectionString"/> lida de um cofre. Uma opção
  /// ausente ou inválida impede o host de subir; sem host, a falha chega no primeiro uso do cache. Só o primeiro
  /// registro vale.
  /// </para>
  /// <para>
  /// <see cref="DistributedCacheOptions.Backplane"/> e <see cref="DistributedCacheOptions.DistributedLock"/> são
  /// decididos no registro, pela seção e pela <c>Action</c>: mudá-los num <c>Configure</c> à parte impede o host de
  /// subir, com <c>Options.Cache.Distributed.RegistrationOnly</c>.
  /// </para>
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções.</param>
  /// <returns>A coleção de serviços com o nível distribuído adicionado.</returns>
  /// <exception cref="ArgumentNullException">Quando a coleção de serviços ou a configuração é nula.</exception>
  /// <exception cref="InternalServerErrorException">Quando o cache não está registrado (<c>Cache.NotRegistered</c>), ou quando a seção traz uma chave desconhecida, com a configuração estrita ligada. As opções são conferidas no início da aplicação.</exception>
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
  /// Faz o mesmo que a sobrecarga com a configuração; a <c>Action</c>, ou um <c>Configure</c> à parte, precisa
  /// informar <see cref="DistributedCacheOptions.ConnectionString"/> e <see cref="DistributedCacheOptions.InstanceName"/>.
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configure">Ação para configurar as opções.</param>
  /// <returns>A coleção de serviços com o nível distribuído adicionado.</returns>
  /// <exception cref="ArgumentNullException">Quando a coleção de serviços ou a ação é nula.</exception>
  /// <exception cref="InternalServerErrorException">Quando o cache não está registrado (<c>Cache.NotRegistered</c>), ou quando a seção traz uma chave desconhecida, com a configuração estrita ligada. As opções são conferidas no início da aplicação.</exception>
  public static IServiceCollection AddTooarkCacheDistributed(this IServiceCollection services, Action<DistributedCacheOptions> configure)
  {
    ArgumentNullException.ThrowIfNull(services);
    ArgumentNullException.ThrowIfNull(configure);

    return AddDistributed(services, null, configure);
  }

  /// <summary>
  /// Lê a seção e registra o nível distribuído para o motor do cache, com as opções conferidas no início da aplicação.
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

    // Lê a seção (configuração estrita) e a Action para decidir o backplane e a trava; os valores dependem das opções
    // finais, que um Configure à parte ainda completa, e são conferidos no início da aplicação
    var options = new DistributedCacheOptions();
    Apply(options);

    // Um segundo registro não abre outra conexão nem troca as opções: a conexão única marca o primeiro
    if (services.Any(descriptor => descriptor.ServiceType == typeof(RedisConnection)))
    {
      return services;
    }

    services.AddOptions<DistributedCacheOptions>().Configure(Apply);

    // O backplane e a trava são decididos aqui: registrados ou não, e o motor só usa o que está registrado
    var backplane = options.Backplane;
    var distributedLock = options.DistributedLock;

    // Confere as opções no início da aplicação, com as opções finais, e não no primeiro uso do cache, e congela o valor
    // conferido: a recarga da configuração não chega à conexão nem ao motor
    OptionsOnStart.Freeze<DistributedCacheOptions>(services);
    services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<DistributedCacheOptions>, DistributedCacheOptionsValidator>(
      _ => new DistributedCacheOptionsValidator(backplane, distributedLock)));
    services.AddOptions<DistributedCacheOptions>().ValidateOnStart();

    // A conexão única, aberta no primeiro pedido e descartada com o contêiner, com as opções que chegaram ao IOptions
    services.TryAddSingleton(provider => new RedisConnection(
      Current(provider.GetRequiredService<IOptions<DistributedCacheOptions>>(), backplane, distributedLock).CreateConfiguration()));

    // O motor lê estas opções nomeadas e aplica as do núcleo por cima: prefixo, canal, tempos limite e circuito são
    // do nível distribuído, lidos do IOptions para que um Configure posterior ao registro também valha
    services.AddOptions<FusionCacheOptions>(EngineName)
      .Configure<IOptions<DistributedCacheOptions>>((engine, current) => Configure(engine, Current(current, backplane, distributedLock)));

    services.TryAddKeyedSingleton<IDistributedCache>(EngineName, (provider, _) => new RedisCache(
      MicrosoftOptions.Create(new RedisCacheOptions
      {
        ConnectionMultiplexerFactory = provider.GetRequiredService<RedisConnection>().GetAsync
      })));

    services.TryAddKeyedSingleton<IFusionCacheSerializer>(EngineName, (_, _) => new FusionCacheSystemTextJsonSerializer());

    if (backplane)
    {
      services.TryAddKeyedSingleton<IFusionCacheBackplane>(EngineName, (provider, _) => new RedisBackplane(
        new RedisBackplaneOptions { ConnectionMultiplexerFactory = provider.GetRequiredService<RedisConnection>().GetAsync },
        provider.GetService<ILogger<RedisBackplane>>()));
    }

    if (distributedLock)
    {
      services.TryAddKeyedSingleton<IFusionCacheDistributedLocker>(EngineName, (provider, _) => new RedisDistributedLocker(
        new RedisDistributedLockerOptions { ConnectionMultiplexerFactory = provider.GetRequiredService<RedisConnection>().GetAsync },
        provider.GetService<ILogger<RedisDistributedLocker>>()));
    }

    return services;
  }

  /// <summary>
  /// As opções que chegaram ao sistema de options, revalidadas: um <c>Configure</c> fora do registro também vale e é
  /// conferido, menos no backplane e na trava, que são decididos no registro.
  /// </summary>
  /// <param name="current">As opções do sistema de options.</param>
  /// <param name="backplane">Se o backplane foi registrado.</param>
  /// <param name="distributedLock">Se a trava distribuída foi registrada.</param>
  /// <returns>As opções validadas.</returns>
  /// <exception cref="InternalServerErrorException">
  /// Quando alguma opção é inválida, ou quando o backplane ou a trava mudaram fora do registro
  /// (<c>Options.Cache.Distributed.RegistrationOnly;{opção}</c>).
  /// </exception>
  internal static DistributedCacheOptions Current(IOptions<DistributedCacheOptions> current, bool backplane, bool distributedLock)
  {
    var options = current.Value;

    Check(options, backplane, distributedLock);

    return options;
  }

  /// <summary>
  /// Confere as opções finais e o backplane e a trava decididos no registro.
  /// </summary>
  /// <param name="options">As opções do sistema de options.</param>
  /// <param name="backplane">Se o backplane foi registrado.</param>
  /// <param name="distributedLock">Se a trava distribuída foi registrada.</param>
  /// <exception cref="InternalServerErrorException">
  /// Quando alguma opção é inválida, ou quando o backplane ou a trava mudaram fora do registro
  /// (<c>Options.Cache.Distributed.RegistrationOnly;{opção}</c>).
  /// </exception>
  internal static void Check(DistributedCacheOptions options, bool backplane, bool distributedLock)
  {
    options.Validate();

    // Sem esta conferência, o backplane ligado por um Configure à parte ficaria sem registro, e o motor seguiria sem ele
    if (options.Backplane != backplane)
    {
      throw new InternalServerErrorException($"Options.Cache.Distributed.RegistrationOnly;{nameof(DistributedCacheOptions.Backplane)}");
    }

    if (options.DistributedLock != distributedLock)
    {
      throw new InternalServerErrorException($"Options.Cache.Distributed.RegistrationOnly;{nameof(DistributedCacheOptions.DistributedLock)}");
    }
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

    // Uma entrada que não volta pelo JSON (uma propriedade que era texto e virou número entre dois deploys) é lida como
    // ausente e gravada de novo, em vez de falhar a chamada. Uma propriedade renomeada ou acrescentada não falha: a
    // entrada antiga volta com o valor padrão nela
    entry.ReThrowSerializationExceptions = false;

    // Sem o backplane, nenhuma instância é avisada de uma remoção por tag feita em outra: a marca da remoção fica pouco
    // tempo na memória e é relida do servidor, e a remoção chega às demais instâncias nesse tempo
    if (!options.Backplane)
    {
      engine.TagsDefaultEntryOptions.MemoryCacheDuration = TagMemoryDurationWithoutBackplane;
    }
  }
}
