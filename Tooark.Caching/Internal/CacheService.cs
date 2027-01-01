using System.Net;
using System.Runtime.ExceptionServices;
using Tooark.Caching.Enums;
using Tooark.Caching.Interfaces;
using Tooark.Entities.Interfaces;
using Tooark.Exceptions;
using ZiggyCreatures.Caching.Fusion;

namespace Tooark.Caching.Internal;

/// <summary>
/// Implementação do <see cref="ICacheService"/> sobre o motor, com o escopo do tenant na chave.
/// </summary>
/// <remarks>
/// Registrada com escopo. O <see cref="ITenantProvider"/> é opcional: sem ele registrado, não há tenant a separar. O
/// tenant é lido a cada operação, nunca guardado, então o escopo que informa o tenant depois de resolver o serviço já
/// grava no tenant certo.
/// </remarks>
/// <param name="engine">O motor.</param>
/// <param name="bloomFilter">O filtro de Bloom da instância.</param>
/// <param name="tenantProvider">O tenant corrente, quando a aplicação registra um.</param>
internal sealed class CacheService(CacheEngine engine, ICacheBloomFilter bloomFilter, ITenantProvider? tenantProvider = null)
  : ICacheService
{
  #region Private Fields

  /// <summary>
  /// Indica se as entradas do escopo do tenant são separadas por tenant.
  /// </summary>
  private readonly bool _tenantScope = engine.Options.TenantScope && tenantProvider is not null;

  #endregion

  #region Methods

  /// <inheritdoc/>
  public async ValueTask<T> GetOrSetAsync<T>(
    string key,
    Func<CancellationToken, Task<T>> factory,
    CacheEntryOptions? options = null,
    CancellationToken cancellationToken = default
  )
  {
    CacheKeys.EnsureKey(key);
    ArgumentNullException.ThrowIfNull(factory);

    options ??= CacheEntryOptions.Default;
    CacheKeys.EnsureEntry(options);

    // Sem CacheResult não há como devolver "não existe" quando o filtro nega a chave
    if (options.UseBloomFilter)
    {
      throw new InternalServerErrorException("Cache.BloomFilter.ResultRequired");
    }

    // Sem tenant corrente, a entrada do tenant não é lida nem gravada: a origem responde
    if (!TryGetPrefix(options.Scope, out var prefix))
    {
      return await factory(cancellationToken).ConfigureAwait(false);
    }

    var envelope = await GetOrSetEnvelopeAsync<T>(
      key,
      prefix,
      async token => CacheEnvelope<T>.Of(await factory(token).ConfigureAwait(false)),
      options,
      cancellationToken).ConfigureAwait(false);

    // A chave guarda uma ausência do cache negativo, que este get-or-set não sabe devolver
    if (!envelope.Found)
    {
      throw new InternalServerErrorException($"Cache.TypeMismatch;{key}");
    }

    return envelope.Value!;
  }

  /// <inheritdoc/>
  public async ValueTask<CacheResult<T>> GetOrSetAsync<T>(
    string key,
    Func<CancellationToken, Task<CacheResult<T>>> factory,
    CacheEntryOptions? options = null,
    CancellationToken cancellationToken = default
  )
  {
    CacheKeys.EnsureKey(key);
    ArgumentNullException.ThrowIfNull(factory);

    options ??= CacheEntryOptions.Default;
    CacheKeys.EnsureEntry(options);

    // O filtro só decide se a origem é consultada: o cache ainda é lido, e a negação não é guardada
    var denied = options.UseBloomFilter && bloomFilter.IsEnabled && !bloomFilter.MightContain(key);

    if (!TryGetPrefix(options.Scope, out var prefix))
    {
      return denied ? CacheResult<T>.NotFound : EnsureResult(await factory(cancellationToken).ConfigureAwait(false));
    }

    if (denied)
    {
      var cached = await TryGetEnvelopeAsync<T>(key, prefix + key, cancellationToken).ConfigureAwait(false);

      return cached.IsMiss ? CacheResult<T>.NotFound : cached;
    }

    var envelope = await GetOrSetEnvelopeAsync<T>(
      key,
      prefix,
      async token =>
      {
        var result = await factory(token).ConfigureAwait(false);

        return result.IsMiss ? null : CacheEnvelope<T>.From(result);
      },
      options,
      cancellationToken).ConfigureAwait(false);

    return envelope.ToResult();
  }

  /// <inheritdoc/>
  public async ValueTask<CacheResult<T>> TryGetAsync<T>(string key, ECacheScope scope = ECacheScope.Tenant, CancellationToken cancellationToken = default)
  {
    CacheKeys.EnsureKey(key);

    if (!TryGetPrefix(scope, out var prefix))
    {
      return CacheResult<T>.Miss;
    }

    return await TryGetEnvelopeAsync<T>(key, prefix + key, cancellationToken).ConfigureAwait(false);
  }

  /// <inheritdoc/>
  public async ValueTask SetAsync<T>(string key, T value, CacheEntryOptions? options = null, CancellationToken cancellationToken = default)
  {
    CacheKeys.EnsureKey(key);

    options ??= CacheEntryOptions.Default;
    CacheKeys.EnsureEntry(options);

    // A chave existe, com ou sem tenant corrente: o filtro, que não tem escopo, passa a deixá-la passar
    if (options.UseBloomFilter)
    {
      bloomFilter.Add(key);
    }

    if (!TryGetPrefix(options.Scope, out var prefix))
    {
      return;
    }

    // A gravação substitui a entrada, qualquer que seja o tipo guardado antes
    await engine.Cache.SetAsync(
      prefix + key,
      CacheEnvelope<T>.Of(value),
      engine.CreateEntryOptions(options),
      CacheKeys.ScopeTags(options.Tags, prefix),
      cancellationToken).ConfigureAwait(false);
  }

  /// <inheritdoc/>
  public async ValueTask RemoveAsync(string key, ECacheScope scope = ECacheScope.Tenant, CancellationToken cancellationToken = default)
  {
    CacheKeys.EnsureKey(key);

    await engine.Cache.RemoveAsync(RequirePrefix(scope) + key, null, cancellationToken).ConfigureAwait(false);
  }

  /// <inheritdoc/>
  public async ValueTask RemoveByTagAsync(string tag, ECacheScope scope = ECacheScope.Tenant, CancellationToken cancellationToken = default)
  {
    CacheKeys.EnsureTag(tag);

    await engine.Cache.RemoveByTagAsync(RequirePrefix(scope) + tag, null, cancellationToken).ConfigureAwait(false);
  }

  /// <inheritdoc/>
  public bool IsScopeAvailable(ECacheScope scope) => TryGetPrefix(scope, out _);

  #endregion

  #region Private Methods

  /// <summary>
  /// Executa o get-or-set no motor, separando as falhas da origem, as respostas da origem e as falhas do próprio motor.
  /// </summary>
  /// <typeparam name="T">O tipo do valor.</typeparam>
  /// <param name="key">A chave da aplicação, para as mensagens.</param>
  /// <param name="prefix">O prefixo do escopo.</param>
  /// <param name="produce">Busca o valor na origem; devolve nulo quando o resultado do factory é inválido.</param>
  /// <param name="options">As opções da entrada, já conferidas.</param>
  /// <param name="cancellationToken">O token de cancelamento.</param>
  /// <returns>A entrada guardada ou a produzida agora.</returns>
  private async ValueTask<CacheEnvelope<T>> GetOrSetEnvelopeAsync<T>(
    string key,
    string prefix,
    Func<CancellationToken, Task<CacheEnvelope<T>?>> produce,
    CacheEntryOptions options,
    CancellationToken cancellationToken
  )
  {
    var fullKey = prefix + key;

    // Estado desta chamada: o factory que roda em segundo plano (atualização antecipada) escreve aqui depois de a
    // chamada ter retornado, sem efeito
    ExceptionDispatchInfo? answer = null;
    var invalidResult = false;
    var hadStale = false;

    CacheEnvelope<T> envelope;
    var entryOptions = engine.CreateEntryOptions(options);

    // Na atualização antecipada, a renovação em segundo plano ainda usa o token de quem leu para consultar o nível
    // distribuído. Cancelado ali, o FusionCache 2.10.0 a abandona sem soltar a trava da chave, e as leituras seguintes ao
    // vencimento não terminam (https://github.com/ZiggyCreatures/FusionCache/issues/655). O motor recebe então um token
    // que ninguém cancela, e o cancelamento de quem chamou é respeitado aqui
    var detached = entryOptions.EagerRefreshThreshold is not null && cancellationToken.CanBeCanceled;

    if (detached)
    {
      cancellationToken.ThrowIfCancellationRequested();
    }

    try
    {
      var pending = engine.Cache.GetOrSetAsync<CacheEnvelope<T>>(
        fullKey,
        async (context, token) =>
        {
          CacheEnvelope<T>? produced;

          // O motor chama o factory sem token só na renovação em segundo plano, que não acompanha quem leu. Nas demais
          // execuções vale o token de quem chamou, para que o cancelamento chegue à origem, e para que uma chamada já
          // cancelada, na vez dela na fila da chave, não a consulte
          if (detached && token.CanBeCanceled)
          {
            token = cancellationToken;
          }

          try
          {
            token.ThrowIfCancellationRequested();

            produced = await produce(token).ConfigureAwait(false);
          }
          catch (Exception exception) when (IsAnswer(exception))
          {
            // A origem respondeu, e a resposta não é guardada nem trocada pelo valor vencido
            answer = ExceptionDispatchInfo.Capture(exception);
            hadStale = context.HasStaleValue;

            return Skip(context);
          }
          catch (OperationCanceledException) when (token.IsCancellationRequested)
          {
            throw;
          }
          catch (Exception exception)
          {
            // Falha da origem: o motor aplica o fail-safe e, sem valor vencido, relança o embrulho
            throw new CacheFactoryException(exception);
          }

          if (produced is null)
          {
            invalidResult = true;

            return Skip(context);
          }

          if (!produced.Found)
          {
            engine.ApplyNegativeDuration(context.Options, options);
          }

          return produced;
        },
        default,
        entryOptions,
        CacheKeys.ScopeTags(options.Tags, prefix),
        detached ? new CancellationTokenSource().Token : cancellationToken);

      envelope = detached
        ? await WaitAsync(pending, cancellationToken).ConfigureAwait(false)
        : await pending.ConfigureAwait(false);
    }
    catch (CacheFactoryException exception)
    {
      // A exceção do factory chega a quem chamou como foi lançada
      ExceptionDispatchInfo.Capture(exception.InnerException!).Throw();
      throw;
    }
    catch (InvalidCastException exception)
    {
      throw new InternalServerErrorException($"Cache.TypeMismatch;{key}", exception);
    }

    if (answer is not null)
    {
      // O valor vencido não vale mais: a origem disse que ele não existe (ou não pode ser lido)
      if (hadStale)
      {
        await engine.Cache.RemoveAsync(fullKey, null, CancellationToken.None).ConfigureAwait(false);
      }

      answer.Throw();
    }

    if (invalidResult)
    {
      throw new InternalServerErrorException("Cache.Factory.ResultInvalid");
    }

    return envelope;
  }

  /// <summary>
  /// Espera o motor até o cancelamento de quem chamou, sem cancelar o motor.
  /// </summary>
  /// <typeparam name="TResult">O tipo do resultado.</typeparam>
  /// <param name="pending">A chamada ao motor.</param>
  /// <param name="cancellationToken">O token de quem chamou.</param>
  /// <returns>O resultado do motor.</returns>
  /// <exception cref="OperationCanceledException">Quando quem chamou cancela antes do fim.</exception>
  private static async ValueTask<TResult> WaitAsync<TResult>(ValueTask<TResult> pending, CancellationToken cancellationToken)
  {
    // O valor guardado na memória chega pronto, sem uma tarefa para esperar
    if (pending.IsCompleted)
    {
      return await pending.ConfigureAwait(false);
    }

    var task = pending.AsTask();

    try
    {
      return await task.WaitAsync(cancellationToken).ConfigureAwait(false);
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
    {
      // Ninguém mais espera a chamada: a falha dela é lida aqui, para não chegar ao UnobservedTaskException da aplicação
      _ = task.ContinueWith(
        static finished => _ = finished.Exception,
        CancellationToken.None,
        TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
        TaskScheduler.Default);

      throw;
    }
  }

  /// <summary>
  /// Lê a entrada do motor sem consultar a origem.
  /// </summary>
  /// <typeparam name="T">O tipo do valor.</typeparam>
  /// <param name="key">A chave da aplicação, para as mensagens.</param>
  /// <param name="fullKey">A chave com o prefixo do escopo.</param>
  /// <param name="cancellationToken">O token de cancelamento.</param>
  /// <returns>O valor, a ausência ou nada guardado.</returns>
  private async ValueTask<CacheResult<T>> TryGetEnvelopeAsync<T>(string key, string fullKey, CancellationToken cancellationToken)
  {
    try
    {
      var maybe = await engine.Cache.TryGetAsync<CacheEnvelope<T>>(fullKey, null, cancellationToken).ConfigureAwait(false);

      return maybe.HasValue ? maybe.Value.ToResult() : CacheResult<T>.Miss;
    }
    catch (InvalidCastException exception)
    {
      throw new InternalServerErrorException($"Cache.TypeMismatch;{key}", exception);
    }
  }

  /// <summary>
  /// Obtém o prefixo do escopo.
  /// </summary>
  /// <param name="scope">O escopo.</param>
  /// <param name="prefix">O prefixo, quando o escopo está disponível.</param>
  /// <returns>Falso só no escopo do tenant, com isolamento por tenant e sem tenant corrente.</returns>
  /// <exception cref="InternalServerErrorException">Quando o escopo não existe.</exception>
  private bool TryGetPrefix(ECacheScope scope, out string prefix)
  {
    switch (scope)
    {
      case ECacheScope.Shared:
        prefix = CacheKeys.SharedPrefix;

        return true;

      case ECacheScope.Tenant when !_tenantScope:
        prefix = CacheKeys.SharedPrefix;

        return true;

      case ECacheScope.Tenant:
        // Lido a cada operação; Guid.Empty conta como ausente, como no ITenantProvider
        var tenantId = tenantProvider!.TenantId;

        if (tenantId is not { } tenant || tenant == Guid.Empty)
        {
          prefix = string.Empty;

          return false;
        }

        prefix = CacheKeys.TenantPrefix(tenant);

        return true;

      default:
        throw new InternalServerErrorException($"Cache.ScopeNotSupported;{scope}");
    }
  }

  /// <summary>
  /// Obtém o prefixo do escopo para uma remoção, que não pode ser ignorada.
  /// </summary>
  /// <param name="scope">O escopo.</param>
  /// <returns>O prefixo.</returns>
  /// <exception cref="InternalServerErrorException">Quando não há tenant corrente no escopo do tenant.</exception>
  private string RequirePrefix(ECacheScope scope)
  {
    // Sem tenant, não há como saber de qual tenant remover: ignorar deixaria o valor antigo no cache em silêncio
    if (!TryGetPrefix(scope, out var prefix))
    {
      throw new InternalServerErrorException("Cache.Tenant.NotResolved");
    }

    return prefix;
  }

  /// <summary>
  /// Indica se a exceção do factory é uma resposta da origem, e não uma falha.
  /// </summary>
  /// <remarks>
  /// Uma <see cref="TooarkException"/> 4xx diz algo sobre o pedido (não existe, não é permitido, é inválido): devolver
  /// o valor vencido no lugar dela esconderia a resposta. O 408 e o 429 são falhas passageiras, como os 5xx, e ligam o
  /// fail-safe.
  /// </remarks>
  /// <param name="exception">A exceção do factory.</param>
  /// <returns>Verdadeiro para uma resposta da origem.</returns>
  private static bool IsAnswer(Exception exception) =>
    exception is TooarkException tooark
    && tooark.GetStatusCode() is var status
    && (int)status is >= 400 and < 500
    && status is not HttpStatusCode.RequestTimeout and not HttpStatusCode.TooManyRequests;

  /// <summary>
  /// Pede ao motor que não grave o resultado desta execução do factory nem o troque pelo valor vencido.
  /// </summary>
  /// <typeparam name="T">O tipo do valor.</typeparam>
  /// <param name="context">O contexto da execução do factory.</param>
  /// <returns>O resultado devolvido ao motor, que não é guardado.</returns>
  private static CacheEnvelope<T> Skip<T>(FusionCacheFactoryExecutionContext<CacheEnvelope<T>> context)
  {
    context.Options.SkipMemoryCacheWrite = true;
    context.Options.SkipDistributedCacheWrite = true;
    context.Options.IsFailSafeEnabled = false;

    return CacheEnvelope<T>.Skipped;
  }

  /// <summary>
  /// Confere o resultado do factory do cache negativo quando ele roda sem o cache.
  /// </summary>
  /// <typeparam name="T">O tipo do valor.</typeparam>
  /// <param name="result">O resultado do factory.</param>
  /// <returns>O mesmo resultado.</returns>
  /// <exception cref="InternalServerErrorException">Quando o factory devolve <see cref="CacheResult{T}.Miss"/>.</exception>
  private static CacheResult<T> EnsureResult<T>(CacheResult<T> result)
  {
    if (result.IsMiss)
    {
      throw new InternalServerErrorException("Cache.Factory.ResultInvalid");
    }

    return result;
  }

  #endregion
}
