using System.Net;
using System.Text;
using System.Text.Json;
using Google;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Http;
using Google.Apis.Requests;
using Google.Apis.Services;
using Google.Cloud.Storage.V1;
using Moq;
using Tooark.Exceptions;
using Tooark.Storage.Dtos;
using Tooark.Storage.Enums;
using Tooark.Storage.Gcp;
using Tooark.Storage.Gcp.Options;
using StorageObject = Google.Apis.Storage.v1.Data.Object;
using StorageService = Google.Apis.Storage.v1.StorageService;

namespace Tooark.Tests.Storage.Gcp;

/// <summary>
/// Testes do upload direto do navegador ao Google Cloud Storage.
/// </summary>
public class GcpDirectUploadServiceTests
{
  // Bucket padrão das opções dos testes
  private const string Bucket = "tooark-testes";

  // Um MiB em bytes
  private const long MiB = 1024 * 1024;

  // URI de uma sessão resumível, como o Google devolve ao abrir a sessão
  private const string Sessao = "https://storage.googleapis.com/upload/storage/v1/b/tooark-testes/o?uploadType=resumable&upload_id=ABC123";

  // Handler HTTP falso que registra as requisições e responde com o status informado
  private sealed class HandlerFalso(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
  {
    public List<HttpRequestMessage> Requisicoes { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Requisicoes.Add(request);
      return Task.FromResult(responder(request));
    }
  }

  // Fábrica de clientes HTTP do Google sobre o handler falso
  private sealed class FabricaFalsa(HttpMessageHandler handler) : Google.Apis.Http.IHttpClientFactory
  {
    public ConfigurableHttpClient CreateHttpClient(CreateHttpClientArgs args) => new(new ConfigurableMessageHandler(handler));
  }

  // Assinador de URLs com a conta de serviço falsa
  private static UrlSigner AssinadorFalso() =>
    UrlSigner.FromCredential(CredentialFactory.FromJson<ServiceAccountCredential>(GcpStorageServiceTests.ContaDeServicoFalsa()));

  // Cria o serviço sobre o cliente informado
  private static GcpDirectUploadService Criar(StorageClient cliente, Action<GcpStorageOptions>? configurar = null)
  {
    var opcoes = new GcpStorageOptions { Bucket = Bucket };
    configurar?.Invoke(opcoes);

    return new(cliente, AssinadorFalso(), Microsoft.Extensions.Options.Options.Create(opcoes));
  }

  // Cliente falso com o serviço HTTP do Google sobre o handler informado
  private static Mock<StorageClient> ClienteComHttp(HandlerFalso handler)
  {
    var servico = new StorageService(new BaseClientService.Initializer { HttpClientFactory = new FabricaFalsa(handler) });
    var cliente = new Mock<StorageClient>();
    cliente.Setup(c => c.Service).Returns(servico);

    return cliente;
  }

  // Monta a exceção do Google Cloud Storage com o status e a mensagem informados
  private static GoogleApiException ErroGcs(HttpStatusCode status, string mensagem) =>
    new("storage", mensagem) { HttpStatusCode = status, Error = new RequestError { Code = (int)status, Message = mensagem } };

  // Testa se a sessão é aberta pelo servidor com tamanho, tipo, Cache-Control e origem
  [Fact]
  public async Task StartUploadAsync_ShouldInitiateResumableSession()
  {
    // Arrange
    StorageObject? destino = null;
    long? tamanho = null;
    UploadObjectOptions? opcoes = null;
    var cliente = new Mock<StorageClient>();
    cliente
      .Setup(c => c.InitiateUploadSessionAsync(It.IsAny<StorageObject>(), It.IsAny<long?>(), It.IsAny<UploadObjectOptions>(), It.IsAny<CancellationToken>()))
      .Callback<StorageObject, long?, UploadObjectOptions, CancellationToken>((objeto, t, o, _) => (destino, tamanho, opcoes) = (objeto, t, o))
      .ReturnsAsync(new Uri(Sessao));
    var antes = DateTimeOffset.UtcNow;

    // Act
    var sessao = await Criar(cliente.Object, o => o.UploadPartSizeMegabytes = 8).StartUploadAsync(new DirectUploadRequest
    {
      Key = "videos/a.mp4",
      Size = 20 * MiB,
      ContentType = "video/mp4",
      CacheControl = "private, max-age=600",
      Origin = "https://App.Exemplo.com/",
      Expiration = TimeSpan.FromMinutes(5)
    }, TestContext.Current.CancellationToken);

    // Assert
    Assert.NotNull(destino);
    Assert.Equal(Bucket, destino.Bucket);
    Assert.Equal("videos/a.mp4", destino.Name);
    Assert.Equal("video/mp4", destino.ContentType);
    Assert.Equal("private, max-age=600", destino.CacheControl);
    Assert.Equal(20 * MiB, tamanho);
    Assert.Equal("https://app.exemplo.com", opcoes!.Origin);
    Assert.Equal(EDirectUploadMode.Resumable, sessao.Mode);
    Assert.Equal(Sessao, sessao.UploadId);
    Assert.Equal(new Uri(Sessao), sessao.SessionUri);
    Assert.Equal(8 * MiB, sessao.PartSize);
    Assert.Equal(0, sessao.PartSize % UploadObjectOptions.MinimumChunkSize);
    Assert.Empty(sessao.Parts);
    Assert.InRange(sessao.ExpiresAt, antes.AddDays(7), DateTimeOffset.UtcNow.AddDays(7));
  }

  // Testa se a sessão sem origem é aberta sem o cabeçalho, para clientes fora do navegador
  [Fact]
  public async Task StartUploadAsync_ShouldInitiateWithoutOrigin_WhenNotInformed()
  {
    // Arrange
    UploadObjectOptions? opcoes = null;
    var cliente = new Mock<StorageClient>();
    cliente
      .Setup(c => c.InitiateUploadSessionAsync(It.IsAny<StorageObject>(), It.IsAny<long?>(), It.IsAny<UploadObjectOptions>(), It.IsAny<CancellationToken>()))
      .Callback<StorageObject, long?, UploadObjectOptions, CancellationToken>((_, _, o, _) => opcoes = o)
      .ReturnsAsync(new Uri(Sessao));

    // Act
    await Criar(cliente.Object).StartUploadAsync(new DirectUploadRequest { Key = "a.mp4", Size = MiB, ContentType = "video/mp4" }, TestContext.Current.CancellationToken);

    // Assert
    Assert.Null(opcoes!.Origin);
  }

  // Testa se a falha ao abrir a sessão vira exceção do Tooark
  [Fact]
  public async Task StartUploadAsync_ShouldMapGcsErrors()
  {
    // Arrange
    var cliente = new Mock<StorageClient>();
    cliente
      .Setup(c => c.InitiateUploadSessionAsync(It.IsAny<StorageObject>(), It.IsAny<long?>(), It.IsAny<UploadObjectOptions>(), It.IsAny<CancellationToken>()))
      .ThrowsAsync(ErroGcs(HttpStatusCode.Forbidden, "Access denied."));

    // Act
    var ex = await Assert.ThrowsAsync<InternalServerErrorException>(() => Criar(cliente.Object).StartUploadAsync(
      new DirectUploadRequest { Key = "a.mp4", Size = MiB, ContentType = "video/mp4" },
      TestContext.Current.CancellationToken));

    // Assert
    Assert.Contains("Storage.AccessDenied", ex.GetErrorMessages());
  }

  // Resposta da sessão terminada: 200 com o objeto que ela criou, em JSON
  private static HttpResponseMessage SessaoTerminada(string nome = "videos/a.mp4", long tamanho = 20 * MiB, long geracao = 1700) =>
    new(HttpStatusCode.OK)
    {
      Content = new StringContent(
        $$"""{"bucket":"{{Bucket}}","name":"{{nome}}","size":"{{tamanho}}","generation":"{{geracao}}"}""",
        Encoding.UTF8,
        "application/json")
    };

  // Conclui o upload de 20 MiB em videos/a.mp4 com a sessão de teste
  private static Task<StorageObjectDto> Concluir(StorageClient cliente) =>
    Criar(cliente).CompleteUploadAsync(
      new DirectUploadCompleteRequest { Key = "videos/a.mp4", UploadId = Sessao, Size = 20 * MiB },
      TestContext.Current.CancellationToken);

  // Testa se a conclusão pergunta à sessão se ela terminou e devolve o objeto atual, da mesma geração
  [Fact]
  public async Task CompleteUploadAsync_ShouldQueryTheSession_AndReturnTheObject()
  {
    // Arrange
    string? intervalo = null;
    long? corpo = null;
    var handler = new HandlerFalso(requisicao =>
    {
      intervalo = string.Join(",", requisicao.Content!.Headers.GetValues("Content-Range"));
      corpo = requisicao.Content.Headers.ContentLength;
      return SessaoTerminada();
    });
    var cliente = ClienteComHttp(handler);
    cliente
      .Setup(c => c.GetObjectAsync(Bucket, "videos/a.mp4", It.IsAny<GetObjectOptions>(), It.IsAny<CancellationToken>()))
      .ReturnsAsync(new StorageObject { Size = (ulong)(20 * MiB), ContentType = "video/mp4", ETag = "CJ7s9Z8CEAE=", Generation = 1700 });

    // Act
    var objeto = await Concluir(cliente.Object);

    // Assert
    var requisicao = Assert.Single(handler.Requisicoes);
    Assert.Equal(HttpMethod.Put, requisicao.Method);
    Assert.Equal(new Uri(Sessao), requisicao.RequestUri);
    Assert.Equal("bytes */*", intervalo);
    Assert.Equal(0, corpo);
    Assert.Equal(20 * MiB, objeto.Size);
    Assert.Equal("video/mp4", objeto.ContentType);
    Assert.Equal("CJ7s9Z8CEAE=", objeto.ETag);
  }

  // Testa se a sessão que ainda espera conteúdo, a cancelada ou vencida e uma resposta inesperada viram exceções do Tooark
  [Theory]
  [InlineData(308, typeof(BadRequestException), "Storage.UploadIncomplete")]
  [InlineData(404, typeof(NotFoundException), "Storage.UploadNotFound")]
  [InlineData(410, typeof(NotFoundException), "Storage.UploadNotFound")]
  [InlineData(400, typeof(InternalServerErrorException), "Storage.OperationFailed")]
  [InlineData(500, typeof(InternalServerErrorException), "Storage.OperationFailed")]
  public async Task CompleteUploadAsync_ShouldThrow_WhenTheSessionIsNotFinished(int status, Type tipo, string mensagem)
  {
    // Arrange
    var cliente = ClienteComHttp(new HandlerFalso(_ => new HttpResponseMessage((HttpStatusCode)status)));

    // Act
    var ex = (TooarkException)await Assert.ThrowsAsync(tipo, () => Concluir(cliente.Object));

    // Assert
    Assert.Equal(mensagem, ex.Message);
    cliente.Verify(c => c.GetObjectAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<GetObjectOptions>(), It.IsAny<CancellationToken>()), Times.Never);
  }

