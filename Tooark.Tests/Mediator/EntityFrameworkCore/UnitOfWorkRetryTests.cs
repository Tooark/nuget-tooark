using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Tooark.Mediator.Abstractions;
using Tooark.Mediator.EntityFrameworkCore.Enums;
using Tooark.Mediator.EntityFrameworkCore.Injections;
using Tooark.Mediator.Handlers;

namespace Tooark.Tests.Mediator.EntityFrameworkCore;

// Nova tentativa do provedor: a estratégia de execução repete o comando depois de uma falha passageira do banco
public sealed class UnitOfWorkRetryTests : IDisposable
{
  private readonly SqliteConnection _connection;

  public UnitOfWorkRetryTests()
  {
    // SQLite em memória mantém o banco enquanto a conexão estiver aberta
    _connection = new SqliteConnection("DataSource=:memory:");
    _connection.Open();
  }

  public void Dispose() => _connection.Dispose();

  // Testa se a falha passageira na gravação ou na confirmação não altera o resultado do comando, nas duas estratégias
  [Theory]
  [InlineData(EUnitOfWorkStrategy.SaveChanges, FailurePoint.Save, 1)]
  [InlineData(EUnitOfWorkStrategy.Transaction, FailurePoint.Save, 2)]
  [InlineData(EUnitOfWorkStrategy.Transaction, FailurePoint.Commit, 2)]
  public async Task SendAsync_ShouldPersistOnce_WhenTheProviderRetries(EUnitOfWorkStrategy strategy, FailurePoint point, int executions)
  {
    // Arrange
    using var provider = await BuildProviderAsync(strategy, point);
    using var scope = provider.CreateScope();

    // Act
    var balance = await scope.ServiceProvider.GetRequiredService<IMediator>().SendAsync(new Withdraw(10), Token);

    // Assert
    using var verification = provider.CreateScope();
    var context = verification.ServiceProvider.GetRequiredService<BankDbContext>();

    Assert.Equal(90, balance);
    Assert.Equal(90, (await context.Accounts.SingleAsync(Token)).Balance);
    Assert.Equal(1, await context.Movements.CountAsync(Token));
    Assert.Equal(executions, provider.GetRequiredService<Executions>().Count);
    Assert.True(provider.GetRequiredService<TransientFailure>().Failed);
  }

  // Testa se a primeira execução mantém o que a aplicação já tinha no contexto: só a repetição começa do zero
  [Fact]
  public async Task SendAsync_ShouldKeepWhatWasTracked_WhenThereIsNoRetry()
  {
    // Arrange
    using var provider = await BuildProviderAsync(EUnitOfWorkStrategy.Transaction, FailurePoint.None);
    using var scope = provider.CreateScope();
    var context = scope.ServiceProvider.GetRequiredService<BankDbContext>();
    var account = await context.Accounts.SingleAsync(Token);
    context.Movements.Add(new Movement { Id = Guid.NewGuid(), Amount = 0 });

    // Act
    await scope.ServiceProvider.GetRequiredService<IMediator>().SendAsync(new Withdraw(10), Token);

    // Assert
    Assert.Equal(EntityState.Unchanged, context.Entry(account).State);
    Assert.Equal(90, account.Balance);
    Assert.Equal(2, await context.Movements.CountAsync(Token));
  }

  // Testa se a falha ao abrir a transação, com o handler ainda sem rodar, não descarta o que a aplicação tinha pendente
  [Fact]
  public async Task SendAsync_ShouldKeepWhatWasPending_WhenTheTransactionFailsToOpen()
  {
    // Arrange
    using var provider = await BuildProviderAsync(EUnitOfWorkStrategy.Transaction, FailurePoint.Begin);
    using var scope = provider.CreateScope();
    var context = scope.ServiceProvider.GetRequiredService<BankDbContext>();
    var account = await context.Accounts.SingleAsync(Token);
    context.Movements.Add(new Movement { Id = Guid.NewGuid(), Amount = 0 });

    // Act
    var balance = await scope.ServiceProvider.GetRequiredService<IMediator>().SendAsync(new Withdraw(10), Token);

    // Assert
    Assert.Equal(90, balance);
    Assert.Equal(90, account.Balance);
    Assert.Equal(EntityState.Unchanged, context.Entry(account).State);
    Assert.Equal(2, await context.Movements.CountAsync(Token));
    Assert.Equal(1, provider.GetRequiredService<Executions>().Count);
    Assert.True(provider.GetRequiredService<TransientFailure>().Failed);
  }

  private static CancellationToken Token => TestContext.Current.CancellationToken;

