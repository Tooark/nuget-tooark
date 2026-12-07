using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Tooark.Caching.Injections;
using Tooark.Caching.Internal;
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
  // Monta o contêiner com o cache em memória e, quando informado, o nível distribuído, como o Tooark.Caching.Distributed
  private static ServiceProvider BuildProvider(ContextRecorder recorder, IDistributedCache? distributed = null)
  {
    var services = new ServiceCollection();

    services.AddSingleton(recorder);
    services.AddTooarkCache(options => options.DefaultDurationSeconds = 60);

    if (distributed is not null)
    {
      services.AddKeyedSingleton(CacheEngine.Name, distributed);
      services.AddKeyedSingleton<IFusionCacheSerializer>(CacheEngine.Name, new FusionCacheSystemTextJsonSerializer());
    }

    services.AddTransient<IMediator, global::Tooark.Mediator.Mediator>();
    services.AddTransient<IRequestHandler<GetProbe, int>, GetProbeHandler>();
    services.AddTooarkMediatorCaching();

    return services.BuildServiceProvider();
  }

  // Envia a consulta de dentro do contexto e registra onde o código de quem chamou continua depois dela
  private static async Task SendFromContextAsync(ServiceProvider provider, ContextRecorder recorder, SingleThreadSynchronizationContext context)
  {
    using var scope = provider.CreateScope();
    var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();

    await context.RunAsync(async () =>
    {
      await mediator.SendAsync(new GetProbe(), TestContext.Current.CancellationToken);
      recorder.Record("caller");
    });
  }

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
    await SendFromContextAsync(provider, recorder, context);

    // Assert
    Assert.Equal(["handler", "caller"], recorder.Seen.Select(seen => seen.Point));
    Assert.All(recorder.Seen, seen => Assert.Same(context, seen.Context));
  }

  // Testa se, com o nível distribuído, o motor lê o Redis antes de chamar o factory, e o handler começa numa thread do
  // pool, sem o contexto de quem chamou; o código de quem chamou, depois do SendAsync, continua no contexto dele
  [Fact]
  public async Task SendAsync_WithDistributedLevel_ShouldStartTheHandlerOnAThreadPoolThread()
  {
    // Arrange
    var recorder = new ContextRecorder();
    using var provider = BuildProvider(recorder, new RemoteDistributedCache());
    using var context = new SingleThreadSynchronizationContext();

    // Act
    await SendFromContextAsync(provider, recorder, context);

    // Assert
    Assert.Equal(["handler", "caller"], recorder.Seen.Select(seen => seen.Point));
    Assert.Null(recorder.Seen[0].Context);
    Assert.Same(context, recorder.Seen[1].Context);
  }

  public sealed record GetProbe : ICachedQuery<int>
  {
    public string CacheKey => "contexto:sonda";
  }

  // Handler que registra o contexto em que começa
  public sealed class GetProbeHandler(ContextRecorder recorder) : IRequestHandler<GetProbe, int>
  {
    public Task<int> HandleAsync(GetProbe request, CancellationToken cancellationToken = default)
    {
      recorder.Record("handler");

      return Task.FromResult(1);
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
}
