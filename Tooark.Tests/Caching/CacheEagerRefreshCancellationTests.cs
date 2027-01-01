using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Tooark.Caching;
using Tooark.Caching.Interfaces;
using Tooark.Caching.Internal;
using Tooark.Tests.Moq.Caching;
using ZiggyCreatures.Caching.Fusion.Serialization;
using ZiggyCreatures.Caching.Fusion.Serialization.SystemTextJson;

namespace Tooark.Tests.Caching;

/// <summary>
/// Testes do cancelamento de quem lê uma entrada com a atualização antecipada, com o nível distribuído pausado na hora
/// em que a renovação o consulta.
/// </summary>
public class CacheEagerRefreshCancellationTests
{
  // Entrada renovada a partir de 0,6 s, que vale por um minuto
  private static readonly CacheEntryOptions Antecipada = new() { Duration = TimeSpan.FromSeconds(60), EagerRefresh = true };

  // Tempo máximo de uma leitura que não pode ficar presa
  private static readonly TimeSpan Limite = TimeSpan.FromSeconds(10);

  // Testa se quem lê e cancela enquanto a renovação consulta o nível distribuído não deixa a chave presa: a renovação
  // termina, e a leitura seguinte ao fim da entrada responde
  [Fact]
  public async Task GetOrSetAsync_ShouldNotLockTheKey_WhenTheReaderCancelsDuringTheRefresh()
  {
    // Arrange
    var nivel = new NivelPausavel();
    using var provider = Criar(nivel);
    using var escopo = provider.CreateScope();
    var cache = escopo.Cache();
    await cache.GetOrSetAsync("preco", _ => Task.FromResult(1), Antecipada, Token);
    await Task.Delay(1_000, Token);
    using var leitor = new CancellationTokenSource();
    var leitura = nivel.Pausar();

    // Act
    var durante = await cache.GetOrSetAsync("preco", _ => Task.FromResult(2), Antecipada, leitor.Token).AsTask().WaitAsync(Limite, Token);
    await leitura.WaitAsync(Limite, Token);
    await leitor.CancelAsync();
    nivel.Soltar();
    var renovada = await EsperarAsync(async () => (await cache.TryGetAsync<int>("preco", cancellationToken: Token)).Value == 2);
    await cache.RemoveAsync("preco", cancellationToken: Token);
    var depois = await cache.GetOrSetAsync("preco", _ => Task.FromResult(3), Antecipada, Token).AsTask().WaitAsync(Limite, Token);

    // Assert
    Assert.Equal(1, durante);
    Assert.True(renovada);
    Assert.Equal(3, depois);
  }

  // Testa se quem cancela a primeira carga é atendido na hora, com o nível distribuído parado, e se a origem não é
  // consultada para quem já saiu
  [Fact]
  public async Task GetOrSetAsync_ShouldCancelAtOnce_WhenTheSharedLevelIsStuck()
  {
    // Arrange
    var nivel = new NivelPausavel();
    using var provider = Criar(nivel);
    using var escopo = provider.CreateScope();
    var cache = escopo.Cache();
    using var leitor = new CancellationTokenSource();
    var consultas = 0;
    var leitura = nivel.Pausar();

    Task<int> Origem(CancellationToken _) => Task.FromResult(Interlocked.Increment(ref consultas));

    // Act
    var chamada = cache.GetOrSetAsync("preco", Origem, Antecipada, leitor.Token).AsTask();
    await leitura.WaitAsync(Limite, Token);
    await leitor.CancelAsync();
    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => chamada.WaitAsync(Limite, Token));
    nivel.Soltar();
    var valor = await cache.GetOrSetAsync("preco", Origem, Antecipada, Token).AsTask().WaitAsync(Limite, Token);

