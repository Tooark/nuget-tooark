using Microsoft.Extensions.DependencyInjection;
using Tooark.Caching;
using Tooark.Caching.Internal;
using Tooark.Tests.Moq.Caching;

namespace Tooark.Tests.Caching;

/// <summary>
/// Testes da variação aleatória do tempo e da atualização antecipada.
/// </summary>
public class CacheExpirationTests
{
  // Espera a condição valer, até três segundos
  private static async Task<bool> EsperarAsync(Func<Task<bool>> condicao)
  {
    var fim = DateTime.UtcNow.AddSeconds(3);

    while (DateTime.UtcNow < fim)
    {
      if (await condicao())
      {
        return true;
      }

      await Task.Delay(50, TestContext.Current.CancellationToken);
    }

    return await condicao();
  }

  // Testa se o acréscimo aleatório fica entre zero e a fração configurada do tempo, e se varia entre gravações
  [Fact]
  public void Jitter_ShouldStayWithinRatio()
  {
    // Arrange
    using var provider = CacheTestHost.Create(options => options.JitterRatio = 0.1);
    var motor = provider.GetRequiredService<CacheEngine>();
    var tempo = TimeSpan.FromMinutes(10);

    // Act
    var amostras = Enumerable.Range(0, 1_000).Select(_ => motor.Jitter(tempo)).ToList();

    // Assert
    Assert.All(amostras, amostra => Assert.InRange(amostra, tempo, TimeSpan.FromMinutes(11)));
    Assert.True(amostras.Distinct().Count() > 900);
  }

  // Testa se a fração zero desliga o acréscimo, e se um tempo perto do máximo não estoura
  [Fact]
  public void Jitter_ShouldKeepDuration_WhenRatioIsZeroOrDurationIsHuge()
  {
    // Arrange
    using var semVariacao = CacheTestHost.Create(options => options.JitterRatio = 0);
    using var comVariacao = CacheTestHost.Create(options => options.JitterRatio = 0.5);
    var tempo = TimeSpan.FromMinutes(10);

    // Act
    var exato = semVariacao.GetRequiredService<CacheEngine>().Jitter(tempo);
    var maximo = comVariacao.GetRequiredService<CacheEngine>().Jitter(TimeSpan.MaxValue - TimeSpan.FromTicks(1));

    // Assert
    Assert.Equal(tempo, exato);
    Assert.Equal(TimeSpan.MaxValue - TimeSpan.FromTicks(1), maximo);
  }

  // Testa se a atualização antecipada devolve o valor guardado e renova a entrada em segundo plano, antes de vencer
  [Fact]
  public async Task GetOrSetAsync_ShouldRefreshEagerly_WhenEnabledForEntry()
  {
    // Arrange
    using var provider = CacheTestHost.Create(options =>
    {
      options.EagerRefreshThreshold = 0.25;
      options.JitterRatio = 0;
    });
    using var escopo = provider.CreateScope();
    var cache = escopo.Cache();
    var opcoes = new CacheEntryOptions { Duration = TimeSpan.FromSeconds(6), EagerRefresh = true };
    await cache.GetOrSetAsync("cotacao", _ => Task.FromResult(1), opcoes, TestContext.Current.CancellationToken);
    await Task.Delay(2_000, TestContext.Current.CancellationToken);

    // Act
    var durante = await cache.GetOrSetAsync("cotacao", _ => Task.FromResult(2), opcoes, TestContext.Current.CancellationToken);
    var renovada = await EsperarAsync(async () => (await cache.TryGetAsync<int>("cotacao", cancellationToken: TestContext.Current.CancellationToken)).Value == 2);
    var depois = await cache.TryGetAsync<int>("cotacao", cancellationToken: TestContext.Current.CancellationToken);

    // Assert: a leitura não esperou a origem, e a entrada já está renovada antes de o tempo original acabar
    Assert.Equal(1, durante);
    Assert.True(renovada);
    Assert.Equal(2, depois.Value);
  }

