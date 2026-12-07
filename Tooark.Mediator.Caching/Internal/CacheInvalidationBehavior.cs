using Tooark.Caching.Interfaces;
using Tooark.Exceptions;
using Tooark.Mediator.Abstractions;
using Tooark.Mediator.Behaviors;

namespace Tooark.Mediator.Caching.Internal;

/// <summary>
/// Behavior que remove do cache as chaves e as tags dos comandos, uma vez, depois do comando mais externo.
/// </summary>
/// <remarks>
/// <para>
/// Envolve todos os comandos, para saber quando o mais externo termina; só os que implementam
/// <see cref="ICacheInvalidatingCommand{TResponse}"/> pedem remoções. Registrado antes da unidade de trabalho, fica por
/// fora dela: quando o pipeline do comando mais externo volta sem exceção, a unidade de trabalho já confirmou. Remover
/// antes do commit deixaria uma leitura guardar de novo o valor antigo; remover depois de um rollback removeria o que não
/// mudou.
/// </para>
/// <para>
/// As chaves são lidas quando o comando começa, e uma remoção que não poderia acontecer (chave em branco, escopo do
/// tenant sem tenant corrente) falha antes de o handler rodar, e não depois do commit. A remoção usa um token sem
/// cancelamento: o dado já foi confirmado, e o cache precisa acompanhá-lo mesmo que quem chamou desista.
/// </para>
/// </remarks>
/// <typeparam name="TRequest">O tipo de comando que o behavior processa.</typeparam>
/// <typeparam name="TResponse">O tipo de resposta do comando.</typeparam>
/// <param name="cache">O cache da aplicação.</param>
/// <param name="scope">Os comandos em andamento no escopo, pela cadeia de chamadas.</param>
internal sealed class CacheInvalidationBehavior<TRequest, TResponse>(ICacheService cache, CacheCommandScope scope)
  : IPipelineBehavior<TRequest, TResponse>
  where TRequest : ICommand<TResponse>
{
  /// <inheritdoc/>
  public async Task<TResponse> HandleAsync(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken = default)
  {
    // Aqui, antes de qualquer espera: o comando em andamento passa a valer para tudo o que este método despacha
    var pending = scope.Enter(out var isOutermost);

    try
    {
      if (request is ICacheInvalidatingCommand<TResponse> command)
      {
        Collect(command, pending);
      }

      var response = await next(cancellationToken).ConfigureAwait(false);

      // Só o comando mais externo remove, e só depois de a unidade de trabalho (por dentro deste behavior) confirmar
      if (isOutermost)
      {
        foreach (var removal in pending.Drain())
        {
          if (removal.IsTag)
          {
            await cache.RemoveByTagAsync(removal.Value, removal.Scope, CancellationToken.None).ConfigureAwait(false);
          }
          else
          {
            await cache.RemoveAsync(removal.Value, removal.Scope, CancellationToken.None).ConfigureAwait(false);
          }
        }
      }

      return response;
    }
    finally
    {
      // A falha do comando mais externo descarta o que estava pendente: o rollback não mudou nada. A falha de um
      // aninhado que o externo captura não descarta: a unidade de trabalho do externo ainda grava o que ele alterou
      if (isOutermost)
      {
        scope.Exit(pending);
      }
    }
  }

  /// <summary>
  /// Confere e guarda as remoções pedidas pelo comando.
  /// </summary>
  /// <param name="command">O comando.</param>
  /// <param name="pending">As remoções pendentes do comando mais externo da cadeia.</param>
  /// <exception cref="InternalServerErrorException">Quando uma chave ou tag está em branco, ou o escopo não está disponível.</exception>
  private void Collect(ICacheInvalidatingCommand<TResponse> command, CacheCommandFrame pending)
  {
    var keys = command.InvalidatedCacheKeys ?? [];
    var tags = command.InvalidatedCacheTags ?? [];

    if (keys.Count == 0 && tags.Count == 0)
    {
      return;
    }

    var cacheScope = command.InvalidationScope;

    foreach (var key in keys)
    {
      if (string.IsNullOrWhiteSpace(key))
      {
        throw new InternalServerErrorException("Cache.KeyRequired");
      }
    }

    foreach (var tag in tags)
    {
      if (string.IsNullOrWhiteSpace(tag))
      {
        throw new InternalServerErrorException("Cache.TagRequired");
      }
    }

    // Antes do handler: depois do commit, a falha deixaria o valor antigo no cache e o erro com quem chamou
    if (!cache.IsScopeAvailable(cacheScope))
    {
      throw new InternalServerErrorException("Cache.Tenant.NotResolved");
    }

    foreach (var key in keys)
    {
      pending.Add(new PendingRemoval(key, false, cacheScope));
    }

    foreach (var tag in tags)
    {
      pending.Add(new PendingRemoval(tag, true, cacheScope));
    }
  }
}