  // Testa se a sessão terminada de outra chave ou com outro tamanho é recusada
  [Theory]
  [InlineData("videos/outro.mp4", 20, "Storage.UploadIdInvalid")]
  [InlineData("videos/a.mp4", 19, "Storage.UploadSizeMismatch")]
  public async Task CompleteUploadAsync_ShouldThrow_WhenTheSessionObjectDiffers(string nome, long megabytes, string mensagem)
  {
    // Arrange
    var cliente = ClienteComHttp(new HandlerFalso(_ => SessaoTerminada(nome, megabytes * MiB)));

    // Act
    var ex = await Assert.ThrowsAsync<BadRequestException>(() => Concluir(cliente.Object));

    // Assert
    Assert.Equal(mensagem, ex.Message);
  }

  // Testa se o objeto apagado ou trocado depois da sessão não volta como se fosse o deste upload
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task CompleteUploadAsync_ShouldThrow_WhenTheObjectWasDeletedOrReplaced(bool trocado)
  {
    // Arrange
    var cliente = ClienteComHttp(new HandlerFalso(_ => SessaoTerminada()));
    var consulta = cliente.Setup(c => c.GetObjectAsync(Bucket, "videos/a.mp4", It.IsAny<GetObjectOptions>(), It.IsAny<CancellationToken>()));

    if (trocado)
    {
      consulta.ReturnsAsync(new StorageObject { Size = (ulong)(20 * MiB), Generation = 1800 });
    }
    else
    {
      consulta.ThrowsAsync(ErroGcs(HttpStatusCode.NotFound, "No such object: tooark-testes/videos/a.mp4"));
    }

    // Act
    var ex = await Assert.ThrowsAsync<NotFoundException>(() => Concluir(cliente.Object));

    // Assert
    Assert.Equal("Storage.UploadNotFound", ex.Message);
  }

