using Microsoft.Extensions.DependencyInjection;
using Tooark.Caching;
using Tooark.Exceptions;
using Tooark.Tests.Moq.Caching;

namespace Tooark.Tests.Caching;

/// <summary>
/// Testes do fail-safe e da passagem das exceções do factory.
/// </summary>
public class CacheFailSafeTests
{
  // Entrada curta, para vencer rápido nos testes
  private static readonly CacheEntryOptions Curta = new() { Duration = TimeSpan.FromMilliseconds(100) };

  // Factory que só lança: o tipo explícito escolhe a sobrecarga sem CacheResult
  private static Func<CancellationToken, Task<string>> Lanca(Exception exception) => _ => throw exception;

  // Factory do cache negativo que só lança
  private static Func<CancellationToken, Task<CacheResult<string>>> LancaResultado(Exception exception) => _ => throw exception;

  // Guarda o valor e espera a entrada vencer, deixando o valor vencido para o fail-safe
  private static async Task GuardarVencidoAsync(Tooark.Caching.Interfaces.ICacheService cache, string chave, string valor)
  {
    await cache.GetOrSetAsync(chave, _ => Task.FromResult(valor), Curta, TestContext.Current.CancellationToken);
    await Task.Delay(300, TestContext.Current.CancellationToken);
  }

