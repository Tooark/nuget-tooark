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

    var result = await cache.GetOrSetAsync(
      request.CacheKey,
      async token =>
      {
        var response = await next(token).ConfigureAwait(false);

        return response is null ? CacheResult<TResponse>.NotFound : CacheResult<TResponse>.Found(response);
      },
      options,
      cancellationToken).ConfigureAwait(false);

    return result.HasValue ? result.Value! : default!;
  }
}
