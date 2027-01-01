using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Tooark.Http.Exceptions;
using Tooark.Tests.Http.Support;

namespace Tooark.Tests.Http;

/// <summary>
/// Testes do cabeçalho <c>Retry-After</c>: a espera que cabe no tempo da chamada é respeitada, e a que não cabe devolve
/// a resposta na hora.
/// </summary>
public class HttpRetryAfterTests
{
  // Corpo lido da resposta de sucesso
  private sealed record Recibo(string Protocolo);

  // URI usada nas chamadas
  private const string Endereco = "https://api.exemplo.com/recibos";

  // Corpo da resposta que pede a espera
  private const string Erro = """{"erro":"limite"}""";

  // Pede a espera na primeira chamada, depois da demora informada, e responde 200 nas seguintes
  private static FakeHttpMessageHandler PedeEspera(
    RetryConditionHeaderValue espera,
    HttpStatusCode status = HttpStatusCode.TooManyRequests,
    int demora = 0
  )
  {
    var chamadas = 0;

    return new FakeHttpMessageHandler(async (_, token) =>
    {
      if (Interlocked.Increment(ref chamadas) > 1)
      {
        return FakeHttpMessageHandler.Json(HttpStatusCode.OK, """{"protocolo":"ABC-1"}""");
      }

      await Task.Delay(demora, token);

      var resposta = FakeHttpMessageHandler.Json(status, Erro);
      resposta.Headers.RetryAfter = espera;

      return resposta;
    });
  }

  // Testa se a espera de um minuto, nas duas formas do cabeçalho, devolve a resposta na hora: a chamada ficava parada
  // pelos 30 segundos do tempo total e falhava com 504, sem o status nem o corpo que já tinham chegado
  [Theory]
  [InlineData(HttpStatusCode.TooManyRequests, false)]
  [InlineData(HttpStatusCode.TooManyRequests, true)]
  [InlineData(HttpStatusCode.ServiceUnavailable, false)]
  public async Task Retry_ShouldReturnTheResponse_WhenRetryAfterDoesNotFit(HttpStatusCode status, bool data)
  {
    // Arrange
    var espera = TimeSpan.FromMinutes(1);
    var handler = PedeEspera(data ? new(DateTimeOffset.UtcNow + espera) : new(espera), status);
    using var provider = HttpTestHost.WithHandler(handler);

    // Act
    var ex = await Assert.ThrowsAsync<HttpRequestFailedException>(() =>
      provider.Service().GetAsync<Recibo>(Endereco, TestContext.Current.CancellationToken));

    // Assert
    Assert.Equal((status, Erro), (ex.UpstreamStatusCode, ex.UpstreamBody));
    Assert.Equal(1, handler.Calls);
  }

  // Testa se o SendAsync devolve a própria resposta, com o cabeçalho, e se a regra vale para o POST com a nova
  // tentativa ligada
  [Fact]
  public async Task SendAsync_ShouldReturnTheResponse_WhenRetryAfterDoesNotFit()
  {
    // Arrange
    var handler = PedeEspera(new(TimeSpan.FromMinutes(1)));
    using var provider = HttpTestHost.WithHandler(handler, options => options.RetryNonIdempotentMethods = true);
    using var requisicao = new HttpRequestMessage(HttpMethod.Post, Endereco);

    // Act
    using var resposta = await provider.Service().SendAsync(requisicao, TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal(HttpStatusCode.TooManyRequests, resposta.StatusCode);
    Assert.Equal(TimeSpan.FromMinutes(1), resposta.Headers.RetryAfter?.Delta);
    Assert.Equal(1, handler.Calls);
  }

  // Testa se a conta é com o tempo que resta: a espera de 9 segundos cabe nos 10 da chamada, mas não depois de uma
  // tentativa que gastou mais de um
  [Fact]
  public async Task Retry_ShouldCompareWithTheRemainingTime()
  {
    // Arrange
    var handler = PedeEspera(new(TimeSpan.FromSeconds(9)), demora: 1_200);
    using var provider = HttpTestHost.WithHandler(handler, options => options.TotalTimeoutSeconds = 10);

    // Act
    var ex = await Assert.ThrowsAsync<HttpRequestFailedException>(() =>
      provider.Service().GetAsync<Recibo>(Endereco, TestContext.Current.CancellationToken));

    // Assert
    Assert.Equal(HttpStatusCode.TooManyRequests, ex.UpstreamStatusCode);
    Assert.Equal(1, handler.Calls);
  }

  // Testa se a espera que cabe continua respeitada, e se a data que já passou não impede a nova tentativa
  [Theory]
  [InlineData(1)]
  [InlineData(-60)]
  public async Task Retry_ShouldTryAgain_WhenRetryAfterFits(int segundos)
  {
    // Arrange
    var handler = PedeEspera(segundos < 0
      ? new(DateTimeOffset.UtcNow.AddSeconds(segundos))
      : new(TimeSpan.FromSeconds(segundos)));
    using var provider = HttpTestHost.WithHandler(handler);

    // Act
    var recibo = await provider.Service().GetAsync<Recibo>(Endereco, TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("ABC-1", recibo?.Protocolo);
    Assert.Equal(2, handler.Calls);
  }

  // Testa se o ajuste que a aplicação faz direto no handler de resiliência continua valendo: sem a espera do cabeçalho,
  // com outra espera no lugar dela e com outro tempo limite
  [Theory]
  [InlineData("sem o cabeçalho", 60)]
  [InlineData("outra espera", 60)]
  [InlineData("outro tempo limite", 1)]
  public async Task Retry_ShouldFollowTheHandlerOptionsOfTheApplication(string ajuste, int segundos)
  {
    // Arrange
    var handler = PedeEspera(new(TimeSpan.FromSeconds(segundos)));
    using var provider = HttpTestHost.WithHandler(handler, register: services =>
      services.PostConfigure<HttpStandardResilienceOptions>("Tooark-standard", options =>
      {
        switch (ajuste)
        {
          case "sem o cabeçalho":
            options.Retry.ShouldRetryAfterHeader = false;
            break;
          case "outra espera":
            options.Retry.DelayGenerator = _ => ValueTask.FromResult<TimeSpan?>(TimeSpan.Zero);
            break;
          default:
            options.TotalRequestTimeout.TimeoutGenerator = _ => ValueTask.FromResult(TimeSpan.FromSeconds(30));
            break;
        }
      }));

    // Act
    var recibo = await provider.Service().GetAsync<Recibo>(Endereco, TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("ABC-1", recibo?.Protocolo);
    Assert.Equal(2, handler.Calls);
  }
}
