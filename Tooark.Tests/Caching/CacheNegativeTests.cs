using Microsoft.Extensions.DependencyInjection;
using Tooark.Caching;
using Tooark.Exceptions;
using Tooark.Tests.Moq.Caching;

namespace Tooark.Tests.Caching;

/// <summary>
/// Testes do cache negativo: a resposta "não existe" guardada pelo tempo próprio.
/// </summary>
public class CacheNegativeTests
{
  // Testa se a ausência devolvida pelo factory é guardada: a segunda chamada não consulta a origem
  [Fact]
  public async Task GetOrSetAsync_ShouldCacheNotFound()
  {
    // Arrange
    using var provider = CacheTestHost.Create();
    using var scope = provider.CreateScope();
    var cache = scope.Cache();
    var chamadas = 0;

    Task<CacheResult<string>> Factory(CancellationToken _)
    {
      chamadas++;

      return Task.FromResult(CacheResult<string>.NotFound);
    }

    // Act
    var primeiro = await cache.GetOrSetAsync("produto:404", Factory, cancellationToken: TestContext.Current.CancellationToken);
    var segundo = await cache.GetOrSetAsync("produto:404", Factory, cancellationToken: TestContext.Current.CancellationToken);
    var leitura = await cache.TryGetAsync<string>("produto:404", cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal(1, chamadas);
    Assert.True(primeiro.IsNotFound);
    Assert.True(segundo.IsNotFound);
    Assert.False(segundo.HasValue);
    Assert.True(leitura.IsNotFound);
    Assert.False(leitura.IsMiss);
  }

  // Testa se a ausência vale pelo tempo do cache negativo, e não pelo tempo da entrada: um registro criado depois
  // passa a ser encontrado quando o tempo curto acaba
  [Fact]
  public async Task GetOrSetAsync_ShouldExpireNotFoundAfterNegativeDuration()
  {
    // Arrange
    using var provider = CacheTestHost.Create(options => options.FailSafe.Enabled = false);
    using var scope = provider.CreateScope();
    var cache = scope.Cache();
    var opcoes = new CacheEntryOptions { Duration = TimeSpan.FromMinutes(10), NegativeDuration = TimeSpan.FromMilliseconds(150) };
    await cache.GetOrSetAsync("produto:1", _ => Task.FromResult(CacheResult<string>.NotFound), opcoes, TestContext.Current.CancellationToken);

    // Act
    await Task.Delay(400, TestContext.Current.CancellationToken);
    var resultado = await cache.GetOrSetAsync("produto:1", _ => Task.FromResult(CacheResult<string>.Found("Caneta")), opcoes, TestContext.Current.CancellationToken);
    var guardado = await cache.TryGetAsync<string>("produto:1", cancellationToken: TestContext.Current.CancellationToken);

    // Assert: o valor encontrado é guardado pelo tempo da entrada, de 10 minutos
    Assert.Equal("Caneta", resultado.Value);
    Assert.Equal("Caneta", guardado.Value);
  }

  // Testa se o tempo padrão do cache negativo vem das opções: com um segundo, a ausência some logo, e a entrada com
  // valor segue o tempo padrão de 60 s
  [Fact]
  public async Task GetOrSetAsync_ShouldUseNegativeDurationFromOptions()
  {
    // Arrange
    using var provider = CacheTestHost.Create(options =>
    {
      options.NegativeDurationSeconds = 1;
      options.JitterRatio = 0;
      options.FailSafe.Enabled = false;
    });
    using var scope = provider.CreateScope();
    var cache = scope.Cache();
    await cache.GetOrSetAsync("a", _ => Task.FromResult(CacheResult<int>.NotFound), cancellationToken: TestContext.Current.CancellationToken);
    await cache.GetOrSetAsync("b", _ => Task.FromResult(CacheResult<int>.Found(1)), cancellationToken: TestContext.Current.CancellationToken);

    // Act
    await Task.Delay(1300, TestContext.Current.CancellationToken);

    // Assert
    Assert.True((await cache.TryGetAsync<int>("a", cancellationToken: TestContext.Current.CancellationToken)).IsMiss);
    Assert.Equal(1, (await cache.TryGetAsync<int>("b", cancellationToken: TestContext.Current.CancellationToken)).Value);
  }

  // Testa se o factory que lança NotFoundException não guarda nada: a ausência só é guardada quando é devolvida
  [Fact]
  public async Task GetOrSetAsync_ShouldNotCacheAnything_WhenFactoryThrowsNotFound()
  {
    // Arrange
    using var provider = CacheTestHost.Create();
    using var scope = provider.CreateScope();
    var cache = scope.Cache();
    var chamadas = 0;

    Task<CacheResult<string>> Factory(CancellationToken _)
    {
      chamadas++;

      throw new NotFoundException("NotFound.Record;Produto");
    }

    // Act
    await Assert.ThrowsAsync<NotFoundException>(() => cache.GetOrSetAsync("produto:9", Factory, cancellationToken: TestContext.Current.CancellationToken).AsTask());
    await Assert.ThrowsAsync<NotFoundException>(() => cache.GetOrSetAsync("produto:9", Factory, cancellationToken: TestContext.Current.CancellationToken).AsTask());

    // Assert
    Assert.Equal(2, chamadas);
    Assert.True((await cache.TryGetAsync<string>("produto:9", cancellationToken: TestContext.Current.CancellationToken)).IsMiss);
  }

  // Testa se o factory que devolve Miss falha com a chave de mensagem e não guarda nada, nem ativa o fail-safe
  [Fact]
  public async Task GetOrSetAsync_ShouldFail_WhenFactoryReturnsMiss()
  {
    // Arrange
    using var provider = CacheTestHost.Create();
    using var scope = provider.CreateScope();
    var cache = scope.Cache();

    // Act
    var exception = await Assert.ThrowsAsync<InternalServerErrorException>(
      () => cache.GetOrSetAsync("k", _ => Task.FromResult(CacheResult<int>.Miss), cancellationToken: TestContext.Current.CancellationToken).AsTask());

    // Assert
    Assert.Equal("Cache.Factory.ResultInvalid", exception.Message);
    Assert.True((await cache.TryGetAsync<int>("k", cancellationToken: TestContext.Current.CancellationToken)).IsMiss);
  }

  // Testa se o get-or-set comum recusa a chave que guarda uma ausência, que ele não sabe devolver
  [Fact]
  public async Task GetOrSetAsync_ShouldFailWithTypeMismatch_WhenPlainCallReadsNotFound()
  {
    // Arrange
    using var provider = CacheTestHost.Create();
    using var scope = provider.CreateScope();
    var cache = scope.Cache();
    await cache.GetOrSetAsync("k", _ => Task.FromResult(CacheResult<int>.NotFound), cancellationToken: TestContext.Current.CancellationToken);

    // Act
    var exception = await Assert.ThrowsAsync<InternalServerErrorException>(
      () => cache.GetOrSetAsync("k", _ => Task.FromResult(1), cancellationToken: TestContext.Current.CancellationToken).AsTask());

    // Assert
    Assert.Equal("Cache.TypeMismatch;k", exception.Message);
  }

  // Testa os estados do resultado, inclusive o padrão da estrutura, que é Miss
  [Fact]
  public void CacheResult_ShouldExposeState()
  {
    // Arrange & Act
    var vazio = default(CacheResult<string>);
    var encontrado = CacheResult<string>.Found("x");
    var nulo = CacheResult<string?>.Found(null);
    var ausente = CacheResult<string>.NotFound;

    // Assert
    Assert.True(vazio.IsMiss);
    Assert.True(CacheResult<string>.Miss.IsMiss);
    Assert.True(encontrado.HasValue);
    Assert.Equal("x", encontrado.Value);
    Assert.True(nulo.HasValue);
    Assert.Null(nulo.Value);
    Assert.True(ausente.IsNotFound);
    Assert.Null(ausente.Value);
  }
}
