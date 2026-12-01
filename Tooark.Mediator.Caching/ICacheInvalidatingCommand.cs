using Tooark.Caching.Enums;
using Tooark.Mediator.Abstractions;

namespace Tooark.Mediator.Caching;

/// <summary>
/// Define um comando que remove chaves e tags do cache depois de concluído.
/// </summary>
/// <remarks>
/// <para>
/// Com o <c>AddTooarkMediatorCaching</c> registrado, as chaves e as tags são lidas quando o comando começa e removidas
/// uma vez só, quando o comando mais externo termina sem exceção: depois do commit da unidade de trabalho do
/// <c>Tooark.Mediator.EntityFrameworkCore</c>, que precisa estar registrada depois do cache. Comandos aninhados somam
/// as próprias chaves às do externo. Quando o comando mais externo falha, nada é removido: o rollback não mudou os
/// dados. A falha de um aninhado que o externo captura não descarta as chaves dele, porque a unidade de trabalho do
/// externo ainda grava o que ele alterou.
/// </para>
/// <para>
/// No escopo do tenant, com o isolamento por tenant do cache ligado e sem tenant corrente, o comando falha com
/// <c>Cache.Tenant.NotResolved</c> antes de o handler rodar, e não depois do commit: informe o tenant do escopo, como
/// para gravar as entidades do tenant.
/// </para>
/// </remarks>
/// <typeparam name="TResponse">O tipo de resposta do comando.</typeparam>
public interface ICacheInvalidatingCommand<TResponse> : ICommand<TResponse>
{
  /// <summary>
  /// As chaves a remover, as mesmas das consultas (<see cref="ICachedQuery{TResponse}.CacheKey"/>). Padrão: nenhuma.
  /// </summary>
  /// <remarks>Uma chave em branco falha com <c>Cache.KeyRequired</c>, antes de o handler rodar.</remarks>
  IReadOnlyCollection<string>? InvalidatedCacheKeys => null;

  /// <summary>
  /// As tags a remover: todas as respostas com a tag saem do cache. Padrão: nenhuma.
  /// </summary>
  /// <remarks>Uma tag em branco falha com <c>Cache.TagRequired</c>, antes de o handler rodar.</remarks>
  IReadOnlyCollection<string>? InvalidatedCacheTags => null;

  /// <summary>
  /// O escopo das chaves e das tags. Padrão: <see cref="ECacheScope.Tenant"/>.
  /// </summary>
  /// <remarks>
  /// <see cref="ECacheScope.Tenant"/> remove as entradas do tenant corrente; <see cref="ECacheScope.Shared"/>, as
  /// compartilhadas por todos os tenants.
  /// </remarks>
  ECacheScope InvalidationScope => ECacheScope.Tenant;
}

/// <summary>
/// Define um comando sem resposta que remove chaves e tags do cache depois de concluído.
/// </summary>
/// <remarks>
/// Atalho para <see cref="ICacheInvalidatingCommand{TResponse}"/> com <see cref="Unit"/>, como o <see cref="ICommand"/>.
/// </remarks>
public interface ICacheInvalidatingCommand : ICacheInvalidatingCommand<Unit>, ICommand
{ }
