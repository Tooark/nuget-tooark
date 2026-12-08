using System.Collections.Concurrent;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Tooark.Caching;
using Tooark.Caching.Injections;
using Tooark.Caching.Internal;
using Tooark.Caching.Options;
using Tooark.Exceptions;
using Tooark.Mediator.Abstractions;
using Tooark.Mediator.Caching;
using Tooark.Mediator.Caching.Injections;
using Tooark.Mediator.Handlers;
using ZiggyCreatures.Caching.Fusion.Serialization;
using ZiggyCreatures.Caching.Fusion.Serialization.SystemTextJson;

namespace Tooark.Tests.Mediator.Caching;

/// <summary>
/// Testes do contexto de sincronização em que roda o handler de uma consulta com cache: quando a resposta não está no
/// cache, ele roda dentro do factory do motor (FusionCache), que o chama depois das próprias leituras.
/// </summary>
public class CachingSynchronizationContextTests
{
  #region Helpers

  /// <summary>
  /// Valor de <c>AsyncLocal</c> de quem chamou, que o handler confere.
  /// </summary>
  private static readonly AsyncLocal<string?> Flow = new();

  // Monta o contêiner com o cache em memória e, quando informado, o nível distribuído, como o Tooark.Caching.Distributed
  private static ServiceProvider BuildProvider(
    ContextRecorder recorder,
    IDistributedCache? distributed = null,
    Action<CacheOptions>? configure = null
  )
  {
    var services = new ServiceCollection();

    services.AddSingleton(recorder);
    services.AddSingleton<HandlerState>();
    services.AddTooarkCache(options =>
    {
      options.DefaultDurationSeconds = 60;
      configure?.Invoke(options);
    });

    if (distributed is not null)
    {
      services.AddKeyedSingleton(CacheEngine.Name, distributed);
      services.AddKeyedSingleton<IFusionCacheSerializer>(CacheEngine.Name, new FusionCacheSystemTextJsonSerializer());
    }

    services.AddTransient<IMediator, global::Tooark.Mediator.Mediator>();
    services.AddTransient<IRequestHandler<GetProbe, int>, GetProbeHandler>();
    services.AddTransient<IRequestHandler<GetEagerProbe, int>, GetEagerProbeHandler>();
    services.AddTooarkMediatorCaching();

    return services.BuildServiceProvider();
  }

  // Envia a consulta de dentro do contexto e registra onde o código de quem chamou continua depois dela
  private static async Task<int> SendFromContextAsync(
    ServiceProvider provider,
    ContextRecorder recorder,
    SingleThreadSynchronizationContext context,
    IRequest<int> query,
    CancellationTokenSource? cancellation = null
  )
  {
    using var scope = provider.CreateScope();
    var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
    var response = 0;

    await context.RunAsync(async () =>
    {
      response = await mediator.SendAsync(query, cancellation?.Token ?? TestContext.Current.CancellationToken);
      recorder.Record("caller");
    });

    return response;
  }

  // Envia a consulta de dentro do contexto e bloqueia a thread dele esperando a resposta por um segundo, como um
  // .Wait() ou .Result; devolve se a resposta chegou com a thread bloqueada e a resposta depois de liberá-la
  private static async Task<(bool CompletedWhileBlocked, int Response)> SendBlockingFromContextAsync(
    ServiceProvider provider,
    SingleThreadSynchronizationContext context,
    IRequest<int> query
  )
  {
    using var scope = provider.CreateScope();
    var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
    Task<int>? send = null;
    var completed = false;

    await context.RunAsync(() =>
    {
      send = mediator.SendAsync(query, TestContext.Current.CancellationToken);
      completed = send.Wait(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);

      return Task.CompletedTask;
    });

    var response = await send!.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

    return (completed, response);
  }

  // Espera a condição por até cinco segundos
  private static async Task<bool> WaitUntilAsync(Func<bool> condition)
  {
    for (var attempt = 0; attempt < 100; attempt++)
    {
      if (condition())
      {
        return true;
      }

      await Task.Delay(50, TestContext.Current.CancellationToken);
    }

    return condition();
  }

  #endregion

  #region Context

  // Testa se, só com a memória, o motor chama o factory sem esperar nada antes: o handler começa no contexto de quem
  // enviou a consulta
  [Fact]
  public async Task SendAsync_WithMemoryOnly_ShouldStartTheHandlerOnTheCallerContext()
  {
    // Arrange
    var recorder = new ContextRecorder();
    using var provider = BuildProvider(recorder);
    using var context = new SingleThreadSynchronizationContext();

    // Act
    await SendFromContextAsync(provider, recorder, context, new GetProbe());

    // Assert
    Assert.Equal(["handler", "caller"], recorder.Seen.Select(seen => seen.Point));
    Assert.All(recorder.Seen, seen => Assert.Same(context, seen.Context));
  }