  // Testa se, com a origem fora do ar, o valor vencido é devolvido no lugar da exceção
  [Fact]
  public async Task GetOrSetAsync_ShouldReturnStaleValue_WhenFactoryFails()
  {
    // Arrange
    using var provider = CacheTestHost.Create();
    using var scope = provider.CreateScope();
    var cache = scope.Cache();
    await GuardarVencidoAsync(cache, "cotacao", "5,10");

    // Act
    var valor = await cache.GetOrSetAsync("cotacao", Lanca(new InvalidOperationException("origem fora do ar")), Curta, TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("5,10", valor);
  }

  // Testa se o valor vencido devolvido vale pelo tempo de espera, sem rodar o factory a cada leitura
  [Fact]
  public async Task GetOrSetAsync_ShouldNotCallFactoryAgain_DuringThrottle()
  {
    // Arrange
    using var provider = CacheTestHost.Create(options => options.FailSafe.ThrottleSeconds = 5);
    using var scope = provider.CreateScope();
    var cache = scope.Cache();
    await GuardarVencidoAsync(cache, "cotacao", "5,10");
    var chamadas = 0;

    Task<string> Falha(CancellationToken _)
    {
      chamadas++;

      throw new InvalidOperationException("origem fora do ar");
    }

    // Act
    await cache.GetOrSetAsync("cotacao", Falha, Curta, TestContext.Current.CancellationToken);
    var segundo = await cache.GetOrSetAsync("cotacao", Falha, Curta, TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal(1, chamadas);
    Assert.Equal("5,10", segundo);
  }

  // Testa se uma ServiceUnavailableException (503) e uma TooManyRequestsException (429) são falhas da origem, que
  // ligam o fail-safe, como as exceções que não são do Tooark
  [Theory]
  [InlineData(503)]
  [InlineData(429)]
  public async Task GetOrSetAsync_ShouldReturnStaleValue_WhenFactoryThrowsTransientTooarkException(int status)
  {
    // Arrange
    using var provider = CacheTestHost.Create();
    using var scope = provider.CreateScope();
    var cache = scope.Cache();
    await GuardarVencidoAsync(cache, "cotacao", "5,10");
    TooarkException falha = status == 503 ? new ServiceUnavailableException("ServiceUnavailable") : new TooManyRequestsException("TooManyRequests");

    // Act
    var valor = await cache.GetOrSetAsync("cotacao", Lanca(falha), Curta, TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("5,10", valor);
  }

  // Testa se uma resposta 4xx da origem chega a quem chamou mesmo com um valor vencido, e se o valor vencido sai do
  // cache: com o fail-safe, um registro excluído seria servido no lugar da NotFoundException
  [Fact]
  public async Task GetOrSetAsync_ShouldPassThroughClientErrorAndDropStaleValue()
  {
    // Arrange
    using var provider = CacheTestHost.Create();
    using var scope = provider.CreateScope();
    var cache = scope.Cache();
    await GuardarVencidoAsync(cache, "produto:1", "Caneta");
    var naoExiste = new NotFoundException("NotFound.Record;Produto");

    // Act
    var exception = await Assert.ThrowsAsync<NotFoundException>(
      () => cache.GetOrSetAsync("produto:1", Lanca(naoExiste), Curta, TestContext.Current.CancellationToken).AsTask());

    // Assert: uma queda da origem depois disso já não encontra o valor excluído para devolver
    Assert.Same(naoExiste, exception);
    await Assert.ThrowsAsync<InvalidOperationException>(
      () => cache.GetOrSetAsync("produto:1", Lanca(new InvalidOperationException("fora do ar")), Curta, TestContext.Current.CancellationToken).AsTask());
  }

  // Testa se, sem valor vencido, a exceção do factory chega a quem chamou como foi lançada, e não embrulhada
  [Fact]
  public async Task GetOrSetAsync_ShouldRethrowOriginalException_WhenThereIsNoStaleValue()
  {
    // Arrange
    using var provider = CacheTestHost.Create();
    using var scope = provider.CreateScope();
    var cache = scope.Cache();
    var falha = new InvalidOperationException("origem fora do ar");

    // Act
    var exception = await Assert.ThrowsAsync<InvalidOperationException>(
      () => cache.GetOrSetAsync("k", Lanca(falha), cancellationToken: TestContext.Current.CancellationToken).AsTask());

    // Assert
    Assert.Same(falha, exception);
    Assert.True((await cache.TryGetAsync<string>("k", cancellationToken: TestContext.Current.CancellationToken)).IsMiss);
  }

  // Testa se, com o fail-safe desligado, a falha chega a quem chamou mesmo com o valor vencido
  [Fact]
  public async Task GetOrSetAsync_ShouldRethrow_WhenFailSafeIsOff()
  {
    // Arrange
    using var provider = CacheTestHost.Create(options => options.FailSafe.Enabled = false);
    using var scope = provider.CreateScope();
    var cache = scope.Cache();
    await GuardarVencidoAsync(cache, "cotacao", "5,10");

    // Act & Assert
    await Assert.ThrowsAsync<InvalidOperationException>(
      () => cache.GetOrSetAsync("cotacao", Lanca(new InvalidOperationException("fora do ar")), Curta, TestContext.Current.CancellationToken).AsTask());
  }

  // Testa se a ausência vencida também é devolvida pelo fail-safe quando a origem cai
  [Fact]
  public async Task GetOrSetAsync_ShouldReturnStaleNotFound_WhenFactoryFails()
  {
    // Arrange
    using var provider = CacheTestHost.Create();
    using var scope = provider.CreateScope();
    var cache = scope.Cache();
    var opcoes = new CacheEntryOptions { NegativeDuration = TimeSpan.FromMilliseconds(100) };
    await cache.GetOrSetAsync("produto:404", _ => Task.FromResult(CacheResult<string>.NotFound), opcoes, TestContext.Current.CancellationToken);
    await Task.Delay(300, TestContext.Current.CancellationToken);

    // Act
    var resultado = await cache.GetOrSetAsync(
      "produto:404",
      LancaResultado(new InvalidOperationException("fora do ar")),
      opcoes,
      TestContext.Current.CancellationToken);

    // Assert
    Assert.True(resultado.IsNotFound);
  }

  // Testa se a leitura sem factory não devolve o valor vencido guardado para o fail-safe
  [Fact]
  public async Task TryGetAsync_ShouldNotReturnStaleValue()
  {
    // Arrange
    using var provider = CacheTestHost.Create();
    using var scope = provider.CreateScope();
    var cache = scope.Cache();
    await GuardarVencidoAsync(cache, "cotacao", "5,10");

    // Act
    var leitura = await cache.TryGetAsync<string>("cotacao", cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.True(leitura.IsMiss);
  }
}
