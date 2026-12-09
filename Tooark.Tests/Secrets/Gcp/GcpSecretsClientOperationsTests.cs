using Google.Api.Gax;
using Google.Api.Gax.Grpc;
using Google.Cloud.ParameterManager.V1;
using Google.Cloud.SecretManager.V1;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Moq;
using Tooark.Secrets.Gcp.Internal;

namespace Tooark.Tests.Secrets.Gcp;

/// <summary>
/// Testes das operações do cliente do Google Cloud sobre o Secret Manager e o Parameter Manager simulados: listagem,
/// leitura da versão mais recente, segredo inexistente e escolha da última versão habilitada do parâmetro.
/// </summary>
public class GcpSecretsClientOperationsTests
{
  // Token de cancelamento do teste
  private static CancellationToken Token => TestContext.Current.CancellationToken;

  // Monta o cliente sobre os dois serviços simulados
  private static GcpSecretsClient Cliente(Mock<SecretManagerServiceClient>? segredos = null, Mock<ParameterManagerClient>? parametros = null) =>
    new(() => (segredos ?? new Mock<SecretManagerServiceClient>()).Object, () => (parametros ?? new Mock<ParameterManagerClient>()).Object);

  // Uma versão de parâmetro, com a data de criação informada
  private static ParameterVersion Versao(string id, int dia, bool desabilitada = false) => new()
  {
    ParameterVersionName = ParameterVersionName.FromProjectLocationParameterParameterVersion("projeto", "global", "limite", id),
    Disabled = desabilitada,
    CreateTime = Timestamp.FromDateTimeOffset(new DateTimeOffset(2026, 1, dia, 0, 0, 0, TimeSpan.Zero))
  };

  // Lê uma sequência assíncrona inteira
  private static async Task<List<string>> ListaAsync(IAsyncEnumerable<string> itens)
  {
    var lista = new List<string>();

    await foreach (var item in itens.WithCancellation(Token))
    {
      lista.Add(item);
    }

    return lista;
  }

  // A listagem devolve só o identificador de cada segredo do projeto
  [Fact]
  public async Task ListSecretIdsAsync_ShouldReturnTheIdOfEachSecret()
  {
    // Arrange
    ListSecretsRequest? pedido = null;
    var segredos = new Mock<SecretManagerServiceClient>();
    segredos
      .Setup(c => c.ListSecretsAsync(It.IsAny<ListSecretsRequest>(), It.IsAny<CallSettings>()))
      .Callback<ListSecretsRequest, CallSettings>((request, _) => pedido = request)
      .Returns(new Pagina<ListSecretsResponse, Secret>(
        new Secret { SecretName = SecretName.FromProjectSecret("projeto", "app-banco") },
        new Secret { SecretName = SecretName.FromProjectSecret("projeto", "app-fila") }));

    // Act
    var ids = await ListaAsync(Cliente(segredos).ListSecretIdsAsync("projeto", Token));

    // Assert
    Assert.Equal(["app-banco", "app-fila"], ids);
    Assert.Equal("projects/projeto", pedido!.Parent);
  }

  // O segredo inexistente, ou sem versão habilitada, volta como nulo; outra falha do serviço chega a quem chamou
  [Theory]
  [InlineData(StatusCode.NotFound, true)]
  [InlineData(StatusCode.FailedPrecondition, true)]
  [InlineData(StatusCode.PermissionDenied, false)]
  public async Task AccessLatestSecretAsync_ShouldReturnNull_OnlyWhenTheSecretHasNoValue(StatusCode codigo, bool nulo)
  {
    // Arrange
    var segredos = new Mock<SecretManagerServiceClient>();
    segredos
      .Setup(c => c.AccessSecretVersionAsync(It.IsAny<SecretVersionName>(), It.IsAny<CancellationToken>()))
      .ThrowsAsync(new RpcException(new Status(codigo, "falha simulada")));

    // Act
    var excecao = await Record.ExceptionAsync(async () => Assert.Null(await Cliente(segredos).AccessLatestSecretAsync("projeto", "app-banco", Token)));

    // Assert
    Assert.Equal(nulo, excecao is null);
    Assert.Equal(!nulo, excecao is RpcException);
  }

  // A leitura pede a versão "latest" do segredo
  [Fact]
  public async Task AccessLatestSecretAsync_ShouldAskForTheLatestVersion()
  {
    // Arrange
    SecretVersionName? nome = null;
    var segredos = new Mock<SecretManagerServiceClient>();
    segredos
      .Setup(c => c.AccessSecretVersionAsync(It.IsAny<SecretVersionName>(), It.IsAny<CancellationToken>()))
      .Callback<SecretVersionName, CancellationToken>((name, _) => nome = name)
      .ReturnsAsync(new AccessSecretVersionResponse { Payload = new SecretPayload { Data = ByteString.CopyFromUtf8("valor") } });

    // Act
    var valor = await Cliente(segredos).AccessLatestSecretAsync("projeto", "app-banco", Token);

    // Assert
    Assert.Equal("valor", valor);
    Assert.Equal("projects/projeto/secrets/app-banco/versions/latest", nome!.ToString());
  }