  // Testa se, com o nível distribuído, que lê o Redis antes e chama o factory numa thread do pool, o handler é
  // devolvido ao contexto de quem chamou e começa nele, como só com a memória
  [Fact]
  public async Task SendAsync_WithDistributedLevel_ShouldStartTheHandlerOnTheCallerContext()
  {
    // Arrange
    var recorder = new ContextRecorder();
    using var provider = BuildProvider(recorder, new RemoteDistributedCache());
    using var context = new SingleThreadSynchronizationContext();

    // Act
    var response = await SendFromContextAsync(provider, recorder, context, new GetProbe());

    // Assert
    Assert.Equal(1, response);
    Assert.Equal(["handler", "caller"], recorder.Seen.Select(seen => seen.Point));
    Assert.All(recorder.Seen, seen => Assert.Same(context, seen.Context));
  }

  // Testa se o handler devolvido ao contexto continua nele depois de um await: ele roda ali, e não só começa
  [Fact]
  public async Task SendAsync_WithDistributedLevel_ShouldKeepTheHandlerOnTheCallerContextAfterAnAwait()
  {
    // Arrange
    var recorder = new ContextRecorder();
    using var provider = BuildProvider(recorder, new RemoteDistributedCache());
    using var context = new SingleThreadSynchronizationContext();

    // Act
    await SendFromContextAsync(provider, recorder, context, new GetProbe(Await: true));

    // Assert
    Assert.Equal(["handler", "handler-after-await", "caller"], recorder.Seen.Select(seen => seen.Point));
    Assert.All(recorder.Seen, seen => Assert.Same(context, seen.Context));
  }

  // Testa se o handler devolvido ao contexto recebe os valores de AsyncLocal de quem chamou, mesmo num contexto que não
  // leva o ExecutionContext ao rodar o que é postado nele
  [Fact]
  public async Task SendAsync_WithDistributedLevel_ShouldFlowTheAsyncLocalValuesToTheHandler()
  {
    // Arrange
    var recorder = new ContextRecorder();
    using var provider = BuildProvider(recorder, new RemoteDistributedCache());
    using var context = new SingleThreadSynchronizationContext();
    var state = provider.GetRequiredService<HandlerState>();

    // Act
    await context.RunAsync(async () =>
    {
      Flow.Value = "de-quem-chamou";
      using var scope = provider.CreateScope();
      await scope.ServiceProvider.GetRequiredService<IMediator>().SendAsync(new GetProbe(), TestContext.Current.CancellationToken);
    });

    // Assert
    Assert.Equal(["de-quem-chamou"], state.Flows);
    Assert.Same(context, Assert.Single(recorder.Seen).Context);
  }