  // Monta o container com uma conta de saldo 100, a estratégia que repete e a falha no ponto informado
  private async Task<ServiceProvider> BuildProviderAsync(EUnitOfWorkStrategy strategy, FailurePoint point)
  {
    var failure = new TransientFailure();
    var services = new ServiceCollection();

    services.AddSingleton(failure);
    services.AddSingleton<Executions>();
    services.AddDbContext<BankDbContext>(options => options
      .UseSqlite(_connection, sqlite => sqlite.ExecutionStrategy(dependencies => new RetryStrategy(dependencies)))
      .AddInterceptors(failure, new TransactionFailure(failure)));
    services.AddTransient<IMediator, global::Tooark.Mediator.Mediator>();
    services.AddTransient<IRequestHandler<Withdraw, int>, WithdrawHandler>();
    services.AddTooarkMediatorUnitOfWork<BankDbContext>(strategy);

    var provider = services.BuildServiceProvider();

    using var scope = provider.CreateScope();
    var context = scope.ServiceProvider.GetRequiredService<BankDbContext>();
    await context.Database.EnsureCreatedAsync(Token);
    context.Accounts.Add(new Account { Id = 1, Balance = 100 });
    await context.SaveChangesAsync(Token);

    // A falha só vale para o comando
    failure.Point = point;

    return provider;
  }

  #region Fixtures

  // Onde o banco falha, uma vez
  public enum FailurePoint
  {
    None,
    Begin,
    Save,
    Commit
  }

  public sealed class TransientException() : DbException("falha passageira");

  // Estratégia de execução que repete na falha passageira, como o EnableRetryOnFailure dos provedores
  public sealed class RetryStrategy(ExecutionStrategyDependencies dependencies) : ExecutionStrategy(dependencies, maxRetryCount: 2, maxRetryDelay: TimeSpan.FromMilliseconds(1))
  {
    protected override bool ShouldRetryOn(Exception exception) => exception is TransientException;
  }

  // Falha uma vez ao enviar o INSERT, depois de o handler ter alterado o contexto
  public sealed class TransientFailure : DbCommandInterceptor
  {
    public FailurePoint Point { get; set; }

    public bool Failed { get; private set; }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
      DbCommand command,
      CommandEventData eventData,
      InterceptionResult<DbDataReader> result,
      CancellationToken cancellationToken = default
    )
    {
      if (command.CommandText.Contains("INSERT", StringComparison.Ordinal))
      {
        ThrowOnce(FailurePoint.Save);
      }

      return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }

    public void ThrowOnce(FailurePoint point)
    {
      if (Point == point && !Failed)
      {
        Failed = true;

        throw new TransientException();
      }
    }
  }

  // Falha uma vez ao abrir a transação, antes do handler, ou ao confirmá-la, com tudo já gravado nela
  public sealed class TransactionFailure(TransientFailure failure) : DbTransactionInterceptor
  {
    public override ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(
      DbConnection connection,
      TransactionStartingEventData eventData,
      InterceptionResult<DbTransaction> result,
      CancellationToken cancellationToken = default
    )
    {
      failure.ThrowOnce(FailurePoint.Begin);

      return base.TransactionStartingAsync(connection, eventData, result, cancellationToken);
    }

    public override ValueTask<InterceptionResult> TransactionCommittingAsync(
      DbTransaction transaction,
      TransactionEventData eventData,
      InterceptionResult result,
      CancellationToken cancellationToken = default
    )
    {
      failure.ThrowOnce(FailurePoint.Commit);

      return base.TransactionCommittingAsync(transaction, eventData, result, cancellationToken);
    }
  }

  // Quantas vezes o handler rodou
  public sealed class Executions
  {
    public int Count { get; set; }
  }

  public sealed class Account
  {
    public int Id { get; set; }

    public int Balance { get; set; }
  }

  public sealed class Movement
  {
    public Guid Id { get; set; }

    public int Amount { get; set; }
  }

  public sealed class BankDbContext(DbContextOptions<BankDbContext> options) : DbContext(options)
  {
    public DbSet<Account> Accounts => Set<Account>();

    public DbSet<Movement> Movements => Set<Movement>();
  }

  public sealed record Withdraw(int Amount) : ICommand<int>;

  public sealed class WithdrawHandler(BankDbContext context, Executions executions) : IRequestHandler<Withdraw, int>
  {
    public async Task<int> HandleAsync(Withdraw request, CancellationToken cancellationToken = default)
    {
      executions.Count++;

      var account = await context.Accounts.SingleAsync(cancellationToken);

      account.Balance -= request.Amount;
      context.Movements.Add(new Movement { Id = Guid.NewGuid(), Amount = -request.Amount });

      return account.Balance;
    }
  }

  #endregion
}
