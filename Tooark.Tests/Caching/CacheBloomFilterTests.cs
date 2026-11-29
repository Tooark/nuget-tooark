using Microsoft.Extensions.DependencyInjection;
using Tooark.Caching;
using Tooark.Caching.Interfaces;
using Tooark.Caching.Internal;
using Tooark.Exceptions;
using Tooark.Tests.Moq.Caching;

namespace Tooark.Tests.Caching;

/// <summary>
/// Testes do filtro de Bloom e do uso dele pelo cache.
/// </summary>
public class CacheBloomFilterTests
{
  // Provedor com o filtro ligado
  private static ServiceProvider ComFiltro() => CacheTestHost.Create(options =>
  {
    options.Bloom.Enabled = true;
    options.Bloom.ExpectedItems = 1_000;
  });

  // Testa se nenhuma chave acrescentada é negada (o filtro nunca tem falso negativo)
  [Fact]
  public void MightContain_ShouldNeverDenyAddedKeys()
  {
    // Arrange
    var filtro = new BloomFilter(10_000, 0.01);
    var chaves = Enumerable.Range(0, 10_000).Select(indice => $"produto:{indice}").ToList();

    // Act
    chaves.ForEach(filtro.Add);

    // Assert
    Assert.All(chaves, chave => Assert.True(filtro.MightContain(chave)));
  }

  // Testa se a taxa de falso positivo fica perto da configurada, dentro do tamanho previsto
  [Fact]
  public void MightContain_ShouldKeepFalsePositiveRateNearTarget()
  {
    // Arrange
    var filtro = new BloomFilter(10_000, 0.01);

    for (var indice = 0; indice < 10_000; indice++)
    {
      filtro.Add($"produto:{indice}");
    }

    // Act
    var falsos = Enumerable.Range(0, 20_000).Count(indice => filtro.MightContain($"inexistente:{indice}"));

    // Assert: 1% de 20 mil são 200; a margem cobre a variação da semente sorteada
    Assert.InRange(falsos, 0, 400);
  }

  // Testa o tamanho calculado: um milhão de chaves a 1% dá cerca de 9,6 milhões de bits e 7 posições por chave
  [Fact]
  public void Constructor_ShouldSizeFilterWithClassicFormulas()
  {
    // Arrange & Act
    var filtro = new BloomFilter(1_000_000, 0.01);

    // Assert
    Assert.InRange(filtro.BitCount, 9_585_000UL, 9_586_000UL);
    Assert.Equal(7, filtro.HashCount);
  }

  // Testa se acréscimos simultâneos não perdem nenhuma chave (os bits são ligados sem trava)
  [Fact]
  public async Task Add_ShouldBeThreadSafe()
  {
    // Arrange
    var filtro = new BloomFilter(100_000, 0.01);

    // Act
    await Task.WhenAll(Enumerable.Range(0, 8).Select(lote => Task.Run(() =>
    {
      for (var indice = 0; indice < 10_000; indice++)
      {
        filtro.Add($"{lote}:{indice}");
      }
    }, TestContext.Current.CancellationToken)));

    // Assert
    for (var lote = 0; lote < 8; lote++)
    {
      for (var indice = 0; indice < 10_000; indice++)
      {
        Assert.True(filtro.MightContain($"{lote}:{indice}"));
      }
    }
  }

  // Testa se o filtro desligado, que é o padrão, não nega nenhuma chave
  [Fact]
  public void DisabledFilter_ShouldAllowEveryKey()
  {
    // Arrange
    using var provider = CacheTestHost.Create();
    var filtro = provider.GetRequiredService<ICacheBloomFilter>();

    // Act
    filtro.Add("produto:1");

    // Assert
    Assert.False(filtro.IsEnabled);
    Assert.True(filtro.MightContain("qualquer"));
  }

  // Testa se o filtro recusa chave em branco, ligado ou desligado
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void Filter_ShouldRejectBlankKey(bool ligado)
  {
    // Arrange
    ICacheBloomFilter filtro = ligado ? new BloomFilter(10, 0.01) : DisabledBloomFilter.Instance;

    // Act & Assert
    Assert.Equal("Cache.KeyRequired", Assert.Throws<InternalServerErrorException>(() => filtro.Add(" ")).Message);
    Assert.Equal("Cache.KeyRequired", Assert.Throws<InternalServerErrorException>(() => filtro.MightContain("")).Message);
  }

