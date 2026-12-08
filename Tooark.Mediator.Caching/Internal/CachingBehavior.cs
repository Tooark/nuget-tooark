using Tooark.Caching;
using Tooark.Caching.Interfaces;
using Tooark.Mediator.Behaviors;

namespace Tooark.Mediator.Caching.Internal;

/// <summary>
/// Behavior que guarda no cache a resposta das consultas que implementam <see cref="ICachedQuery{TResponse}"/>.
/// </summary>
/// <remarks>
/// <para>
/// A restrição a <see cref="ICachedQuery{TResponse}"/> mantém as demais requisições fora: o contêiner ignora o behavior
/// ao despachá-las. Num acerto, o behavior devolve a resposta guardada sem chamar a etapa seguinte: os behaviors
/// registrados depois dele (e o handler) não rodam. Registre a validação e a autorização antes do cache.
/// </para>
/// <para>
/// A resposta <c>null</c> é guardada como "não existe", pelo tempo do cache negativo. A consulta despachada dentro de um
/// comando não usa o cache: pode enxergar alterações do comando ainda não confirmadas, que um rollback desfaria.
/// </para>
/// <para>
/// Sem a resposta no cache, o handler roda dentro do factory do motor, que o chama depois das próprias leituras. Com o
/// nível distribuído, o motor lê o Redis antes e chama o factory numa thread do pool: o handler é devolvido ao
/// contexto de sincronização de quem chamou (Blazor Server, WPF, WinForms, MAUI), com o <c>ExecutionContext</c> do
/// factory, e começa nele, como começaria só com a memória. Com a atualização antecipada ligada na consulta, o factory
/// também roda em segundo plano, depois de a chamada ter retornado: ali o handler fica onde o motor o chama, e nunca
/// ocupa o contexto de quem chamou. Sem contexto de sincronização, como no ASP.NET Core e nos workers, nada muda.
/// </para>
/// </remarks>
/// <typeparam name="TRequest">O tipo de consulta que o behavior processa.</typeparam>
/// <typeparam name="TResponse">O tipo de resposta da consulta.</typeparam>
/// <param name="cache">O cache da aplicação.</param>
/// <param name="scope">Os comandos em andamento no escopo, pela cadeia de chamadas.</param>
internal sealed class CachingBehavior<TRequest, TResponse>(ICacheService cache, CacheCommandScope scope)
  : IPipelineBehavior<TRequest, TResponse>
  where TRequest : ICachedQuery<TResponse>
{
  /// <summary>
  /// As opções padrão das consultas: as do cache, sem a atualização antecipada.
  /// </summary>
  private static readonly CacheEntryOptions DefaultOptions = new() { EagerRefresh = false };

  /// <inheritdoc/>
  public async Task<TResponse> HandleAsync(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken = default)
  {
    // Dentro de um comando, a consulta lê a origem, sem ler nem gravar o cache
    if (scope.InCommand)
    {
      return await next(cancellationToken).ConfigureAwait(false);
    }

    var options = request.CacheOptions switch
    {
      null => DefaultOptions,

      // O handler usa o escopo da requisição: renovar em segundo plano só quando a consulta pede
      { EagerRefresh: null } custom => custom with { EagerRefresh = false },

      var custom => custom
    };

    // O contexto de quem chamou, para o handler começar nele quando o motor chama o factory numa thread do pool. Com a
    // atualização antecipada, o factory também roda em segundo plano, depois de a chamada ter retornado: o handler fica
    // onde o motor o chama, para não ocupar o contexto de quem chamou com uma renovação que ninguém espera
    var context = options.EagerRefresh == true ? null : SynchronizationContext.Current;

    var result = await cache.GetOrSetAsync(
      request.CacheKey,
      async token =>
      {
        var response = await RunHandlerAsync(next, context, token).ConfigureAwait(false);

        return response is null ? CacheResult<TResponse>.NotFound : CacheResult<TResponse>.Found(response);
      },
      options,
      cancellationToken).ConfigureAwait(false);

    return result.HasValue ? result.Value! : default!;
  }

  /// <summary>
  /// Roda o handler no contexto de sincronização de quem chamou quando o motor chama o factory numa thread do pool.
  /// </summary>
  /// <remarks>
  /// Só com a memória, o motor chama o factory no contexto de quem chamou, e o handler roda ali mesmo, sem nova
  /// postagem. Postado, o handler roda com o <c>ExecutionContext</c> do factory: os valores de <c>AsyncLocal</c>, como
  /// o <c>Activity.Current</c> e os comandos em andamento, chegam a ele mesmo num contexto que não os leva.
  /// </remarks>
  /// <param name="next">A etapa seguinte do pipeline, que chega ao handler.</param>
  /// <param name="context">O contexto de quem chamou; nulo quando não há para onde devolver o handler.</param>
  /// <param name="token">O token de cancelamento do factory.</param>
  /// <returns>A resposta do handler.</returns>
  private static Task<TResponse> RunHandlerAsync(
    RequestHandlerDelegate<TResponse> next,
    SynchronizationContext? context,
    CancellationToken token
  )
  {
    if (context is null || SynchronizationContext.Current is not null)
    {
      return next(token);
    }

    var call = new PostedHandler(next, token, ExecutionContext.Capture());
    context.Post(static state => ((PostedHandler)state!).Start(), call);

    return call.Completion;
  }

  /// <summary>
  /// O handler postado no contexto de quem chamou, com a tarefa que acompanha a resposta.
  /// </summary>
  /// <param name="next">A etapa seguinte do pipeline, que chega ao handler.</param>
  /// <param name="token">O token de cancelamento do factory.</param>
  /// <param name="flow">O <c>ExecutionContext</c> do factory; nulo quando o fluxo foi suprimido.</param>
  private sealed class PostedHandler(RequestHandlerDelegate<TResponse> next, CancellationToken token, ExecutionContext? flow)
  {
    /// <summary>
    /// Conclui com a resposta ou com a exceção do handler, sem rodar no contexto quem espera por ela.
    /// </summary>
    private readonly TaskCompletionSource<TResponse> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// A tarefa que acompanha a resposta do handler.
    /// </summary>
    internal Task<TResponse> Completion => _completion.Task;

    /// <summary>
    /// Começa o handler na thread do contexto, com o <c>ExecutionContext</c> do factory.
    /// </summary>
    internal void Start()
    {
      if (flow is null)
      {
        _ = RunAsync();

        return;
      }

      ExecutionContext.Run(flow, static state => _ = ((PostedHandler)state!).RunAsync(), this);
    }

    /// <summary>
    /// Roda o handler e repassa a resposta ou a exceção, como foi lançada, a quem espera.
    /// </summary>
    /// <returns>A tarefa do repasse, que nunca falha.</returns>
    private async Task RunAsync()
    {
      try
      {
        _completion.TrySetResult(await next(token).ConfigureAwait(false));
      }
      catch (Exception exception)
      {
        _completion.TrySetException(exception);
      }
    }
  }
}
