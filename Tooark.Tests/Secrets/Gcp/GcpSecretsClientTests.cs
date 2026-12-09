using Google.Cloud.SecretManager.V1;
using Google.Protobuf;
using Moq;
using Tooark.Exceptions;
using Tooark.Secrets.Gcp.Internal;

namespace Tooark.Tests.Secrets.Gcp;

/// <summary>
/// Testes da criação dos clientes do Google Cloud no primeiro uso.
/// </summary>
public class GcpSecretsClientTests
{
  // Sem credencial, a criação falha com a chave de mensagem; com a credencial depois, a chamada seguinte cria o cliente,
  // sem reiniciar a aplicação
  [Fact]
  public async Task AccessLatestSecretAsync_ShouldRetryTheClientCreation_AfterAFailure()
  {
    // Arrange
    var tentativas = 0;
    var cliente = new Mock<SecretManagerServiceClient>();
    cliente
      .Setup(c => c.AccessSecretVersionAsync(It.IsAny<SecretVersionName>(), It.IsAny<CancellationToken>()))
      .ReturnsAsync(new AccessSecretVersionResponse { Payload = new SecretPayload { Data = ByteString.CopyFromUtf8("valor") } });
    var operacoes = new GcpSecretsClient(
      () => ++tentativas == 1 ? throw new InvalidOperationException("Sem Application Default Credentials.") : cliente.Object,
      () => throw new InvalidOperationException("Não usado."));

    // Act
    var falha = await Assert.ThrowsAsync<InternalServerErrorException>(
      () => operacoes.AccessLatestSecretAsync("projeto", "segredo", TestContext.Current.CancellationToken));
    var valor = await operacoes.AccessLatestSecretAsync("projeto", "segredo", TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("Options.Secrets.Gcp.CredentialsUnavailable", falha.Message);
    Assert.Equal("valor", valor);
    Assert.Equal(2, tentativas);
  }
}
