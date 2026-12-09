using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Tooark.Mediator.Abstractions;
using Tooark.Mediator.EntityFrameworkCore.Enums;
using Tooark.Mediator.EntityFrameworkCore.Injections;
using Tooark.Mediator.Handlers;

namespace Tooark.Tests.Mediator.EntityFrameworkCore;

/// <summary>
/// Testes do contexto de sincronização de quem chama, que a unidade de trabalho mantém para o código da aplicação: o
/// handler, sob a transação, e o <c>SaveChangesAsync</c> do contexto da aplicação, depois do handler.
/// </summary>
public class UnitOfWorkSynchronizationContextTests : IDisposable
{
  private readonly SqliteConnection _connection;

  public UnitOfWorkSynchronizationContextTests()
  {
    // SQLite em memória mantém o banco enquanto a conexão estiver aberta
    _connection = new SqliteConnection("DataSource=:memory:");
    _connection.Open();
  }

  public void Dispose()
  {
    _connection.Dispose();

    GC.SuppressFinalize(this);
  }

  // Monta o container com o contexto, o mediador e a unidade de trabalho na estratégia informada. O interceptor faz a
  // abertura da transação terminar numa thread do pool, como num banco remoto: com o SQLite ela termina na hora
  private ServiceProvider BuildProvider(EUnitOfWorkStrategy strategy, ContextRecorder recorder)
  {
    var services = new ServiceCollection();

    services.AddSingleton(recorder);
    services.AddDbContext<ContextProbeDbContext>(options => options
      .UseSqlite(_connection)
      .AddInterceptors(new YieldingTransactionInterceptor()));
    services.AddTransient<IMediator, global::Tooark.Mediator.Mediator>();
    services.AddTransient<IRequestHandler<CreateProbe, Guid>, CreateProbeHandler>();
    services.AddTooarkMediatorUnitOfWork<ContextProbeDbContext>(strategy);

    var provider = services.BuildServiceProvider();

    using var scope = provider.CreateScope();
    scope.ServiceProvider.GetRequiredService<ContextProbeDbContext>().Database.EnsureCreated();

    return provider;
  }

  // Testa se o handler e o SaveChangesAsync do contexto da aplicação rodam no contexto de quem enviou o comando, nas
  // duas estratégias: na transação, o handler vem depois da abertura da transação; nas duas, o SaveChangesAsync vem
  // depois do handler, que aqui termina numa thread do pool
  [Theory]
  [InlineData(EUnitOfWorkStrategy.SaveChanges)]
  [InlineData(EUnitOfWorkStrategy.Transaction)]
  public async Task SendAsync_ShouldRunTheApplicationCodeOnTheCallerContext(EUnitOfWorkStrategy strategy)
  {
    // Arrange
    var recorder = new ContextRecorder();
    using var provider = BuildProvider(strategy, recorder);
    using var scope = provider.CreateScope();
    var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
    using var context = new SingleThreadSynchronizationContext();

    // Act
    await context.RunAsync(() => mediator.SendAsync(new CreateProbe(), TestContext.Current.CancellationToken));

    // Assert
    Assert.Equal(["handler", "save"], recorder.Seen.Select(seen => seen.Point));
    Assert.All(recorder.Seen, seen => Assert.Same(context, seen.Context));
  }

  public sealed class ProbeEntity
  {
    public Guid Id { get; set; }
  }

  // Contexto da aplicação com o SaveChangesAsync sobrescrito, como o de quem audita ou publica eventos de domínio
  public sealed class ContextProbeDbContext(DbContextOptions<ContextProbeDbContext> options, ContextRecorder recorder)
    : DbContext(options)
  {
    public DbSet<ProbeEntity> Probes => Set<ProbeEntity>();

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
      recorder.Record("save");

      return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }
  }

  // Interceptor que faz a abertura da transação terminar numa thread do pool
  private sealed class YieldingTransactionInterceptor : DbTransactionInterceptor
  {
    public override async ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(
      DbConnection connection,
      TransactionStartingEventData eventData,
      InterceptionResult<DbTransaction> result,
      CancellationToken cancellationToken = default)
    {
      await Task.Delay(10, cancellationToken).ConfigureAwait(false);

      return result;
    }
  }

  public sealed record CreateProbe : ICommand<Guid>;

  // Handler que termina numa thread do pool, como um handler que usa ConfigureAwait(false) no próprio código
  public sealed class CreateProbeHandler(ContextProbeDbContext context, ContextRecorder recorder)
    : IRequestHandler<CreateProbe, Guid>
  {
    public async Task<Guid> HandleAsync(CreateProbe request, CancellationToken cancellationToken = default)
    {
      recorder.Record("handler");

      var probe = new ProbeEntity { Id = Guid.NewGuid() };
      context.Probes.Add(probe);

      await Task.Delay(10, cancellationToken).ConfigureAwait(false);

      return probe.Id;
    }
  }
}
