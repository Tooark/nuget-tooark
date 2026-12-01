using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Tooark.Caching.Injections;
using Tooark.Caching.Interfaces;
using Tooark.Caching.Internal;
using Tooark.Mediator.Abstractions;
using Tooark.Mediator.Caching;
using Tooark.Mediator.Caching.Injections;
using Tooark.Mediator.Handlers;

namespace Tooark.Tests.Mediator.Caching;

/// <summary>
/// Testes da invalidação do cache com comandos simultâneos no mesmo escopo e com comandos de outro escopo, pelo
/// mediador de verdade e sem a unidade de trabalho: cada comando mais externo remove depois do próprio fim.
/// </summary>
public class CacheInvalidationConcurrencyTests
{
  // Maior espera de cada etapa do teste
  private static readonly TimeSpan Limite = TimeSpan.FromSeconds(10);

  // Token de cancelamento do teste
  private static CancellationToken Token => TestContext.Current.CancellationToken;

  // Monta o mediador com o cache observado pelo log, sem unidade de trabalho
  private static ServiceProvider Provedor(MediatorCachingLog log, CommandGates portoes)
  {
    var services = new ServiceCollection();

    services.AddSingleton(log);
    services.AddSingleton(portoes);
    services.AddTooarkCache(options => options.DefaultDurationSeconds = 60);
    services.AddScoped<ICacheService>(provider =>
      new SpyCacheService(ActivatorUtilities.CreateInstance<CacheService>(provider), provider.GetRequiredService<MediatorCachingLog>()));

    services.AddTransient<IMediator, global::Tooark.Mediator.Mediator>();
    services.AddTransient<IRequestHandler<GatedCommand, Unit>, GatedCommandHandler>();
    services.AddTransient<IRequestHandler<OuterPublishing, Unit>, OuterPublishingHandler>();
    services.AddTransient<IRequestHandler<OuterWithChildScope, Unit>, OuterWithChildScopeHandler>();
    services.AddTransient<INotifyHandler<TwoCommands>, FirstCommandNotifyHandler>();
    services.AddTransient<INotifyHandler<TwoCommands>, SecondCommandNotifyHandler>();
    services.AddTooarkMediatorCaching();

    return services.BuildServiceProvider();
  }

  // Posição do evento no log, ou -1
  private static int Posicao(IReadOnlyList<string> eventos, string evento) => eventos.ToList().IndexOf(evento);

  // Testa o caso da notificação com dois handlers em paralelo, cada um com um comando: o que termina primeiro remove
  // só as próprias chaves, e o outro remove as dele depois do próprio fim
  [Fact]
  public async Task ParallelCommands_ShouldEachRemoveAfterItsOwnEnd()
  {
    // Arrange
    var log = new MediatorCachingLog();
    var portoes = new CommandGates();
    using var provedor = Provedor(log, portoes);
    using var escopo = provedor.CreateScope();
    var mediador = escopo.ServiceProvider.GetRequiredService<IMediator>();

    // Act: os dois comandos em andamento ao mesmo tempo, no mesmo escopo
    var publicacao = mediador.PublishAsync(new TwoCommands(), Token);
    await Task.WhenAll(portoes.WaitAsync("inicio:a"), portoes.WaitAsync("inicio:b")).WaitAsync(Limite, Token);

    portoes.Open("a");
    await portoes.WaitAsync("fim:a").WaitAsync(Limite, Token);
    var meio = log.Events;

    portoes.Open("b");
    await publicacao.WaitAsync(Limite, Token);
    var fim = log.Events;

    // Assert: com o primeiro terminado, só a chave dele saiu, e o segundo ainda não terminou
    Assert.Contains("remove:a", meio);
    Assert.DoesNotContain("remove:b", meio);
    Assert.DoesNotContain("handler:b:fim", meio);

    Assert.Equal(1, log.Count("remove:a"));
    Assert.Equal(1, log.Count("remove:b"));
    Assert.True(Posicao(fim, "remove:b") > Posicao(fim, "handler:b:fim"), string.Join(" | ", fim));
  }

  // Testa se os comandos em paralelo dentro de outro comando somam as chaves ao externo: tudo sai uma vez, depois de o
  // externo terminar
  [Fact]
  public async Task ParallelCommandsInsideACommand_ShouldRemoveOnceAfterTheOutermost()
  {
    // Arrange
    var log = new MediatorCachingLog();
    var portoes = new CommandGates();
    using var provedor = Provedor(log, portoes);
    using var escopo = provedor.CreateScope();
    var mediador = escopo.ServiceProvider.GetRequiredService<IMediator>();

    // Act
    var envio = mediador.SendAsync(new OuterPublishing(), Token);
    await Task.WhenAll(portoes.WaitAsync("inicio:a"), portoes.WaitAsync("inicio:b")).WaitAsync(Limite, Token);

    portoes.Open("a");
    portoes.Open("b");
    await envio.WaitAsync(Limite, Token);

    // Assert
    var eventos = log.Events;
    var fimDoExterno = Posicao(eventos, "handler:externo:fim");
    var primeiraRemocao = eventos.ToList().FindIndex(evento => evento.StartsWith("remove:", StringComparison.Ordinal));

    Assert.Equal(1, log.Count("remove:a"));
    Assert.Equal(1, log.Count("remove:b"));
    Assert.Equal(1, log.Count("remove:externo"));
    Assert.True(fimDoExterno >= 0 && primeiraRemocao > fimDoExterno, string.Join(" | ", eventos));
  }

