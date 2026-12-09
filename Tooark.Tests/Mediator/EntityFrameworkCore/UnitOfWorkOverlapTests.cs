using System.Collections.Concurrent;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tooark.Exceptions;
using Tooark.Mediator.Abstractions;
using Tooark.Mediator.EntityFrameworkCore.Enums;
using Tooark.Mediator.EntityFrameworkCore.Injections;
using Tooark.Mediator.EntityFrameworkCore.Internal;
using Tooark.Mediator.Handlers;

// O analisador do EF Core marca todo namespace .Internal com EntityFrameworkCore no nome; estes tipos internos são da
// Tooark, vistos pelo InternalsVisibleTo, e não do EF Core
#pragma warning disable EF1001

namespace Tooark.Tests.Mediator.EntityFrameworkCore;

/// <summary>
/// Testes da recusa de comandos sobrepostos no mesmo escopo: a unidade de trabalho aceita um comando por vez, e o que
/// chega com outro ainda em andamento falha com erro explícito, em vez de ter as alterações gravadas pela metade.
/// </summary>
public sealed class UnitOfWorkOverlapTests : IDisposable
{
  // Maior espera de cada etapa do teste
  private static readonly TimeSpan Limite = TimeSpan.FromSeconds(10);

  // Banco em memória, vivo enquanto a conexão estiver aberta
  private readonly SqliteConnection _connection = new("DataSource=:memory:");

  public UnitOfWorkOverlapTests() => _connection.Open();

  public void Dispose() => _connection.Dispose();

  // Token de cancelamento do teste
  private static CancellationToken Token => TestContext.Current.CancellationToken;

  // Monta o mediador com a unidade de trabalho e os comandos do teste
  private ServiceProvider Provedor(EUnitOfWorkStrategy strategy, OverlapGates portoes)
  {
    var services = new ServiceCollection();

    services.AddSingleton(portoes);
    services.AddDbContext<OverlapDbContext>(options => options.UseSqlite(_connection));
    services.AddTransient<IMediator, global::Tooark.Mediator.Mediator>();
    services.AddTransient<IRequestHandler<CreateGatedItem, Unit>, CreateGatedItemHandler>();
    services.AddTransient<IRequestHandler<CreateItemsInParallel, Unit>, CreateItemsInParallelHandler>();
    services.AddTransient<IRequestHandler<CreateItemsInSequence, Unit>, CreateItemsInSequenceHandler>();
    services.AddTransient<INotifyHandler<TwoItems>, FirstItemNotifyHandler>();
    services.AddTransient<INotifyHandler<TwoItems>, SecondItemNotifyHandler>();
    services.AddTooarkMediatorUnitOfWork<OverlapDbContext>(strategy);

    var provider = services.BuildServiceProvider();

    using var scope = provider.CreateScope();
    scope.ServiceProvider.GetRequiredService<OverlapDbContext>().Database.EnsureCreated();

    return provider;
  }

  // Lê os nomes gravados, por um escopo novo
  private static async Task<List<string>> GravadosAsync(ServiceProvider provedor)
  {
    using var scope = provedor.CreateScope();
    var context = scope.ServiceProvider.GetRequiredService<OverlapDbContext>();

    return await context.Items.Select(item => item.Name).OrderBy(name => name).ToListAsync(Token);
  }

  // Testa o caso da notificação com dois handlers em paralelo, cada um com um comando, no mesmo escopo: o segundo
  // comando é recusado antes de o handler dele rodar, e o primeiro grava só o que é dele
  [Theory]
  [InlineData(EUnitOfWorkStrategy.SaveChanges)]
  [InlineData(EUnitOfWorkStrategy.Transaction)]
  public async Task ParallelCommandsInTheSameScope_ShouldRefuseTheSecond(EUnitOfWorkStrategy strategy)
  {
    // Arrange
    var portoes = new OverlapGates();
    using var provedor = Provedor(strategy, portoes);
    using var escopo = provedor.CreateScope();
    var mediador = escopo.ServiceProvider.GetRequiredService<IMediator>();

    // Act
    var publicacao = mediador.PublishAsync(new TwoItems(), Token);
    await portoes.WaitAsync("inicio:a").WaitAsync(Limite, Token);
    portoes.Open("a");
    var excecao = await Assert.ThrowsAsync<InternalServerErrorException>(() => publicacao.WaitAsync(Limite, Token));

    // Assert
    Assert.Contains($"UnitOfWork.CommandOverlap;{typeof(CreateGatedItem).FullName}", excecao.Message);
    Assert.False(portoes.WasOpened("inicio:b"));
    Assert.Equal(["a"], await GravadosAsync(provedor));
  }