  // Testa se a atualização em segundo plano que recebe uma resposta 4xx da origem não grava nada: o pedido de pular a
  // gravação vale também fora da chamada, e a entrada nunca vira um "não existe" nem outro tipo
  [Fact]
  public async Task EagerRefresh_ShouldNotStoreAnything_WhenBackgroundFactoryThrowsClientError()
  {
    // Arrange
    using var provider = CacheTestHost.Create(options =>
    {
      options.EagerRefreshThreshold = 0.25;
      options.JitterRatio = 0;
    });
    using var escopo = provider.CreateScope();
    var cache = escopo.Cache();
    var opcoes = new CacheEntryOptions { Duration = TimeSpan.FromSeconds(6), EagerRefresh = true };
    var chamadas = 0;
    await cache.GetOrSetAsync("cotacao", _ => Task.FromResult(1), opcoes, TestContext.Current.CancellationToken);
    await Task.Delay(2_000, TestContext.Current.CancellationToken);

    Func<CancellationToken, Task<int>> naoExiste = _ =>
    {
      Interlocked.Increment(ref chamadas);

      throw new Tooark.Exceptions.NotFoundException("NotFound.Record;Cotacao");
    };

    // Act
    var durante = await cache.GetOrSetAsync("cotacao", naoExiste, opcoes, TestContext.Current.CancellationToken);
    await EsperarAsync(() => Task.FromResult(Volatile.Read(ref chamadas) == 1));
    await Task.Delay(100, TestContext.Current.CancellationToken);
    var depois = await cache.TryGetAsync<int>("cotacao", cancellationToken: TestContext.Current.CancellationToken);

    // Assert: a renovação rodou em segundo plano, e a entrada continua com o valor antigo (ou vazia), nunca "não existe"
    Assert.Equal(1, durante);
    Assert.Equal(1, chamadas);
    Assert.False(depois.IsNotFound);
    Assert.True(depois.IsMiss || depois.Value == 1);
  }

  // Testa se, sem a atualização antecipada (o padrão), a leitura perto do vencimento não renova a entrada
  [Fact]
  public async Task GetOrSetAsync_ShouldNotRefreshEagerly_ByDefault()
  {
    // Arrange
    using var provider = CacheTestHost.Create(options =>
    {
      options.EagerRefreshThreshold = 0.25;
      options.JitterRatio = 0;
    });
    using var escopo = provider.CreateScope();
    var cache = escopo.Cache();
    var opcoes = new CacheEntryOptions { Duration = TimeSpan.FromSeconds(6) };
    var chamadas = 0;
    await cache.GetOrSetAsync("cotacao", _ => Task.FromResult(1), opcoes, TestContext.Current.CancellationToken);
    await Task.Delay(2_000, TestContext.Current.CancellationToken);

    // Act
    await cache.GetOrSetAsync("cotacao", _ =>
    {
      chamadas++;

      return Task.FromResult(2);
    }, opcoes, TestContext.Current.CancellationToken);
    await Task.Delay(300, TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal(0, chamadas);
    Assert.Equal(1, (await cache.TryGetAsync<int>("cotacao", cancellationToken: TestContext.Current.CancellationToken)).Value);
  }

  // Testa se a entrada pode desligar a atualização antecipada ligada nas opções
  [Fact]
  public async Task GetOrSetAsync_ShouldNotRefreshEagerly_WhenEntryTurnsItOff()
  {
    // Arrange
    using var provider = CacheTestHost.Create(options =>
    {
      options.EagerRefresh = true;
      options.EagerRefreshThreshold = 0.25;
      options.JitterRatio = 0;
    });
    using var escopo = provider.CreateScope();
    var cache = escopo.Cache();
    var opcoes = new CacheEntryOptions { Duration = TimeSpan.FromSeconds(6), EagerRefresh = false };
    var chamadas = 0;
    await cache.GetOrSetAsync("cotacao", _ => Task.FromResult(1), opcoes, TestContext.Current.CancellationToken);
    await Task.Delay(2_000, TestContext.Current.CancellationToken);

    // Act
    await cache.GetOrSetAsync("cotacao", _ =>
    {
      chamadas++;

      return Task.FromResult(2);
    }, opcoes, TestContext.Current.CancellationToken);
    await Task.Delay(300, TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal(0, chamadas);
  }
}