  // Testa se, sem contexto de sincronização, como no ASP.NET Core, nada muda: o handler roda onde o motor o chama
  [Fact]
  public async Task SendAsync_WithDistributedLevelAndWithoutContext_ShouldRunTheHandlerWhereTheEngineCallsIt()
  {
    // Arrange
    var recorder = new ContextRecorder();
    using var provider = BuildProvider(recorder, new RemoteDistributedCache());
    using var scope = provider.CreateScope();
    var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();

    // Act
    var response = await Task.Run(() => mediator.SendAsync(new GetProbe(), TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal(1, response);
    Assert.Null(Assert.Single(recorder.Seen).Context);
  }

  #endregion

  #region Blocked context thread

  // Testa se, só com a memória e um handler síncrono, a thread do contexto bloqueada esperando a resposta não trava: o
  // handler roda ali mesmo, dentro da chamada
  [Fact]
  public async Task SendAsync_WithMemoryOnlyASynchronousHandlerAndTheContextThreadBlocked_ShouldComplete()
  {
    // Arrange
    var recorder = new ContextRecorder();
    using var provider = BuildProvider(recorder);
    using var context = new SingleThreadSynchronizationContext();

    // Act
    var (completed, response) = await SendBlockingFromContextAsync(provider, context, new GetProbe());

    // Assert
    Assert.True(completed);
    Assert.Equal(1, response);
  }

  // Testa se, só com a memória, um handler que espera algo que volta ao contexto trava a thread do contexto bloqueada,
  // como antes: a resposta só chega depois de a thread ser liberada
  [Fact]
  public async Task SendAsync_WithMemoryOnlyAnAwaitingHandlerAndTheContextThreadBlocked_ShouldWaitForTheContext()
  {
    // Arrange
    var recorder = new ContextRecorder();
    using var provider = BuildProvider(recorder);
    using var context = new SingleThreadSynchronizationContext();

    // Act
    var (completed, response) = await SendBlockingFromContextAsync(provider, context, new GetProbe(Await: true));

    // Assert
    Assert.False(completed);
    Assert.Equal(1, response);
  }

  // Testa se, com o nível distribuído, a thread do contexto bloqueada esperando a resposta trava mesmo com um handler
  // síncrono: o handler é devolvido ao contexto e espera a thread, e a resposta só chega depois de liberá-la
  [Fact]
  public async Task SendAsync_WithDistributedLevelASynchronousHandlerAndTheContextThreadBlocked_ShouldWaitForTheContext()
  {
    // Arrange
    var recorder = new ContextRecorder();
    using var provider = BuildProvider(recorder, new RemoteDistributedCache());
    using var context = new SingleThreadSynchronizationContext();

    // Act
    var (completed, response) = await SendBlockingFromContextAsync(provider, context, new GetProbe());

    // Assert
    Assert.False(completed);
    Assert.Equal(1, response);
    Assert.Same(context, Assert.Single(recorder.Seen).Context);
  }

  #endregion

  #region Failures

  // Testa se a exceção do handler devolvido ao contexto chega a quem chamou como foi lançada, a mesma instância
  [Fact]
  public async Task SendAsync_WithDistributedLevelAndAFailingHandler_ShouldThrowTheHandlerException()
  {
    // Arrange
    var recorder = new ContextRecorder();
    using var provider = BuildProvider(recorder, new RemoteDistributedCache());
    using var context = new SingleThreadSynchronizationContext();
    var failure = new InvalidOperationException("falha do handler");

    // Act
    var exception = await Record.ExceptionAsync(() => SendFromContextAsync(provider, recorder, context, new GetProbe(Failure: failure)));

    // Assert
    Assert.Same(failure, exception);
    Assert.Same(context, Assert.Single(recorder.Seen).Context);
  }

  // Testa se a resposta 4xx do handler devolvido ao contexto chega a quem chamou, sem guardar nada: a consulta seguinte
  // roda o handler de novo
  [Fact]
  public async Task SendAsync_WithDistributedLevelAndANotFoundHandler_ShouldThrowItAndStoreNothing()
  {
    // Arrange
    var recorder = new ContextRecorder();
    using var provider = BuildProvider(recorder, new RemoteDistributedCache());
    using var context = new SingleThreadSynchronizationContext();
    var query = new GetProbe(Failure: new NotFoundException("NotFound.Record;Sonda"));

    // Act
    var first = await Record.ExceptionAsync(() => SendFromContextAsync(provider, recorder, context, query));
    var second = await Record.ExceptionAsync(() => SendFromContextAsync(provider, recorder, context, query));

    // Assert
    Assert.IsType<NotFoundException>(first);
    Assert.IsType<NotFoundException>(second);
    Assert.Equal(2, recorder.Seen.Count(seen => seen.Point == "handler"));
  }

  // Testa se o cancelamento pedido enquanto o handler devolvido ao contexto roda chega a quem chamou
  [Fact]
  public async Task SendAsync_WithDistributedLevelAndCanceledWhileTheHandlerRuns_ShouldThrowOperationCanceled()
  {
    // Arrange
    var recorder = new ContextRecorder();
    using var provider = BuildProvider(recorder, new RemoteDistributedCache());
    using var context = new SingleThreadSynchronizationContext();
    using var cancellation = new CancellationTokenSource();
    provider.GetRequiredService<HandlerState>().Cancellation = cancellation;

    // Act
    var exception = await Record.ExceptionAsync(() =>
      SendFromContextAsync(provider, recorder, context, new GetProbe(Cancel: true), cancellation));

    // Assert
    Assert.IsAssignableFrom<OperationCanceledException>(exception);
    Assert.Same(context, Assert.Single(recorder.Seen).Context);
  }

  #endregion

  #region Eager refresh

  // Testa se, com a atualização antecipada ligada na consulta, o handler fica onde o motor o chama: com o nível
  // distribuído, numa thread do pool, como antes
  [Fact]
  public async Task SendAsync_WithEagerRefreshAndDistributedLevel_ShouldLeaveTheHandlerWhereTheEngineCallsIt()
  {
    // Arrange
    var recorder = new ContextRecorder();
    using var provider = BuildProvider(recorder, new RemoteDistributedCache());
    using var context = new SingleThreadSynchronizationContext();

    // Act
    await SendFromContextAsync(provider, recorder, context, new GetEagerProbe());

    // Assert
    Assert.Equal(["handler", "caller"], recorder.Seen.Select(seen => seen.Point));
    Assert.Null(recorder.Seen[0].Context);
    Assert.Same(context, recorder.Seen[1].Context);
  }

  // Testa se a renovação em segundo plano da atualização antecipada, que roda depois de a chamada ter retornado, nunca
  // ocupa o contexto de quem chamou
  [Fact]
  public async Task SendAsync_WithEagerRefresh_ShouldNeverRunTheBackgroundRefreshOnTheCallerContext()
  {
    // Arrange
    var recorder = new ContextRecorder();
    using var provider = BuildProvider(recorder, configure: options =>
    {
      options.EagerRefreshThreshold = 0.25;
      options.JitterRatio = 0;
    });
    using var context = new SingleThreadSynchronizationContext();
    await SendFromContextAsync(provider, recorder, context, new GetEagerProbe());
    await Task.Delay(2_000, TestContext.Current.CancellationToken);

    // Act
    var during = await SendFromContextAsync(provider, recorder, context, new GetEagerProbe());
    var refreshed = await WaitUntilAsync(() => recorder.Seen.Count(seen => seen.Point == "handler") == 2);

    // Assert: a leitura devolveu o valor guardado, e a renovação rodou fora do contexto
    var handlers = recorder.Seen.Where(seen => seen.Point == "handler").ToList();
    Assert.Equal(1, during);
    Assert.True(refreshed);
    Assert.Same(context, handlers[0].Context);
    Assert.Null(handlers[1].Context);
  }

  #endregion

  #region Types

  // Estado compartilhado pelos handlers: os valores de AsyncLocal vistos, o cancelamento e o contador da renovação
  public sealed class HandlerState
  {
    private readonly ConcurrentQueue<string?> _flows = new();
    private int _calls;

    public IReadOnlyList<string?> Flows => [.. _flows];

    public CancellationTokenSource? Cancellation { get; set; }

    public void RecordFlow() => _flows.Enqueue(Flow.Value);

    public int NextCall() => Interlocked.Increment(ref _calls);
  }

  public sealed record GetProbe(bool Await = false, Exception? Failure = null, bool Cancel = false) : ICachedQuery<int>
  {
    public string CacheKey => "contexto:sonda";
  }

  public sealed record GetEagerProbe : ICachedQuery<int>
  {
    public string CacheKey => "contexto:sonda-antecipada";

    public CacheEntryOptions? CacheOptions => new() { Duration = TimeSpan.FromSeconds(6), EagerRefresh = true };
  }

  // Handler que registra o contexto em que começa e, conforme a consulta, espera, falha ou cancela
  public sealed class GetProbeHandler(ContextRecorder recorder, HandlerState state) : IRequestHandler<GetProbe, int>
  {
    public async Task<int> HandleAsync(GetProbe request, CancellationToken cancellationToken = default)
    {
      recorder.Record("handler");
      state.RecordFlow();

      if (request.Failure is not null)
      {
        throw request.Failure;
      }

      if (request.Cancel)
      {
        await state.Cancellation!.CancelAsync();
        cancellationToken.ThrowIfCancellationRequested();
      }

      if (request.Await)
      {
        await Task.Delay(10, cancellationToken);
        recorder.Record("handler-after-await");
      }

      return 1;
    }
  }

  // Handler da consulta com atualização antecipada, que devolve um valor novo a cada chamada
  public sealed class GetEagerProbeHandler(ContextRecorder recorder, HandlerState state) : IRequestHandler<GetEagerProbe, int>
  {
    public Task<int> HandleAsync(GetEagerProbe request, CancellationToken cancellationToken = default)
    {
      recorder.Record("handler");

      return Task.FromResult(state.NextCall());
    }
  }

  // Nível distribuído que responde numa thread do pool, como o Redis pela rede
  private sealed class RemoteDistributedCache : IDistributedCache
  {
    private readonly MemoryDistributedCache _inner = new(Options.Create(new MemoryDistributedCacheOptions()));

    public byte[]? Get(string key) => _inner.Get(key);

    public async Task<byte[]?> GetAsync(string key, CancellationToken token = default)
    {
      await Task.Delay(10, token).ConfigureAwait(false);

      return await _inner.GetAsync(key, token).ConfigureAwait(false);
    }

    public void Refresh(string key) => _inner.Refresh(key);

    public Task RefreshAsync(string key, CancellationToken token = default) => _inner.RefreshAsync(key, token);

    public void Remove(string key) => _inner.Remove(key);

    public Task RemoveAsync(string key, CancellationToken token = default) => _inner.RemoveAsync(key, token);

    public void Set(string key, byte[] value, DistributedCacheEntryOptions options) => _inner.Set(key, value, options);

    public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default) =>
      _inner.SetAsync(key, value, options, token);
  }

  #endregion
}
