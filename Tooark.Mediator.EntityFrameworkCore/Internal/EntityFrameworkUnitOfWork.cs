using Microsoft.EntityFrameworkCore;
using Tooark.Mediator.EntityFrameworkCore.Interfaces;

namespace Tooark.Mediator.EntityFrameworkCore.Internal;

/// <summary>
/// Implementação da unidade de trabalho sobre um contexto do Entity Framework Core.
/// </summary>
/// <remarks>
/// Registrada fechada sobre o contexto informado em <c>AddTooarkMediatorUnitOfWork</c>, o que mantém o
/// behavior com os dois parâmetros genéricos exigidos pelo pipeline.
/// </remarks>
/// <typeparam name="TContext">O tipo do contexto do Entity Framework Core.</typeparam>
/// <param name="context">O contexto do Entity Framework Core.</param>
internal sealed class EntityFrameworkUnitOfWork<TContext>(TContext context) : IUnitOfWork
  where TContext : DbContext
{
  /// <inheritdoc/>
  public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
  {
    return context.SaveChangesAsync(cancellationToken);
  }

  /// <inheritdoc/>
  public Task<TResult> ExecuteInTransactionAsync<TResult>(Func<CancellationToken, Task<TResult>> operation, CancellationToken cancellationToken = default)
  {
    // A estratégia de resiliência do provedor pode reexecutar a operação, então a transação explícita
    // precisa ser aberta dentro dela: abrir por fora lança quando há retentativa configurada.
    var strategy = context.Database.CreateExecutionStrategy();
    var executed = false;

    return strategy.ExecuteAsync(async token =>
    {
      // O rollback desfaz o banco, e não o contexto: sem a limpeza, a nova execução receberia das consultas as entidades
      // já alteradas pela anterior e gravaria de novo o que ela incluiu. A primeira não limpa, para não descartar o que
      // a aplicação já tinha no contexto
      if (executed)
      {
        context.ChangeTracker.Clear();
      }

      // Os dois awaits voltam ao contexto de sincronização de quem chamou, porque o que vem depois é código da
      // aplicação: o resto do pipeline com o handler, e o SaveChangesAsync do contexto da aplicação, que pode estar
      // sobrescrito. Com false, num app Blazor Server, WPF ou WinForms, os dois rodariam numa thread do pool
      var transaction = await context.Database.BeginTransactionAsync(token).ConfigureAwait(true);
      await using var _ = transaction.ConfigureAwait(false);

      // Daqui em diante o handler pode ter alterado o contexto. A falha ao abrir a conexão vem antes, e a tentativa que a
      // sucede não descarta nada
      executed = true;

      var result = await operation(token).ConfigureAwait(true);

      await context.SaveChangesAsync(token).ConfigureAwait(false);
      await transaction.CommitAsync(token).ConfigureAwait(false);

      return result;
    }, cancellationToken);
  }
}
