using Tooark.Caching.Enums;
using Tooark.Caching.Interfaces;

namespace Tooark.Caching;

/// <summary>
/// Opções de uma entrada do cache, informadas a cada chamada.
/// </summary>
/// <remarks>
/// Tudo é opcional: o que não for informado vem das <see cref="Options.CacheOptions"/>. As opções são imutáveis depois
/// de criadas, então uma instância pode ser guardada num campo estático e usada por todas as chamadas. Um valor
/// inválido falha na chamada, com <c>Cache.Entry.*</c> ou <c>Cache.TagRequired</c>.
/// </remarks>
public sealed record CacheEntryOptions
{
  /// <summary>
  /// As opções padrão: tudo vem das <see cref="Options.CacheOptions"/>.
  /// </summary>
  public static CacheEntryOptions Default { get; } = new();

  /// <summary>
  /// Por quanto tempo o valor vale, maior que zero. Padrão: <c>Cache:DefaultDurationSeconds</c>.
  /// </summary>
  /// <remarks>
  /// Passado o tempo, a próxima leitura busca o valor de novo. Cada gravação ganha um acréscimo aleatório de até
  /// <c>Cache:JitterRatio</c> deste tempo, para que as entradas gravadas juntas não vençam juntas. Com o fail-safe
  /// ligado, o valor vencido continua guardado por mais <c>Cache:FailSafe:MaxStaleSeconds</c>, só para ser devolvido
  /// quando a origem falhar.
  /// </remarks>
  public TimeSpan? Duration { get; init; }

  /// <summary>
  /// Por quanto tempo a resposta "não existe" (<see cref="CacheResult{T}.NotFound"/>) vale, maior que zero. Padrão:
  /// <c>Cache:NegativeDurationSeconds</c>.
  /// </summary>
  /// <remarks>
  /// Só vale para o cache negativo, no factory que devolve <see cref="CacheResult{T}"/>. Um tempo curto limita quanto
  /// tempo um registro recém-criado continua sendo respondido como inexistente.
  /// </remarks>
  public TimeSpan? NegativeDuration { get; init; }

  /// <summary>
  /// Tags da entrada, para remover de uma vez todas as entradas que têm a tag. Padrão: nenhuma.
  /// </summary>
  /// <remarks>
  /// <see cref="ICacheService.RemoveByTagAsync"/> remove as entradas com a tag no mesmo escopo
  /// (<see cref="Scope"/>): a tag de um tenant não alcança as entradas de outro. Uma tag em branco falha com
  /// <c>Cache.TagRequired</c>.
  /// </remarks>
  public IReadOnlyCollection<string>? Tags { get; init; }

  /// <summary>
  /// Escopo da entrada. Padrão: <see cref="ECacheScope.Tenant"/>.
  /// </summary>
  /// <remarks>
  /// Com isolamento por tenant, <see cref="ECacheScope.Tenant"/> guarda uma cópia por tenant e, sem tenant corrente,
  /// não lê nem grava; <see cref="ECacheScope.Shared"/> guarda uma cópia para todos. Veja <see cref="ECacheScope"/>.
  /// </remarks>
  public ECacheScope Scope { get; init; } = ECacheScope.Tenant;

  /// <summary>
  /// Liga ou desliga a atualização antecipada desta entrada. Padrão: <c>Cache:EagerRefresh</c>.
  /// </summary>
  /// <remarks>
  /// Ligada, uma leitura feita depois de <c>Cache:EagerRefreshThreshold</c> do tempo da entrada devolve o valor
  /// guardado e roda o factory em segundo plano, para que a entrada já esteja renovada quando vencer. O factory roda
  /// depois de a chamada ter retornado: ele não pode usar serviços com escopo de quem chamou, como o
  /// <c>DbContext</c> da requisição, que já pode ter sido descartado ou estar em uso.
  /// </remarks>
  public bool? EagerRefresh { get; init; }

  /// <summary>
  /// Consulta o filtro de Bloom antes do factory. Padrão: false.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Só vale com <c>Cache:Bloom:Enabled</c> e no factory que devolve <see cref="CacheResult{T}"/>. Quando o filtro
  /// diz que a chave certamente não existe, a chamada lê o cache e, sem nada guardado, devolve
  /// <see cref="CacheResult{T}.NotFound"/> sem rodar o factory e sem guardar a resposta. No get-or-set sem
  /// <see cref="CacheResult{T}"/>, a chamada falha com <c>Cache.BloomFilter.ResultRequired</c>, com o filtro ligado ou
  /// não, porque não há como devolver "não existe".
  /// </para>
  /// <para>
  /// No <see cref="ICacheService.SetAsync{T}"/>, acrescenta a chave ao filtro. O filtro é de cada instância da
  /// aplicação: veja <see cref="ICacheBloomFilter"/>.
  /// </para>
  /// </remarks>
  public bool UseBloomFilter { get; init; }
}
