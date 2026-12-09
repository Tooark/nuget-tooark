using System.Net;
using System.Text;
using Tooark.Exceptions;
using Tooark.Secrets.Vault.Internal;
using Tooark.Secrets.Vault.Options;

namespace Tooark.Tests.Secrets.Vault;

/// <summary>
/// Testes do cliente do cofre sobre um transporte simulado: listagem sem chaves, falha de rede nas chamadas e no login,
/// corpo que falha na leitura e renovação do token por duas chamadas ao mesmo tempo.
/// </summary>
public class VaultClientTransportTests
{
  // Token de cancelamento do teste
  private static CancellationToken Token => TestContext.Current.CancellationToken;

  // Handler que responde com a função informada
  private sealed class Transporte(Func<HttpRequestMessage, Task<HttpResponseMessage>> responder) : HttpMessageHandler
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
      responder(request);
  }

  // Stream que falha na leitura, como uma conexão que cai no meio do corpo
  private sealed class CorpoQueCai : MemoryStream
  {
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
      throw new IOException("Conexão encerrada no meio do corpo.");

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
      throw new IOException("Conexão encerrada no meio do corpo.");

    public override int Read(byte[] buffer, int offset, int count) => throw new IOException("Conexão encerrada no meio do corpo.");

    public override int Read(Span<byte> buffer) => throw new IOException("Conexão encerrada no meio do corpo.");
  }

  // Resposta com status e corpo JSON
  private static HttpResponseMessage Corpo(HttpStatusCode status, string corpo) =>
    new(status) { Content = new StringContent(corpo, Encoding.UTF8, "application/json") };

  // Cliente sobre o transporte, com o método informado
  private static VaultClient Cliente(Func<HttpRequestMessage, Task<HttpResponseMessage>> responder, bool appRole = false)
  {
    var opcoes = new VaultSecretsOptions { Address = "http://cofre.local:8200", Path = "app/prod" };

    if (appRole)
    {
      opcoes.AuthMethod = "AppRole";
      opcoes.RoleId = "role";
      opcoes.SecretId = "secret";
    }
    else
    {
      opcoes.Token = "token-raiz";
    }

    opcoes.Validate();

    return new VaultClient(opcoes, new Transporte(responder));
  }

  // O caminho que não existe, ou a resposta sem a lista de chaves, é uma listagem vazia
  [Theory]
  [InlineData(HttpStatusCode.NotFound, "{}")]
  [InlineData(HttpStatusCode.OK, "{}")]
  [InlineData(HttpStatusCode.OK, "{\"data\":null}")]
  [InlineData(HttpStatusCode.OK, "{\"data\":{}}")]
  [InlineData(HttpStatusCode.OK, "{\"data\":{\"keys\":\"a\"}}")]
  public async Task ListAsync_ShouldReturnEmpty_WithoutKeys(HttpStatusCode status, string corpo)
  {
    // Arrange
    using var cliente = Cliente(_ => Task.FromResult(Corpo(status, corpo)));

    // Act
    var chaves = await cliente.ListAsync("app/prod", Token);

    // Assert
    Assert.Empty(chaves);
  }

  // A listagem devolve só os nomes em texto, e uma resposta que não é objeto JSON é falha do cofre
  [Fact]
  public async Task ListAsync_ShouldReturnTheKeys_AndRefuseAnAnswerThatIsNotAnObject()
  {
    // Arrange
    using var comChaves = Cliente(_ => Task.FromResult(Corpo(HttpStatusCode.OK, "{\"data\":{\"keys\":[\"banco\",1,\"fila/\"]}}")));
    using var semObjeto = Cliente(_ => Task.FromResult(Corpo(HttpStatusCode.OK, "[1, 2]")));

    // Act
    var chaves = await comChaves.ListAsync("app/prod", Token);
    var excecao = await Assert.ThrowsAsync<InternalServerErrorException>(() => semObjeto.ListAsync("app/prod", Token));

    // Assert
    Assert.Equal(["banco", "fila/"], chaves);
    Assert.Contains("Secrets.OperationFailed", excecao.Message);
  }

  // A falha de rede na chamada e a conexão que cai no meio do corpo viram falha do cofre
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task ReadAsync_ShouldThrowOperationFailed_WhenTheTransportFails(bool noCorpo)
  {
    // Arrange
    using var cliente = Cliente(_ => noCorpo
      ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new CorpoQueCai()) })
      : throw new HttpRequestException("Conexão recusada."));

    // Act
    var excecao = await Assert.ThrowsAsync<InternalServerErrorException>(() => cliente.ReadAsync("app/prod", Token));

    // Assert
    Assert.Contains("Secrets.OperationFailed", excecao.Message);
    Assert.True(excecao.InnerException is HttpRequestException or IOException);
  }

  // A falha de rede e o tempo esgotado no login viram falha do cofre, e não login recusado
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task ReadAsync_ShouldThrowOperationFailed_WhenTheLoginCannotReachTheVault(bool tempo)
  {
    // Arrange
    using var cliente = Cliente(
      _ => tempo
        ? throw new TaskCanceledException("Tempo do HttpClient esgotado.", new TimeoutException())
        : throw new HttpRequestException("Conexão recusada."),
      appRole: true);

    // Act
    var excecao = await Assert.ThrowsAsync<InternalServerErrorException>(() => cliente.ReadAsync("app/prod", Token));

    // Assert
    Assert.Contains("Secrets.OperationFailed", excecao.Message);
  }

  // Duas chamadas recusadas com o mesmo token vencido fazem um login só: a segunda usa o token que a primeira renovou
  [Fact]
  public async Task ReadAsync_ShouldLoginOnce_WhenTwoCallsSeeTheSameExpiredToken()
  {
    // Arrange
    var logins = 0;
    var recusadas = 0;
    var asDuasChegaram = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    using var cliente = Cliente(
      async request =>
      {
        if (request.RequestUri!.AbsolutePath.Contains("/auth/", StringComparison.Ordinal))
        {
          return Corpo(HttpStatusCode.OK, $"{{\"auth\":{{\"client_token\":\"token-{Interlocked.Increment(ref logins)}\"}}}}");
        }

        // O primeiro token venceu: as duas chamadas só são recusadas depois de as duas terem chegado com ele
        if (request.Headers.GetValues("X-Vault-Token").Single() == "token-1")
        {
          if (Interlocked.Increment(ref recusadas) == 2)
          {
            asDuasChegaram.TrySetResult();
          }

          await asDuasChegaram.Task.WaitAsync(TimeSpan.FromSeconds(10));

          return Corpo(HttpStatusCode.Forbidden, "{}");
        }

        return Corpo(HttpStatusCode.OK, "{\"data\":{\"data\":{\"senha\":\"abc\"}}}");
      },
      appRole: true);

    // Act: as duas chamadas partem sem token, fazem o primeiro login uma vez só e são recusadas juntas
    var primeira = cliente.ReadAsync("app/prod", Token);
    var segunda = cliente.ReadAsync("app/prod", Token);
    var respostas = await Task.WhenAll(primeira, segunda).WaitAsync(TimeSpan.FromSeconds(20), Token);

    // Assert: um login no começo e um na renovação
    Assert.All(respostas, resposta => Assert.Equal("abc", resposta!.Value.GetProperty("senha").GetString()));
    Assert.Equal(2, logins);
    Assert.Equal(2, recusadas);
  }

  // Handler que nunca responde: a chamada só termina quando o token dela é cancelado
  private sealed class TransporteParado : HttpMessageHandler
  {
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      await Task.Delay(Timeout.Infinite, cancellationToken);

      return new HttpResponseMessage(HttpStatusCode.OK);
    }
  }

  // O cofre que não responde dentro do RequestTimeoutSeconds vira falha do cofre, com o cancelamento na InnerException
  [Fact]
  public async Task ReadAsync_ShouldThrowOperationFailed_WhenTheRequestTimeoutRunsOut()
  {
    // Arrange
    var opcoes = new VaultSecretsOptions { Address = "http://cofre.local:8200", Token = "token-raiz", RequestTimeoutSeconds = 1 };
    opcoes.Validate();
    using var handler = new TransporteParado();
    using var cliente = new VaultClient(opcoes, handler);
    var relogio = System.Diagnostics.Stopwatch.StartNew();

    // Act
    var excecao = await Assert.ThrowsAsync<InternalServerErrorException>(() => cliente.ReadAsync("app/prod", Token));

    // Assert
    Assert.Contains("Secrets.OperationFailed", excecao.Message);
    Assert.IsType<TaskCanceledException>(excecao.InnerException);
    Assert.True(relogio.Elapsed < TimeSpan.FromSeconds(30), $"A chamada levou {relogio.Elapsed}.");
  }
}