  // Testa se uma resposta 200 que não é o objeto em JSON vira falha do provedor
  [Fact]
  public async Task CompleteUploadAsync_ShouldThrow_WhenTheSessionAnswerIsNotJson()
  {
    // Arrange
    var cliente = ClienteComHttp(new HandlerFalso(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>") }));

    // Act
    var ex = await Assert.ThrowsAsync<InternalServerErrorException>(() => Concluir(cliente.Object));

    // Assert
    Assert.Equal("Storage.OperationFailed", ex.Message);
  }

  // Testa se um identificador que aponta para outro caminho do host, outro bucket ou outra chave é recusado antes de
  // qualquer requisição: o servidor não envia a credencial para apagar ou tocar um objeto qualquer
  [Theory]
  [InlineData("https://storage.googleapis.com/storage/v1/b/tooark-testes/o/segredo.pdf?x=upload_id=1")]
  [InlineData("https://storage.googleapis.com/storage/v1/b/tooark-testes/o/segredo.pdf?upload_id=1")]
  [InlineData("https://storage.googleapis.com/upload/storage/v1/b/outro-bucket/o?uploadType=resumable&upload_id=ABC123")]
  [InlineData("https://storage.googleapis.com/upload/storage/v1/b/tooark-testes/o/../../outro/o?upload_id=ABC123")]
  [InlineData("https://storage.googleapis.com/upload/storage/v1/b/tooark-testes/o?uploadType=resumable&upload_id=")]
  [InlineData("https://storage.googleapis.com/upload/storage/v1/b/tooark-testes/o?uploadType=resumable&xupload_id=ABC123")]
  [InlineData("https://storage.googleapis.com/upload/storage/v1/b/tooark-testes/o?name=videos%2Foutro.mp4&upload_id=ABC123")]
  [InlineData("https://usuario@storage.googleapis.com/upload/storage/v1/b/tooark-testes/o?upload_id=ABC123")]
  public async Task AbortAndComplete_ShouldRefuseAnUploadIdOutsideTheBucketUploadPath(string uploadId)
  {
    // Arrange
    var handler = new HandlerFalso(_ => new HttpResponseMessage(HttpStatusCode.NoContent));
    var servico = Criar(ClienteComHttp(handler).Object);

    // Act
    var abort = await Assert.ThrowsAsync<BadRequestException>(() => servico.AbortUploadAsync("videos/a.mp4", uploadId, cancellationToken: TestContext.Current.CancellationToken));
    var conclusao = await Assert.ThrowsAsync<BadRequestException>(() => servico.CompleteUploadAsync(
      new DirectUploadCompleteRequest { Key = "videos/a.mp4", UploadId = uploadId, Size = MiB },
      TestContext.Current.CancellationToken));

    // Assert
    Assert.Equal("Storage.UploadIdInvalid", abort.Message);
    Assert.Equal("Storage.UploadIdInvalid", conclusao.Message);
    Assert.Empty(handler.Requisicoes);
  }

  // Testa se a sessão com a chave na URI (name) passa quando é a chave da chamada
  [Fact]
  public async Task AbortUploadAsync_ShouldAcceptTheSessionOfTheSameKey()
  {
    // Arrange
    var handler = new HandlerFalso(_ => new HttpResponseMessage((HttpStatusCode)499));
    var servico = Criar(ClienteComHttp(handler).Object);
    const string sessao = "https://storage.googleapis.com/upload/storage/v1/b/tooark-testes/o?uploadType=resumable&name=videos%2Fa.mp4&upload_id=ABC123";

    // Act
    var cancelada = await servico.AbortUploadAsync("videos/a.mp4", sessao, cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.True(cancelada);
    Assert.Single(handler.Requisicoes);
  }

  // Testa se o abort cancela a sessão com DELETE na URI dela
  [Theory]
  [InlineData(499, true)]
  [InlineData(204, true)]
  [InlineData(200, false)]
  [InlineData(404, false)]
  [InlineData(410, false)]
  public async Task AbortUploadAsync_ShouldDeleteSession(int status, bool esperado)
  {
    // Arrange
    var handler = new HandlerFalso(_ => new HttpResponseMessage((HttpStatusCode)status));
    var cliente = ClienteComHttp(handler);

    // Act
    var resultado = await Criar(cliente.Object).AbortUploadAsync("videos/a.mp4", Sessao, cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal(esperado, resultado);
    var requisicao = Assert.Single(handler.Requisicoes);
    Assert.Equal(HttpMethod.Delete, requisicao.Method);
    Assert.Equal(new Uri(Sessao), requisicao.RequestUri);
  }

  // Testa se uma resposta inesperada ao cancelamento vira exceção do Tooark
  [Fact]
  public async Task AbortUploadAsync_ShouldThrow_WhenGoogleAnswersUnexpectedly()
  {
    // Arrange
    var cliente = ClienteComHttp(new HandlerFalso(_ => new HttpResponseMessage(HttpStatusCode.BadRequest)));

    // Act
    var ex = await Assert.ThrowsAsync<InternalServerErrorException>(() => Criar(cliente.Object).AbortUploadAsync("a.mp4", Sessao, cancellationToken: TestContext.Current.CancellationToken));

    // Assert
    Assert.Contains("Storage.OperationFailed", ex.GetErrorMessages());
  }

  // Testa se a falha de rede no cancelamento vira exceção do Tooark
  [Fact]
  public async Task AbortUploadAsync_ShouldMapNetworkFailures()
  {
    // Arrange
    var cliente = ClienteComHttp(new HandlerFalso(_ => throw new HttpRequestException("sem rede")));

    // Act
    var ex = await Assert.ThrowsAsync<InternalServerErrorException>(() => Criar(cliente.Object).AbortUploadAsync("a.mp4", Sessao, cancellationToken: TestContext.Current.CancellationToken));

    // Assert
    Assert.Contains("Storage.OperationFailed", ex.GetErrorMessages());
  }

  // Testa se um identificador de outro endereço é recusado sem nenhuma requisição
  [Theory]
  [InlineData("https://atacante.exemplo.com/upload/storage/v1/b/tooark-testes/o?upload_id=ABC123")]
  [InlineData("http://storage.googleapis.com/upload/storage/v1/b/tooark-testes/o?upload_id=ABC123")]
  [InlineData("https://storage.googleapis.com:8443/upload/storage/v1/b/tooark-testes/o?upload_id=ABC123")]
  [InlineData("https://storage.googleapis.com/upload/storage/v1/b/tooark-testes/o")]
  [InlineData("upload-1")]
  public async Task AbortAndComplete_ShouldThrow_WhenUploadIdIsNotASessionOfThisStorage(string uploadId)
  {
    // Arrange
    var handler = new HandlerFalso(_ => new HttpResponseMessage((HttpStatusCode)499));
    var cliente = ClienteComHttp(handler);
    var servico = Criar(cliente.Object);

    // Act
    var abort = await Assert.ThrowsAsync<BadRequestException>(() => servico.AbortUploadAsync("a.mp4", uploadId, cancellationToken: TestContext.Current.CancellationToken));
    var conclusao = await Assert.ThrowsAsync<BadRequestException>(() => servico.CompleteUploadAsync(
      new DirectUploadCompleteRequest { Key = "a.mp4", UploadId = uploadId, Size = MiB },
      TestContext.Current.CancellationToken));

    // Assert
    Assert.Contains("Storage.UploadIdInvalid", abort.GetErrorMessages());
    Assert.Contains("Storage.UploadIdInvalid", conclusao.GetErrorMessages());
    Assert.Empty(handler.Requisicoes);
    cliente.Verify(c => c.GetObjectAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<GetObjectOptions>(), It.IsAny<CancellationToken>()), Times.Never);
  }

  // Testa se o formulário é assinado localmente com a política V4 de tamanho, tipo e Cache-Control
  [Fact]
  public async Task CreateUploadFormAsync_ShouldSignPostPolicyLocally()
  {
    // Arrange
    var servico = Criar(new Mock<StorageClient>().Object);
    var antes = DateTimeOffset.UtcNow;

    // Act
    var formulario = await servico.CreateUploadFormAsync(new UploadFormRequest
    {
      Key = "fotos/a.png",
      ContentType = "image/png",
      MaxSize = 2 * MiB,
      CacheControl = "public, max-age=60",
      Expiration = TimeSpan.FromMinutes(10)
    }, TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("storage.googleapis.com", formulario.Url.Host);
    Assert.Contains(Bucket, formulario.Url.AbsoluteUri);
    Assert.Equal("fotos/a.png", formulario.Fields["key"]);
    // O Google usa os nomes em minúsculas; os nomes dos campos do POST não diferenciam maiúsculas
    Assert.Equal("image/png", formulario.Fields["content-type"]);
    Assert.Equal("public, max-age=60", formulario.Fields["cache-control"]);
    Assert.Equal("GOOG4-RSA-SHA256", formulario.Fields["x-goog-algorithm"]);
    Assert.False(string.IsNullOrEmpty(formulario.Fields["x-goog-signature"]));
    Assert.Equal(2 * MiB, formulario.MaxSize);
    Assert.InRange(formulario.ExpiresAt, antes.AddMinutes(10), DateTimeOffset.UtcNow.AddMinutes(10));

    var politica = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(formulario.Fields["policy"]))).RootElement;
    var condicoes = politica.GetProperty("conditions").EnumerateArray().Select(c => c.GetRawText()).ToList();
    Assert.Contains($"[\"content-length-range\",1,{2 * MiB}]", condicoes);
    Assert.Contains(condicoes, c => c.Contains("content-type", StringComparison.OrdinalIgnoreCase) && c.Contains("image/png", StringComparison.Ordinal));
    Assert.Contains(condicoes, c => c.Contains("cache-control", StringComparison.OrdinalIgnoreCase) && c.Contains("max-age=60", StringComparison.Ordinal));
  }

  // Testa se a credencial que não assina vira erro de configuração no formulário
  [Fact]
  public async Task CreateUploadFormAsync_ShouldThrow_WhenCredentialCannotSign()
  {
    // Arrange
    var assinador = new Lazy<UrlSigner>(() => throw new InvalidOperationException("credencial de usuário não assina"));
    var servico = new GcpDirectUploadService(
      new Mock<StorageClient>().Object,
      assinador,
      Microsoft.Extensions.Options.Options.Create(new GcpStorageOptions { Bucket = Bucket }));

    // Act
    var ex = await Assert.ThrowsAsync<InternalServerErrorException>(() => servico.CreateUploadFormAsync(
      new UploadFormRequest { Key = "a.png", ContentType = "image/png" },
      TestContext.Current.CancellationToken));

    // Assert
    Assert.Contains("Storage.SigningNotSupported", ex.GetErrorMessages());
  }
}