  // Testa se, dentro de outro comando, o segundo comando em paralelo também é recusado: o externo falha e nada é gravado
  [Theory]
  [InlineData(EUnitOfWorkStrategy.SaveChanges)]
  [InlineData(EUnitOfWorkStrategy.Transaction)]
  public async Task ParallelCommandsInsideACommand_ShouldFailTheOutermost(EUnitOfWorkStrategy strategy)
  {
    // Arrange
    var portoes = new OverlapGates();
    using var provedor = Provedor(strategy, portoes);
    using var escopo = provedor.CreateScope();
    var mediador = escopo.ServiceProvider.GetRequiredService<IMediator>();

    // Act
    var envio = mediador.SendAsync(new CreateItemsInParallel(), Token);
    await portoes.WaitAsync("inicio:a").WaitAsync(Limite, Token);
    portoes.Open("a");
    var excecao = await Assert.ThrowsAsync<InternalServerErrorException>(() => envio.WaitAsync(Limite, Token));

    // Assert
    Assert.Contains("UnitOfWork.CommandOverlap", excecao.Message);
    Assert.Empty(await GravadosAsync(provedor));
  }

  // Testa se os comandos em sequência continuam aceitos, no topo e aninhados, e se o escopo continua utilizável
  // depois de uma recusa
  [Theory]
  [InlineData(EUnitOfWorkStrategy.SaveChanges)]
  [InlineData(EUnitOfWorkStrategy.Transaction)]
  public async Task SequentialCommands_ShouldStillWork_AlsoAfterARefusal(EUnitOfWorkStrategy strategy)
  {
    // Arrange
    var portoes = new OverlapGates();
    portoes.Open("c");
    portoes.Open("d");
    portoes.Open("e");
    using var provedor = Provedor(strategy, portoes);
    using var escopo = provedor.CreateScope();
    var mediador = escopo.ServiceProvider.GetRequiredService<IMediator>();

    // Act: uma recusa, depois comandos em sequência no mesmo escopo
    var publicacao = mediador.PublishAsync(new TwoItems(), Token);
    await portoes.WaitAsync("inicio:a").WaitAsync(Limite, Token);
    portoes.Open("a");
    await Assert.ThrowsAsync<InternalServerErrorException>(() => publicacao.WaitAsync(Limite, Token));

    await mediador.SendAsync(new CreateGatedItem("c"), Token);
    await mediador.SendAsync(new CreateItemsInSequence(), Token);

    // Assert
    Assert.Equal(["a", "c", "d", "e"], await GravadosAsync(provedor));
  }

  // Testa o controle do escopo: os comandos em sequência entram um depois do outro, o aninhado não é o mais externo,
  // e o que chega com outro em andamento no mesmo ponto é recusado
  [Fact]
  public void Scope_ShouldAcceptOneCommandAtATimePerLevel()
  {
    // Arrange
    var scope = new UnitOfWorkScope();

    // Act
    var externo = scope.Enter(typeof(CreateGatedItem));
    var aninhado = scope.Enter(typeof(CreateGatedItem));
    var neto = scope.Enter(typeof(CreateGatedItem));
    scope.Exit(neto);
    scope.Exit(aninhado);
    var segundoAninhado = scope.Enter(typeof(CreateGatedItem));
    scope.Exit(segundoAninhado);
    scope.Exit(externo);
    var seguinte = scope.Enter(typeof(CreateGatedItem));
    scope.Exit(seguinte);

    // Assert
    Assert.True(externo.IsOutermost);
    Assert.False(aninhado.IsOutermost);
    Assert.False(neto.IsOutermost);
    Assert.False(segundoAninhado.IsOutermost);
    Assert.True(seguinte.IsOutermost);
    Assert.False(externo.IsActive);
  }

  // Testa os estados de borda do controle: o comando já encerrado que ficou na cadeia de chamadas (trabalho deixado
  // sem aguardar) não é pai de ninguém, e sair de um comando que não é o da cadeia atual não mexe nela
  [Fact]
  public void Scope_ShouldIgnoreAFinishedCommandLeftInTheCallChain()
  {
    // Arrange
    var scope = new UnitOfWorkScope();
    var raiz = new UnitOfWorkCommand(null);

    // Act: o primeiro termina sem passar pela saída do escopo, e fica como o comando da cadeia
    var esquecido = scope.Enter(typeof(CreateGatedItem));
    esquecido.Finish();
    var seguinte = scope.Enter(typeof(CreateGatedItem));
    scope.Exit(esquecido);
    var aninhado = scope.Enter(typeof(CreateGatedItem));
    scope.Exit(aninhado);
    scope.Exit(seguinte);
    raiz.Finish();

    // Assert
    Assert.True(seguinte.IsOutermost);
    Assert.False(aninhado.IsOutermost);
    Assert.Same(seguinte, aninhado.Parent);
    Assert.False(raiz.IsOutermost);
    Assert.False(raiz.IsActive);
  }

