using Tooark.Caching;
using Tooark.Mediator.Abstractions;

namespace Tooark.Mediator.Caching;

/// <summary>
/// Define uma consulta cuja resposta fica no cache, pela chave que ela informa.
/// </summary>
/// <remarks>
/// <para>
/// Com o <c>AddTooarkMediatorCaching</c> registrado, a primeira execução roda o handler e guarda a resposta; as
/// seguintes, até o tempo da entrada acabar ou a chave ser removida, devolvem a resposta guardada sem chamar o handler.
/// Chamadas simultâneas pela mesma chave rodam o handler uma vez só.
/// </para>
/// <para>
/// Uma resposta <c>null</c> é guardada como "não existe", pelo tempo do cache negativo
/// (<see cref="CacheEntryOptions.NegativeDuration"/> ou <c>Cache:NegativeDurationSeconds</c>). Um handler que lança,
/// como a <c>NotFoundException</c>, não guarda nada. A consulta despachada dentro de um comando não usa o cache: lê a
/// origem, que pode ter alterações ainda não confirmadas.
/// </para>
/// <para>
/// A resposta é guardada como referência na memória e devolvida a todos os leitores: use um tipo imutável (record,
/// DTO), nunca entidades rastreadas pelo <c>DbContext</c>. Com o nível distribuído, ela precisa ir e voltar pelo
/// <c>System.Text.Json</c>.
/// </para>
/// </remarks>
/// <typeparam name="TResponse">O tipo de resposta da consulta.</typeparam>
public interface ICachedQuery<TResponse> : IQuery<TResponse>
{
  /// <summary>
  /// A chave da resposta no cache, sem o tenant, que o cache acrescenta.
  /// </summary>
  /// <remarks>
  /// Inclua na chave tudo o que muda a resposta (<c>$"produto:{Id}"</c>, <c>$"produtos:pagina:{Pagina}"</c>): duas
  /// consultas com a mesma chave recebem a mesma resposta. Uma chave em branco falha com <c>Cache.KeyRequired</c>.
  /// </remarks>
  string CacheKey { get; }

  /// <summary>
  /// Opções da entrada: tempo, tempo do cache negativo, tags e escopo. Padrão: as opções do cache, sem a atualização
  /// antecipada.
  /// </summary>
  /// <remarks>
  /// Com <see cref="CacheEntryOptions.Tags"/>, um comando remove de uma vez todas as respostas com a tag. A atualização
  /// antecipada só vale quando a consulta a liga aqui (<see cref="CacheEntryOptions.EagerRefresh"/>): ela roda o handler
  /// em segundo plano, depois de a requisição terminar, quando o <c>DbContext</c> dela já foi descartado.
  /// </remarks>
  CacheEntryOptions? CacheOptions => null;
}
