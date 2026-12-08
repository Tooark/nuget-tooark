using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Tooark.Caching.Options;
using ZiggyCreatures.Caching.Fusion;
using ZiggyCreatures.Caching.Fusion.Backplane;
using ZiggyCreatures.Caching.Fusion.Locking.Distributed;
using ZiggyCreatures.Caching.Fusion.Serialization;

namespace Tooark.Caching.Internal;

/// <summary>
/// O motor do cache (FusionCache), configurado pelas opções do Tooark, um por aplicação.
/// </summary>
/// <remarks>
/// <para>
/// Nenhum tipo do motor aparece na API pública: a aplicação usa o <see cref="Interfaces.ICacheService"/>, e o motor pode
/// ser trocado sem mudar quem o usa. O motor tem a própria memória (não usa o <c>IMemoryCache</c> da aplicação), então
/// as chaves do cache não colidem com as da aplicação.
/// </para>
/// <para>
/// O nível distribuído entra pelo contêiner, sem tipo interno compartilhado entre os pacotes: o
/// <c>Tooark.Caching.Distributed</c> registra, com a chave <see cref="Name"/>, as opções nomeadas do motor, o
/// <see cref="IDistributedCache"/>, o serializador, o backplane e a trava distribuída, e o motor os usa quando existem.
/// </para>
/// </remarks>
internal sealed class CacheEngine : IDisposable
{
  #region Constants

  /// <summary>
  /// Nome do motor e chave dos serviços do nível distribuído no contêiner. O <c>Tooark.Caching.Distributed</c> usa o
  /// mesmo valor.
  /// </summary>
  internal const string Name = "Tooark.Caching";

  #endregion

  #region Private Fields

  /// <summary>
  /// O motor.
  /// </summary>
  private readonly FusionCache _cache;

  /// <summary>
  /// O tempo padrão das entradas.
  /// </summary>
  private readonly TimeSpan _defaultDuration;

  /// <summary>
  /// O tempo padrão do cache negativo.
  /// </summary>
  private readonly TimeSpan _negativeDuration;

  /// <summary>
  /// Por quanto tempo o valor vencido fica guardado para o fail-safe.
  /// </summary>
  private readonly TimeSpan _maxStale;

  #endregion

  #region Constructors

  /// <summary>
  /// Cria o motor com as opções do Tooark e, quando registrado, o nível distribuído.
  /// </summary>
  /// <param name="options">As opções do cache.</param>
  /// <param name="engineOptions">As opções nomeadas do motor, ajustadas pelo nível distribuído.</param>
  /// <param name="services">O provedor de serviços, para os serviços do nível distribuído.</param>
  /// <param name="logger">O log do motor, quando a aplicação registra o log.</param>
  public CacheEngine(
    IOptions<CacheOptions> options,
    IOptionsMonitor<FusionCacheOptions> engineOptions,
    IServiceProvider services,
    ILogger<FusionCache>? logger = null
  )
  {
    Options = options.Value;

    // As opções do contêiner já chegam conferidas no início da aplicação; conferir de novo aqui cobre o motor criado
    // com opções montadas fora do contêiner
    Options.Validate();

    _defaultDuration = TimeSpan.FromSeconds(Options.DefaultDurationSeconds);
    _negativeDuration = TimeSpan.FromSeconds(Options.NegativeDurationSeconds);
    _maxStale = TimeSpan.FromSeconds(Options.FailSafe.MaxStaleSeconds);

    // Cópia das opções nomeadas: o nível distribuído ajusta prefixo, canal, tempos limite e circuito
    var fusion = engineOptions.Get(Name).Duplicate();

    fusion.CacheName = Name;

    // A remoção por tag é definitiva, como a por chave: a entrada removida não volta como valor vencido do fail-safe
    fusion.RemoveByTagBehavior = RemoveByTagBehavior.Remove;

    var defaults = fusion.DefaultEntryOptions;

    defaults.Duration = _defaultDuration;
    defaults.IsFailSafeEnabled = Options.FailSafe.Enabled;
    defaults.FailSafeMaxDuration = _defaultDuration + _maxStale;
    defaults.FailSafeThrottleDuration = TimeSpan.FromSeconds(Options.FailSafe.ThrottleSeconds);
    defaults.EagerRefreshThreshold = Options.EagerRefresh ? (float)Options.EagerRefreshThreshold : null;

    // O acréscimo aleatório é aplicado pelo Tooark a cada gravação, nos dois níveis; o do motor vale só na memória
    defaults.JitterMaxDuration = TimeSpan.Zero;

    _cache = new FusionCache(Microsoft.Extensions.Options.Options.Create(fusion), memoryCache: null, logger);

    // Nível distribuído, quando o Tooark.Caching.Distributed está registrado
    if (services.GetKeyedService<IDistributedCache>(Name) is { } distributed)
    {
      _cache.SetupDistributedCache(distributed, services.GetRequiredKeyedService<IFusionCacheSerializer>(Name));
    }

    if (services.GetKeyedService<IFusionCacheBackplane>(Name) is { } backplane)
    {
      _cache.SetupBackplane(backplane);
    }

    if (services.GetKeyedService<IFusionCacheDistributedLocker>(Name) is { } locker)
    {
      _cache.SetupDistributedLocker(locker);
    }
  }