  // Testa se o comando enviado por outro escopo, de dentro de um comando, continua sendo o mais externo do escopo
  // dele: remove depois do próprio fim, mesmo que o comando de fora falhe em seguida
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task CommandInAChildScope_ShouldRemoveAfterItsOwnEnd(bool falha)
  {
    // Arrange
    var log = new MediatorCachingLog();
    var portoes = new CommandGates();
    portoes.Open("interno");
    using var provedor = Provedor(log, portoes);
    using var escopo = provedor.CreateScope();
    var mediador = escopo.ServiceProvider.GetRequiredService<IMediator>();

    // Act
    var excecao = await Record.ExceptionAsync(() => mediador.SendAsync(new OuterWithChildScope(falha), Token));

    // Assert
    var eventos = log.Events;
    var remocaoDoInterno = Posicao(eventos, "remove:interno");

    Assert.Equal(falha, excecao is InvalidOperationException);
    Assert.True(remocaoDoInterno >= 0 && remocaoDoInterno < Posicao(eventos, "handler:externo:depois-do-interno"), string.Join(" | ", eventos));
    Assert.Equal(falha ? 0 : 1, log.Count("remove:externo"));
  }
}

/// <summary>
/// Portões dos comandos do teste: cada nome é aberto uma vez, e quem espera por ele segue.
/// </summary>
public sealed class CommandGates
{
  private readonly ConcurrentDictionary<string, TaskCompletionSource> _gates = new();

  public Task WaitAsync(string name) => Gate(name).Task;

  public void Open(string name) => Gate(name).TrySetResult();

  private TaskCompletionSource Gate(string name) =>
    _gates.GetOrAdd(name, _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
}

/// <summary>
/// Comando que invalida a própria chave e só termina quando o portão dela é aberto.
/// </summary>
public sealed record GatedCommand(string Key) : ICacheInvalidatingCommand
{
  public IReadOnlyCollection<string>? InvalidatedCacheKeys => [Key];
}

public sealed class GatedCommandHandler(MediatorCachingLog log, CommandGates gates) : IRequestHandler<GatedCommand, Unit>
{
  public async Task<Unit> HandleAsync(GatedCommand request, CancellationToken cancellationToken = default)
  {
    log.Add($"handler:{request.Key}:inicio");
    gates.Open($"inicio:{request.Key}");

    await gates.WaitAsync(request.Key).WaitAsync(cancellationToken);

    log.Add($"handler:{request.Key}:fim");

    return Unit.Value;
  }
}

/// <summary>
/// Notificação com dois handlers, cada um com um comando.
/// </summary>
public sealed record TwoCommands : INotify;

public sealed class FirstCommandNotifyHandler(IMediator mediator, CommandGates gates) : INotifyHandler<TwoCommands>
{
  public async Task HandleAsync(TwoCommands notify, CancellationToken cancellationToken = default)
  {
    await mediator.SendAsync(new GatedCommand("a"), cancellationToken);

    gates.Open("fim:a");
  }
}

public sealed class SecondCommandNotifyHandler(IMediator mediator, CommandGates gates) : INotifyHandler<TwoCommands>
{
  public async Task HandleAsync(TwoCommands notify, CancellationToken cancellationToken = default)
  {
    await mediator.SendAsync(new GatedCommand("b"), cancellationToken);

    gates.Open("fim:b");
  }
}

/// <summary>
/// Comando que publica a notificação dos dois comandos e termina depois dela.
/// </summary>
public sealed record OuterPublishing : ICacheInvalidatingCommand
{
  public IReadOnlyCollection<string>? InvalidatedCacheKeys => ["externo"];
}

public sealed class OuterPublishingHandler(IMediator mediator, MediatorCachingLog log) : IRequestHandler<OuterPublishing, Unit>
{
  public async Task<Unit> HandleAsync(OuterPublishing request, CancellationToken cancellationToken = default)
  {
    await mediator.PublishAsync(new TwoCommands(), cancellationToken);

    log.Add("handler:externo:fim");

    return Unit.Value;
  }
}

/// <summary>
/// Comando que envia outro por um escopo novo e, se pedido, falha depois dele.
/// </summary>
public sealed record OuterWithChildScope(bool Fail) : ICacheInvalidatingCommand
{
  public IReadOnlyCollection<string>? InvalidatedCacheKeys => ["externo"];
}

public sealed class OuterWithChildScopeHandler(IServiceScopeFactory scopes, MediatorCachingLog log) : IRequestHandler<OuterWithChildScope, Unit>
{
  public async Task<Unit> HandleAsync(OuterWithChildScope request, CancellationToken cancellationToken = default)
  {
    using (var scope = scopes.CreateScope())
    {
      await scope.ServiceProvider.GetRequiredService<IMediator>().SendAsync(new GatedCommand("interno"), cancellationToken);
    }

    log.Add("handler:externo:depois-do-interno");

    if (request.Fail)
    {
      throw new InvalidOperationException("falha depois do comando interno");
    }

    return Unit.Value;
  }
}
