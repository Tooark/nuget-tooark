using System.Net;
using System.Text;
using Tooark.Exceptions;
using Tooark.Secrets.Vault;
using Tooark.Secrets.Vault.Internal;
using Tooark.Secrets.Vault.Options;

namespace Tooark.Tests.Secrets.Vault;

/// <summary>
/// Testes das falhas do cofre que chegam como exceção do Tooark: tempo esgotado, corpo que não é JSON e JSON fora da forma.
/// </summary>
public class VaultClientFailureTests
{
  // Handler que responde sempre do mesmo jeito
  private sealed class Resposta(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
      Task.FromResult(responder(request));
  }

  // Resposta com status e corpo de texto
  private static HttpResponseMessage Corpo(HttpStatusCode status, string corpo) =>
    new(status) { Content = new StringContent(corpo, Encoding.UTF8, "application/json") };

  // Serviço sobre o handler, com o método informado
  private static VaultSecretService Servico(HttpMessageHandler handler, bool appRole = false)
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

    return new VaultSecretService(new VaultClient(opcoes, handler), Microsoft.Extensions.Options.Options.Create(opcoes));
  }

  // O tempo do cliente HTTP esgotado, um proxy que responde HTML e um JSON que não é objeto viram falha do cofre
  [Theory]
  [InlineData("tempo")]
  [InlineData("html")]
  [InlineData("lista")]
  public async Task GetAsync_ShouldThrowOperationFailed_WhenTheVaultAnswerIsUnusable(string caso)
  {
    // Arrange
    var servico = Servico(new Resposta(_ => caso switch
    {
      "tempo" => throw new TaskCanceledException("Tempo do HttpClient esgotado.", new TimeoutException()),
      "html" => Corpo(HttpStatusCode.OK, "<html><body>proxy</body></html>"),
      _ => Corpo(HttpStatusCode.OK, "[1, 2]"),
    }));

    // Act
    var ex = await Assert.ThrowsAsync<InternalServerErrorException>(() => servico.GetAsync("app/prod", TestContext.Current.CancellationToken));

    // Assert
    Assert.Equal("Secrets.OperationFailed", ex.Message);
  }

  // O cancelamento de quem chamou continua sendo cancelamento
  [Fact]
  public async Task GetAsync_ShouldKeepTheCallerCancellation()
  {
    // Arrange
    using var cancelamento = new CancellationTokenSource();
    var servico = Servico(new Resposta(_ =>
    {
      cancelamento.Cancel();
      throw new TaskCanceledException();
    }));

    // Act & Assert
    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => servico.GetAsync("app/prod", cancelamento.Token));
  }

  // Um login com sucesso sem o token na forma esperada é login recusado
  [Theory]
  [InlineData("{\"auth\":{}}")]
  [InlineData("{\"auth\":null}")]
  [InlineData("{\"auth\":{\"client_token\":5}}")]
  [InlineData("[]")]
  public async Task GetAsync_ShouldThrowLoginFailed_WhenTheLoginAnswerHasNoToken(string corpo)
  {
    // Arrange
    var servico = Servico(new Resposta(_ => Corpo(HttpStatusCode.OK, corpo)), appRole: true);

    // Act
    var ex = await Assert.ThrowsAsync<InternalServerErrorException>(() => servico.GetAsync("app/prod", TestContext.Current.CancellationToken));

    // Assert
    Assert.Equal("Secrets.Vault.LoginFailed", ex.Message);
  }
}