  #endregion

  #region Properties

  /// <summary>
  /// O motor.
  /// </summary>
  public IFusionCache Cache => _cache;

  /// <summary>
  /// As opções do cache, já validadas.
  /// </summary>
  public CacheOptions Options { get; }

  #endregion

  #region Methods

  /// <summary>
  /// Monta as opções do motor para uma entrada.
  /// </summary>
  /// <param name="options">As opções da entrada, já conferidas.</param>
  /// <returns>As opções do motor, com o tempo já acrescido da variação aleatória.</returns>
  public FusionCacheEntryOptions CreateEntryOptions(CacheEntryOptions options)
  {
    return _cache.CreateEntryOptions(entry =>
    {
      SetDuration(entry, options.Duration ?? _defaultDuration);

      if (options.EagerRefresh is { } eager)
      {
        entry.EagerRefreshThreshold = eager ? (float)Options.EagerRefreshThreshold : null;
      }
    });
  }

  /// <summary>
  /// Troca o tempo da entrada pelo do cache negativo, dentro do factory, quando a origem responde "não existe".
  /// </summary>
  /// <param name="entry">As opções da execução do factory, que o motor usa para gravar o resultado.</param>
  /// <param name="options">As opções da entrada, já conferidas.</param>
  public void ApplyNegativeDuration(FusionCacheEntryOptions entry, CacheEntryOptions options)
  {
    SetDuration(entry, options.NegativeDuration ?? _negativeDuration);
  }

  /// <summary>
  /// Acrescenta ao tempo a variação aleatória de até <see cref="CacheOptions.JitterRatio"/>.
  /// </summary>
  /// <param name="duration">O tempo da entrada.</param>
  /// <returns>O tempo com o acréscimo, entre o tempo informado e o tempo vezes 1 mais a fração.</returns>
  internal TimeSpan Jitter(TimeSpan duration)
  {
    var ratio = Options.JitterRatio;

    if (ratio <= 0)
    {
      return duration;
    }

    var extra = duration.Ticks * ratio * Random.Shared.NextDouble();

    // Um tempo perto do máximo do TimeSpan fica sem acréscimo, em vez de estourar
    return extra >= TimeSpan.MaxValue.Ticks - duration.Ticks ? duration : duration + TimeSpan.FromTicks((long)extra);
  }

  /// <inheritdoc/>
  public void Dispose() => _cache.Dispose();

  #endregion

  #region Private Methods

  /// <summary>
  /// Define o tempo da entrada com a variação aleatória e, com o fail-safe, o tempo em que o valor vencido fica guardado.
  /// </summary>
  /// <param name="entry">As opções do motor.</param>
  /// <param name="duration">O tempo da entrada, sem a variação.</param>
  private void SetDuration(FusionCacheEntryOptions entry, TimeSpan duration)
  {
    entry.Duration = Jitter(duration);

    // O valor vencido fica pelo mesmo tempo depois de qualquer duração: o motor nunca recebe um limite menor que o
    // próprio tempo da entrada
    if (entry.IsFailSafeEnabled)
    {
      entry.FailSafeMaxDuration = entry.Duration > TimeSpan.MaxValue - _maxStale ? TimeSpan.MaxValue : entry.Duration + _maxStale;
    }
  }

  #endregion
}
