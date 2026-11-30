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

  // Exceção do Tooark com o status 408, que o pacote de exceções não traz pronta
  private sealed class TempoEsgotadoException() : TooarkException("RequestTimeout")
  {
    public override System.Net.HttpStatusCode GetStatusCode() => System.Net.HttpStatusCode.RequestTimeout;
  }

  // Testa se o 408 é uma falha passageira, como o 429 e os 5xx: liga o fail-safe, apesar de ser 4xx
  [Fact]
  public async Task GetOrSetAsync_ShouldReturnStaleValue_WhenFactoryThrowsRequestTimeout()
  {
    // Arrange
    using var provider = CacheTestHost.Create();
    using var scope = provider.CreateScope();
    var cache = scope.Cache();
    await GuardarVencidoAsync(cache, "cotacao", "5,10");

    // Act
    var valor = await cache.GetOrSetAsync("cotacao", Lanca(new TempoEsgotadoException()), Curta, TestContext.Current.CancellationToken);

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

  // Testa se o cancelamento de quem chamou chega como cancelamento, mesmo com um valor vencido: não é falha da origem
  [Fact]
  public async Task GetOrSetAsync_ShouldThrowCanceled_WhenCallerCancels()
  {
    // Arrange
    using var provider = CacheTestHost.Create();
    using var scope = provider.CreateScope();
    var cache = scope.Cache();
    await GuardarVencidoAsync(cache, "cotacao", "5,10");
    using var cancelamento = new CancellationTokenSource();
    await cancelamento.CancelAsync();

    // Act & Assert
    await Assert.ThrowsAnyAsync<OperationCanceledException>(
      () => cache.GetOrSetAsync("cotacao", _ => Task.FromResult("6,00"), Curta, cancelamento.Token).AsTask());
  }

  // Testa se o tempo limite dentro do factory (a TaskCanceledException do HttpClient, com o token de quem chamou
  // ativo) é uma falha da origem: liga o fail-safe e, sem valor vencido, chega a quem chamou como foi lançada
  [Fact]
  public async Task GetOrSetAsync_ShouldTreatFactoryTimeoutAsFailure()
  {
    // Arrange
    using var provider = CacheTestHost.Create();
    using var scope = provider.CreateScope();
    var cache = scope.Cache();
    await GuardarVencidoAsync(cache, "cotacao", "5,10");
    var tempoLimite = new TaskCanceledException("tempo limite do serviço chamado");

    // Act
    var comVencido = await cache.GetOrSetAsync("cotacao", Lanca(tempoLimite), Curta, TestContext.Current.CancellationToken);
    var semVencido = await Assert.ThrowsAsync<TaskCanceledException>(
      () => cache.GetOrSetAsync("outra", Lanca(tempoLimite), Curta, TestContext.Current.CancellationToken).AsTask());

    // Assert
    Assert.Equal("5,10", comVencido);
    Assert.Same(tempoLimite, semVencido);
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