    // Assert: só a leitura que não foi cancelada chegou à origem
    Assert.Equal(1, valor);
    Assert.Equal(1, consultas);
  }

  // Testa se o cancelamento chega ao factory da primeira carga, e se quem saiu da fila da chave não consulta a origem na
  // vez dele, que é como funciona sem a atualização antecipada
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task GetOrSetAsync_ShouldCancelTheFactoryAndTheQueue(bool antecipada)
  {
    // Arrange
    using var provider = Criar(new NivelPausavel());
    using var escopo = provider.CreateScope();
    var cache = escopo.Cache();
    var opcoes = Antecipada with { EagerRefresh = antecipada };
    using var leitor = new CancellationTokenSource();
    var comecou = new TaskCompletionSource();
    var cancelado = new TaskCompletionSource();
    var consultas = 0;

    async Task<int> Origem(CancellationToken token)
    {
      Interlocked.Increment(ref consultas);
      comecou.TrySetResult();

      try
      {
        await Task.Delay(Timeout.Infinite, token);
      }
      catch (OperationCanceledException)
      {
        cancelado.TrySetResult();

        throw;
      }

      return 0;
    }

    // Act
    var chamadas = Enumerable.Range(0, 10).Select(_ => cache.GetOrSetAsync("preco", Origem, opcoes, leitor.Token).AsTask()).ToList();
    await comecou.Task.WaitAsync(Limite, Token);
    await leitor.CancelAsync();
    await cancelado.Task.WaitAsync(Limite, Token);

    foreach (var chamada in chamadas)
    {
      await Assert.ThrowsAnyAsync<OperationCanceledException>(() => chamada.WaitAsync(Limite, Token));
    }

    var valor = await cache.GetOrSetAsync("preco", _ => Task.FromResult(7), opcoes, Token).AsTask().WaitAsync(Limite, Token);

    // Assert
    Assert.Equal(7, valor);
    Assert.Equal(1, consultas);
  }

  // Testa se o cancelamento de quem chamou não conta como falha da origem: o fail-safe não guarda o valor vencido para as
  // leituras seguintes
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task GetOrSetAsync_ShouldNotActivateTheFailSafe_WhenTheCallerCancels(bool antecipada)
  {
    // Arrange
    using var provider = Criar(new NivelPausavel());
    using var escopo = provider.CreateScope();
    var cache = escopo.Cache();
    var opcoes = new CacheEntryOptions { Duration = TimeSpan.FromSeconds(1), EagerRefresh = antecipada };
    using var leitor = new CancellationTokenSource();
    var comecou = new TaskCompletionSource();
    await cache.SetAsync("preco", 1, opcoes, Token);
    await Task.Delay(1_500, Token);

    async Task<int> Origem(CancellationToken token)
    {
      comecou.TrySetResult();
      await Task.Delay(Timeout.Infinite, token);

      return 0;
    }

    // Act
    var chamada = cache.GetOrSetAsync("preco", Origem, opcoes, leitor.Token).AsTask();
    await comecou.Task.WaitAsync(Limite, Token);
    await leitor.CancelAsync();
    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => chamada.WaitAsync(Limite, Token));
    var valor = await cache.GetOrSetAsync("preco", _ => Task.FromResult(2), opcoes, Token).AsTask().WaitAsync(Limite, Token);

    // Assert
    Assert.Equal(2, valor);
  }

  // Testa se a exceção do factory chega como foi lançada a quem espera com um token
  [Fact]
  public async Task GetOrSetAsync_ShouldRethrowTheFactoryException()
  {
    // Arrange
    using var provider = Criar(new NivelPausavel());
    using var escopo = provider.CreateScope();
    using var leitor = new CancellationTokenSource();
    var falha = new InvalidOperationException("origem fora");

    async Task<int> Origem(CancellationToken token)
    {
      await Task.Yield();

      throw falha;
    }

    // Act
    var ex = await Assert.ThrowsAsync<InvalidOperationException>(
      () => escopo.Cache().GetOrSetAsync("preco", Origem, Antecipada, leitor.Token).AsTask());

    // Assert
    Assert.Same(falha, ex);
  }

  // Testa se o token já cancelado é recusado mesmo com o valor na memória, como sem a atualização antecipada
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task GetOrSetAsync_ShouldThrow_WhenTheTokenIsAlreadyCancelled(bool antecipada)
  {
    // Arrange
    using var provider = Criar(new NivelPausavel());
    using var escopo = provider.CreateScope();
    var cache = escopo.Cache();
    await cache.SetAsync("preco", 1, cancellationToken: Token);

    // Act & Assert
    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cache.GetOrSetAsync(
      "preco", _ => Task.FromResult(2), Antecipada with { EagerRefresh = antecipada }, new CancellationToken(canceled: true)).AsTask());
  }

  private static CancellationToken Token => TestContext.Current.CancellationToken;

  // Cria o cache ligado ao nível distribuído do teste, com a renovação a partir de 1% do tempo da entrada
  private static ServiceProvider Criar(IDistributedCache nivel) => CacheTestHost.Create(
    options =>
    {
      options.EagerRefreshThreshold = 0.01;
      options.JitterRatio = 0;
    },
    services: services =>
    {
      services.AddKeyedSingleton(CacheEngine.Name, nivel);
      services.AddKeyedSingleton<IFusionCacheSerializer>(CacheEngine.Name, new FusionCacheSystemTextJsonSerializer());
    });

  // Espera a condição por até o limite
  private static async Task<bool> EsperarAsync(Func<Task<bool>> condicao)
  {
    for (var inicio = DateTime.UtcNow; DateTime.UtcNow - inicio < Limite; await Task.Delay(50, Token))
    {
      if (await condicao())
      {
        return true;
      }
    }

    return false;
  }

  // Nível distribuído que segura a leitura da entrada quando pausado, e a abandona quando o token é cancelado, como o
  // cliente do Redis. As marcas de remoção do motor, lidas antes de cada resposta, passam direto
  private sealed class NivelPausavel : IDistributedCache
  {
    private readonly MemoryDistributedCache _interno = new(Options.Create(new MemoryDistributedCacheOptions()));
    private TaskCompletionSource? _porta;
    private TaskCompletionSource? _chegou;

    // Segura as próximas leituras; a tarefa termina quando a primeira chega
    public Task Pausar()
    {
      _porta = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      _chegou = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

      return _chegou.Task;
    }

    public void Soltar()
    {
      _porta?.TrySetResult();
      _porta = null;
    }

    public async Task<byte[]?> GetAsync(string key, CancellationToken token = default)
    {
      if (_porta is { } porta && key.EndsWith("preco", StringComparison.Ordinal))
      {
        _chegou?.TrySetResult();
        await porta.Task.WaitAsync(token);
      }

      return await _interno.GetAsync(key, token);
    }

    public byte[]? Get(string key) => _interno.Get(key);

    public void Refresh(string key) => _interno.Refresh(key);

    public Task RefreshAsync(string key, CancellationToken token = default) => _interno.RefreshAsync(key, token);

    public void Remove(string key) => _interno.Remove(key);

    public Task RemoveAsync(string key, CancellationToken token = default) => _interno.RemoveAsync(key, token);

    public void Set(string key, byte[] value, DistributedCacheEntryOptions options) => _interno.Set(key, value, options);

    public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default) =>
      _interno.SetAsync(key, value, options, token);
  }
}