  // Testa se a chave negada pelo filtro devolve NotFound sem rodar o factory e sem guardar a negação
  [Fact]
  public async Task GetOrSetAsync_ShouldSkipFactory_WhenFilterDeniesKey()
  {
    // Arrange
    using var provider = ComFiltro();
    using var escopo = provider.CreateScope();
    var cache = escopo.Cache();
    var chamadas = 0;

    // Act
    var resultado = await cache.GetOrSetAsync(
      "produto:999",
      _ =>
      {
        chamadas++;

        return Task.FromResult(CacheResult<string>.Found("não devia rodar"));
      },
      new CacheEntryOptions { UseBloomFilter = true },
      TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal(0, chamadas);
    Assert.True(resultado.IsNotFound);
    Assert.True((await cache.TryGetAsync<string>("produto:999", cancellationToken: TestContext.Current.CancellationToken)).IsMiss);
  }

  // Testa se a chave acrescentada ao filtro segue o caminho normal, até a origem
  [Fact]
  public async Task GetOrSetAsync_ShouldRunFactory_WhenKeyWasAdded()
  {
    // Arrange
    using var provider = ComFiltro();
    using var escopo = provider.CreateScope();
    var cache = escopo.Cache();
    provider.GetRequiredService<ICacheBloomFilter>().Add("produto:1");

    // Act
    var resultado = await cache.GetOrSetAsync(
      "produto:1",
      _ => Task.FromResult(CacheResult<string>.Found("Caneta")),
      new CacheEntryOptions { UseBloomFilter = true },
      TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("Caneta", resultado.Value);
  }

  // Testa se a chave negada pelo filtro ainda é lida do cache: um valor guardado (por outra instância, no nível
  // distribuído) é devolvido no lugar de NotFound
  [Fact]
  public async Task GetOrSetAsync_ShouldReturnCachedValue_WhenFilterDeniesKey()
  {
    // Arrange
    using var provider = ComFiltro();
    using var escopo = provider.CreateScope();
    var cache = escopo.Cache();
    await cache.SetAsync("produto:7", "Caderno", cancellationToken: TestContext.Current.CancellationToken);

    // Act
    var resultado = await cache.GetOrSetAsync(
      "produto:7",
      _ => Task.FromResult(CacheResult<string>.NotFound),
      new CacheEntryOptions { UseBloomFilter = true },
      TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("Caderno", resultado.Value);
  }

  // Testa se a gravação com o filtro acrescenta a chave, que passa a seguir o caminho normal
  [Fact]
  public async Task SetAsync_ShouldAddKeyToFilter_WhenRequested()
  {
    // Arrange
    using var provider = ComFiltro();
    using var escopo = provider.CreateScope();
    var cache = escopo.Cache();

    // Act
    await cache.SetAsync("produto:8", "Régua", new CacheEntryOptions { UseBloomFilter = true }, TestContext.Current.CancellationToken);

    // Assert
    Assert.True(provider.GetRequiredService<ICacheBloomFilter>().MightContain("produto:8"));
  }

  // Testa se o get-or-set comum recusa o filtro, porque não tem como devolver "não existe"
  [Fact]
  public async Task GetOrSetAsync_ShouldRejectBloomFilter_WithoutCacheResult()
  {
    // Arrange
    using var provider = ComFiltro();
    using var escopo = provider.CreateScope();
    var cache = escopo.Cache();

    // Act
    var exception = await Assert.ThrowsAsync<InternalServerErrorException>(() => cache.GetOrSetAsync(
      "produto:1",
      _ => Task.FromResult("Caneta"),
      new CacheEntryOptions { UseBloomFilter = true },
      TestContext.Current.CancellationToken).AsTask());

    // Assert
    Assert.Equal("Cache.BloomFilter.ResultRequired", exception.Message);
  }

  // Testa se o filtro é negado também sem tenant corrente, quando a entrada do tenant não pode ser lida
  [Fact]
  public async Task GetOrSetAsync_ShouldDenyWithoutTenant_WhenFilterDeniesKey()
  {
    // Arrange
    using var provider = CacheTestHost.Create(options => options.Bloom.Enabled = true, tenant: true);
    using var escopo = provider.CreateScope();
    var cache = escopo.Cache();
    var chamadas = 0;

    // Act
    var negado = await cache.GetOrSetAsync(
      "produto:1",
      _ =>
      {
        chamadas++;

        return Task.FromResult(CacheResult<string>.Found("x"));
      },
      new CacheEntryOptions { UseBloomFilter = true },
      TestContext.Current.CancellationToken);

    // Assert
    Assert.True(negado.IsNotFound);
    Assert.Equal(0, chamadas);
  }
}