  // A listagem dos parâmetros devolve só o identificador de cada um, na localização global
  [Fact]
  public async Task ListParameterIdsAsync_ShouldReturnTheIdOfEachParameter()
  {
    // Arrange
    ListParametersRequest? pedido = null;
    var parametros = new Mock<ParameterManagerClient>();
    parametros
      .Setup(c => c.ListParametersAsync(It.IsAny<ListParametersRequest>(), It.IsAny<CallSettings>()))
      .Callback<ListParametersRequest, CallSettings>((request, _) => pedido = request)
      .Returns(new Pagina<ListParametersResponse, Parameter>(
        new Parameter { ParameterName = ParameterName.FromProjectLocationParameter("projeto", "global", "limite") },
        new Parameter { ParameterName = ParameterName.FromProjectLocationParameter("projeto", "global", "tema") }));

    // Act
    var ids = await ListaAsync(Cliente(parametros: parametros).ListParameterIdsAsync("projeto", Token));

    // Assert
    Assert.Equal(["limite", "tema"], ids);
    Assert.Equal("projects/projeto/locations/global", pedido!.Parent);
  }

  // O parâmetro sem versão, ou só com versões desabilitadas, volta como nulo, sem pedir a renderização
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task RenderLatestParameterAsync_ShouldReturnNull_WithoutAnEnabledVersion(bool comDesabilitada)
  {
    // Arrange
    var parametros = new Mock<ParameterManagerClient>();
    parametros
      .Setup(c => c.ListParameterVersionsAsync(It.IsAny<ListParameterVersionsRequest>(), It.IsAny<CallSettings>()))
      .Returns(comDesabilitada
        ? new Pagina<ListParameterVersionsResponse, ParameterVersion>(Versao("v1", 1, desabilitada: true))
        : new Pagina<ListParameterVersionsResponse, ParameterVersion>());

    // Act
    var valor = await Cliente(parametros: parametros).RenderLatestParameterAsync("projeto", "limite", Token);

    // Assert
    Assert.Null(valor);
    parametros.Verify(c => c.RenderParameterVersionAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
  }

  // Vale a versão habilitada criada por último, fora da ordem da listagem; a desabilitada mais nova não conta
  [Fact]
  public async Task RenderLatestParameterAsync_ShouldRenderTheNewestEnabledVersion()
  {
    // Arrange
    string? renderizada = null;
    var parametros = new Mock<ParameterManagerClient>();
    parametros
      .Setup(c => c.ListParameterVersionsAsync(It.IsAny<ListParameterVersionsRequest>(), It.IsAny<CallSettings>()))
      .Returns(new Pagina<ListParameterVersionsResponse, ParameterVersion>(
        Versao("v2", 10), Versao("v3", 20), Versao("v1", 5), Versao("v4", 25, desabilitada: true)));
    parametros
      .Setup(c => c.RenderParameterVersionAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Callback<string, CancellationToken>((name, _) => renderizada = name)
      .ReturnsAsync(new RenderParameterVersionResponse { RenderedPayload = ByteString.CopyFromUtf8("100") });

    // Act
    var valor = await Cliente(parametros: parametros).RenderLatestParameterAsync("projeto", "limite", Token);

    // Assert
    Assert.Equal("100", valor);
    Assert.Equal("projects/projeto/locations/global/parameters/limite/versions/v3", renderizada);
  }

  // Sem conteúdo renderizado, vale o conteúdo da versão; sem nenhum dos dois, nulo
  [Theory]
  [InlineData("bruto", "bruto")]
  [InlineData(null, null)]
  public async Task RenderLatestParameterAsync_ShouldFallBackToThePayload(string? conteudo, string? esperado)
  {
    // Arrange
    var resposta = new RenderParameterVersionResponse();

    if (conteudo is not null)
    {
      resposta.Payload = new ParameterVersionPayload { Data = ByteString.CopyFromUtf8(conteudo) };
    }

    var parametros = new Mock<ParameterManagerClient>();
    parametros
      .Setup(c => c.ListParameterVersionsAsync(It.IsAny<ListParameterVersionsRequest>(), It.IsAny<CallSettings>()))
      .Returns(new Pagina<ListParameterVersionsResponse, ParameterVersion>(Versao("v1", 1)));
    parametros
      .Setup(c => c.RenderParameterVersionAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .ReturnsAsync(resposta);

    // Act
    var valor = await Cliente(parametros: parametros).RenderLatestParameterAsync("projeto", "limite", Token);

    // Assert
    Assert.Equal(esperado, valor);
  }

  // Uma página de resultados em memória, no lugar da paginação do serviço
  private sealed class Pagina<TResponse, TResource>(params TResource[] itens) : PagedAsyncEnumerable<TResponse, TResource>
  {
    public override async IAsyncEnumerator<TResource> GetAsyncEnumerator(CancellationToken cancellationToken = default)
    {
      foreach (var item in itens)
      {
        await Task.Yield();

        yield return item;
      }
    }
  }
}