  // Testa se dois comandos lado a lado no mesmo escopo são recusados, e se escopos diferentes não se enxergam
  [Fact]
  public async Task Scope_ShouldRefuseACommandBesideAnother()
  {
    // Arrange
    var scope = new UnitOfWorkScope();
    var outro = new UnitOfWorkScope();
    var portao = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    async Task<bool> ComandoAsync(UnitOfWorkScope alvo)
    {
      var comando = alvo.Enter(typeof(CreateGatedItem));

      try
      {
        await portao.Task;

        return comando.IsOutermost;
      }
      finally
      {
        alvo.Exit(comando);
      }
    }

    // Act
    var primeiro = ComandoAsync(scope);
    var segundo = ComandoAsync(scope);
    var doOutroEscopo = ComandoAsync(outro);
    portao.SetResult();

    // Assert
    var excecao = await Assert.ThrowsAsync<InternalServerErrorException>(() => segundo);
    Assert.Contains("UnitOfWork.CommandOverlap", excecao.Message);
    Assert.True(await primeiro);
    Assert.True(await doOutroEscopo);
    Assert.True(await ComandoAsync(scope));
  }
}

/// <summary>
/// Portões dos comandos do teste: cada nome é aberto uma vez, e quem espera por ele segue.
/// </summary>
public sealed class OverlapGates
{
  private readonly ConcurrentDictionary<string, TaskCompletionSource> _gates = new();

  public Task WaitAsync(string name) => Gate(name).Task;

  public void Open(string name) => Gate(name).TrySetResult();

  public bool WasOpened(string name) => _gates.TryGetValue(name, out var gate) && gate.Task.IsCompleted;

  private TaskCompletionSource Gate(string name) =>
    _gates.GetOrAdd(name, _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
}

public sealed class OverlapItem
{
  public Guid Id { get; set; }

  public string Name { get; set; } = string.Empty;
}

public sealed class OverlapDbContext(DbContextOptions<OverlapDbContext> options) : DbContext(options)
{
  public DbSet<OverlapItem> Items => Set<OverlapItem>();
}

/// <summary>
/// Comando que inclui um item e só termina quando o portão dele é aberto, sem tocar o banco enquanto espera.
/// </summary>
public sealed record CreateGatedItem(string Name) : ICommand;

public sealed class CreateGatedItemHandler(OverlapDbContext context, OverlapGates gates) : IRequestHandler<CreateGatedItem, Unit>
{
  public async Task<Unit> HandleAsync(CreateGatedItem request, CancellationToken cancellationToken = default)
  {
    context.Items.Add(new OverlapItem { Id = Guid.NewGuid(), Name = request.Name });
    gates.Open($"inicio:{request.Name}");

    await gates.WaitAsync(request.Name).WaitAsync(cancellationToken);

    return Unit.Value;
  }
}

/// <summary>
/// Notificação com dois handlers, cada um com um comando.
/// </summary>
public sealed record TwoItems : INotify;

public sealed class FirstItemNotifyHandler(IMediator mediator) : INotifyHandler<TwoItems>
{
  public Task HandleAsync(TwoItems notify, CancellationToken cancellationToken = default) =>
    mediator.SendAsync(new CreateGatedItem("a"), cancellationToken);
}

public sealed class SecondItemNotifyHandler(IMediator mediator) : INotifyHandler<TwoItems>
{
  public Task HandleAsync(TwoItems notify, CancellationToken cancellationToken = default) =>
    mediator.SendAsync(new CreateGatedItem("b"), cancellationToken);
}

/// <summary>
/// Comando que publica a notificação dos dois comandos em paralelo.
/// </summary>
public sealed record CreateItemsInParallel : ICommand;

public sealed class CreateItemsInParallelHandler(IMediator mediator) : IRequestHandler<CreateItemsInParallel, Unit>
{
  public async Task<Unit> HandleAsync(CreateItemsInParallel request, CancellationToken cancellationToken = default)
  {
    await mediator.PublishAsync(new TwoItems(), cancellationToken);

    return Unit.Value;
  }
}

/// <summary>
/// Comando que envia dois comandos, um depois do outro.
/// </summary>
public sealed record CreateItemsInSequence : ICommand;

public sealed class CreateItemsInSequenceHandler(IMediator mediator) : IRequestHandler<CreateItemsInSequence, Unit>
{
  public async Task<Unit> HandleAsync(CreateItemsInSequence request, CancellationToken cancellationToken = default)
  {
    await mediator.SendAsync(new CreateGatedItem("d"), cancellationToken);
    await mediator.SendAsync(new CreateGatedItem("e"), cancellationToken);

    return Unit.Value;
  }
}
