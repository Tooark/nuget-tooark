using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Web;
using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Moq;
using Tooark.Exceptions;
using Tooark.Storage.Aws;
using Tooark.Storage.Aws.Options;
using Tooark.Storage.Dtos;
using Tooark.Storage.Enums;
using NotFoundException = Tooark.Exceptions.NotFoundException;

namespace Tooark.Tests.Storage.Aws;

/// <summary>
/// Testes do upload direto do navegador ao Amazon S3.
/// </summary>
public class AwsDirectUploadServiceTests
{
  // Bucket padrão das opções dos testes
  private const string Bucket = "tooark-testes";

  // Um MiB em bytes
  private const long MiB = 1024 * 1024;

  // Cria o serviço sobre o cliente informado
  private static AwsDirectUploadService Criar(IAmazonS3 cliente, Action<AwsStorageOptions>? configurar = null)
  {
    var opcoes = new AwsStorageOptions { Bucket = Bucket };
    configurar?.Invoke(opcoes);

    return new(cliente, Microsoft.Extensions.Options.Options.Create(opcoes));
  }

  // Cliente real com credencial fixa: a assinatura é local e não usa rede
  private static AmazonS3Client ClienteReal() =>
    new(new BasicAWSCredentials("AKIAEXEMPLO", "segredo"), RegionEndpoint.SAEast1);

  // Monta a exceção do S3 com o status e o código informados
  private static AmazonS3Exception ErroS3(HttpStatusCode status, string codigo) =>
    new("falha") { StatusCode = status, ErrorCode = codigo };

  // Cliente que abre o multipart e assina as partes com URLs falsas, registrando os pedidos
  private static Mock<IAmazonS3> ClienteDeSessao(List<GetPreSignedUrlRequest> assinadas, Action<InitiateMultipartUploadRequest>? iniciado = null)
  {
    var cliente = new Mock<IAmazonS3>();
    cliente
      .Setup(c => c.InitiateMultipartUploadAsync(It.IsAny<InitiateMultipartUploadRequest>(), It.IsAny<CancellationToken>()))
      .Callback<InitiateMultipartUploadRequest, CancellationToken>((request, _) => iniciado?.Invoke(request))
      .ReturnsAsync(new InitiateMultipartUploadResponse { UploadId = "upload-1" });
    cliente
      .Setup(c => c.GetPreSignedURLAsync(It.IsAny<GetPreSignedUrlRequest>()))
      .ReturnsAsync((GetPreSignedUrlRequest request) =>
      {
        assinadas.Add(request);
        return $"https://{Bucket}.s3.amazonaws.com/{request.Key}?partNumber={request.PartNumber}&uploadId={request.UploadId}";
      });

    return cliente;
  }

  // Cliente que devolve as partes recebidas numa página só
  private static Mock<IAmazonS3> ClienteDeConclusao(params (int Numero, long Tamanho, string ETag)[] recebidas)
  {
    var cliente = new Mock<IAmazonS3>();
    cliente
      .Setup(c => c.ListPartsAsync(It.IsAny<ListPartsRequest>(), It.IsAny<CancellationToken>()))
      .ReturnsAsync(new ListPartsResponse
      {
        Parts = [.. recebidas.Select(p => new PartDetail { PartNumber = p.Numero, Size = p.Tamanho, ETag = p.ETag })],
        IsTruncated = false
      });
    cliente
      .Setup(c => c.CompleteMultipartUploadAsync(It.IsAny<CompleteMultipartUploadRequest>(), It.IsAny<CancellationToken>()))
      .ReturnsAsync(new CompleteMultipartUploadResponse { ETag = "\"final-2\"" });

    var metadados = new GetObjectMetadataResponse { ETag = "\"final-2\"", LastModified = new DateTime(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc) };
    metadados.Headers.ContentLength = recebidas.Sum(p => p.Tamanho);
    metadados.Headers.ContentType = "video/mp4";
    cliente.Setup(c => c.GetObjectMetadataAsync(Bucket, "videos/a.mp4", It.IsAny<CancellationToken>())).ReturnsAsync(metadados);

    return cliente;
  }

  // Lê um campo do formulário: os nomes dos campos do POST não diferenciam maiúsculas
  private static string Campo(UploadFormDto formulario, string nome) =>
    formulario.Fields.Single(c => string.Equals(c.Key, nome, StringComparison.OrdinalIgnoreCase)).Value;

  // Lê a política de um formulário assinado
  private static JsonElement Politica(UploadFormDto formulario) =>
    JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(Campo(formulario, "policy")))).RootElement;

  // Testa se a sessão cria o multipart com tipo e Cache-Control e assina uma URL por parte
  [Fact]
  public async Task StartUploadAsync_ShouldInitiateMultipart_AndSignOneUrlPerPart()
  {
    // Arrange
    var assinadas = new List<GetPreSignedUrlRequest>();
    InitiateMultipartUploadRequest? inicio = null;
    var cliente = ClienteDeSessao(assinadas, request => inicio = request);
    var servico = Criar(cliente.Object, o => o.UploadPartSizeMegabytes = 5);
    var antes = DateTime.UtcNow;

    // Act
    var sessao = await servico.StartUploadAsync(new DirectUploadRequest
    {
      Key = "videos/a.mp4",
      Size = (12 * MiB) + 3,
      ContentType = "video/mp4",
      CacheControl = "private, max-age=600"
    }, TestContext.Current.CancellationToken);

    // Assert
    Assert.NotNull(inicio);
    Assert.Equal(Bucket, inicio.BucketName);
    Assert.Equal("videos/a.mp4", inicio.Key);
    Assert.Equal("video/mp4", inicio.ContentType);
    Assert.Equal("private, max-age=600", inicio.Headers.CacheControl);
    Assert.Equal(EDirectUploadMode.Parts, sessao.Mode);
    Assert.Equal("upload-1", sessao.UploadId);
    Assert.Null(sessao.SessionUri);
    Assert.Equal(5 * MiB, sessao.PartSize);
    Assert.Equal([1, 2, 3], sessao.Parts.Select(p => p.PartNumber));
    Assert.Equal([0, 5 * MiB, 10 * MiB], sessao.Parts.Select(p => p.Offset));
    Assert.Equal([5 * MiB, 5 * MiB, (2 * MiB) + 3], sessao.Parts.Select(p => p.Size));
    Assert.All(assinadas, pedido =>
    {
      Assert.Equal(HttpVerb.PUT, pedido.Verb);
      Assert.Equal("upload-1", pedido.UploadId);
      Assert.InRange(pedido.Expires!.Value, antes.AddMinutes(60), DateTime.UtcNow.AddMinutes(60));
    });
    Assert.Equal([1, 2, 3], assinadas.Select(p => p.PartNumber!.Value));
    Assert.Equal(new DateTimeOffset(assinadas[0].Expires!.Value, TimeSpan.Zero), sessao.ExpiresAt);
  }

  // Testa se a parte cresce em MiB inteiros para o arquivo caber em 10.000 partes
  [Fact]
  public async Task StartUploadAsync_ShouldGrowPartSize_ToStayWithinMaxParts()
  {
    // Arrange
    var assinadas = new List<GetPreSignedUrlRequest>();
    var servico = Criar(ClienteDeSessao(assinadas).Object, o => o.MaxUploadSizeMegabytes = 5 * 1024 * 1024);
    var tamanho = (10_000 * 16 * MiB) + 1;

    // Act
    var sessao = await servico.StartUploadAsync(new DirectUploadRequest { Key = "backup.tar", Size = tamanho, ContentType = "application/x-tar" }, TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal(17 * MiB, sessao.PartSize);
    Assert.InRange(sessao.Parts.Count, 1, AwsDirectUploadService.MaxParts);
    Assert.Equal(tamanho, sessao.Parts.Sum(p => p.Size));
    Assert.Equal(tamanho - sessao.Parts[^1].Size, sessao.Parts[^1].Offset);
  }

  // Testa se a URL de cada parte é assinada localmente com o upload e o número da parte
  [Fact]
  public async Task StartUploadAsync_ShouldSignPartUrls_WithRealClient()
  {
    // Arrange
    using var real = ClienteReal();
    var cliente = new Mock<IAmazonS3>();
    cliente
      .Setup(c => c.InitiateMultipartUploadAsync(It.IsAny<InitiateMultipartUploadRequest>(), It.IsAny<CancellationToken>()))
      .ReturnsAsync(new InitiateMultipartUploadResponse { UploadId = "abc123" });
    cliente
      .Setup(c => c.GetPreSignedURLAsync(It.IsAny<GetPreSignedUrlRequest>()))
      .Returns((GetPreSignedUrlRequest request) => real.GetPreSignedURLAsync(request));

    // Act
    var sessao = await Criar(cliente.Object).StartUploadAsync(new DirectUploadRequest { Key = "pasta/a b.mp4", Size = 20 * MiB, ContentType = "video/mp4" }, TestContext.Current.CancellationToken);

    // Assert
    var url = sessao.Parts[1].Url;
    var consulta = HttpUtility.ParseQueryString(url.Query);
    Assert.Equal(Uri.UriSchemeHttps, url.Scheme);
    Assert.Equal("abc123", consulta["uploadId"]);
    Assert.Equal("2", consulta["partNumber"]);
    Assert.InRange(int.Parse(consulta["X-Amz-Expires"]!, CultureInfo.InvariantCulture), 3598, 3600);
    Assert.NotNull(consulta["X-Amz-Signature"]);
    Assert.NotEqual(sessao.Parts[0].Url, sessao.Parts[1].Url);
  }

  // Testa se o multipart aberto é abortado quando a assinatura falha
  [Fact]
  public async Task StartUploadAsync_ShouldAbortMultipart_WhenSigningFails()
  {
    // Arrange
    var cliente = new Mock<IAmazonS3>();
    cliente
      .Setup(c => c.InitiateMultipartUploadAsync(It.IsAny<InitiateMultipartUploadRequest>(), It.IsAny<CancellationToken>()))
      .ReturnsAsync(new InitiateMultipartUploadResponse { UploadId = "upload-1" });
    cliente
      .Setup(c => c.GetPreSignedURLAsync(It.IsAny<GetPreSignedUrlRequest>()))
      .ThrowsAsync(new AmazonClientException("sem credenciais"));
    cliente
      .Setup(c => c.AbortMultipartUploadAsync(It.IsAny<AbortMultipartUploadRequest>(), It.IsAny<CancellationToken>()))
      .ThrowsAsync(new AmazonClientException("sem rede"));

    // Act
    var ex = await Assert.ThrowsAsync<InternalServerErrorException>(() => Criar(cliente.Object).StartUploadAsync(
      new DirectUploadRequest { Key = "a.mp4", Size = MiB, ContentType = "video/mp4" },
      TestContext.Current.CancellationToken));

    // Assert
    Assert.Contains("Storage.OperationFailed", ex.GetErrorMessages());
    Assert.Equal("sem credenciais", ex.InnerException!.Message);
    cliente.Verify(c => c.AbortMultipartUploadAsync(It.Is<AbortMultipartUploadRequest>(r => r.UploadId == "upload-1" && r.Key == "a.mp4"), It.IsAny<CancellationToken>()), Times.Once);
  }

  // Testa se a conclusão junta as partes recebidas, em ordem, com os ETags do S3
  [Fact]
  public async Task CompleteUploadAsync_ShouldCompleteWithReceivedParts()
  {
    // Arrange
    CompleteMultipartUploadRequest? conclusao = null;
    var cliente = ClienteDeConclusao((1, 5 * MiB, "\"a1\""), (2, 2 * MiB, "\"b2\""), (3, MiB, "\"c3\""));
    cliente
      .Setup(c => c.CompleteMultipartUploadAsync(It.IsAny<CompleteMultipartUploadRequest>(), It.IsAny<CancellationToken>()))
      .Callback<CompleteMultipartUploadRequest, CancellationToken>((request, _) => conclusao = request)
      .ReturnsAsync(new CompleteMultipartUploadResponse());

    // Act
    var objeto = await Criar(cliente.Object).CompleteUploadAsync(new DirectUploadCompleteRequest
    {
      Key = "videos/a.mp4",
      UploadId = "upload-1",
      Size = 7 * MiB,
      Parts = [new() { PartNumber = 2, ETag = "b2" }, new() { PartNumber = 1, ETag = "\"a1\"" }]
    }, TestContext.Current.CancellationToken);

    // Assert
    Assert.NotNull(conclusao);
    Assert.Equal("upload-1", conclusao.UploadId);
    Assert.Equal([1, 2], conclusao.PartETags.Select(p => p.PartNumber!.Value));
    Assert.Equal(["\"a1\"", "\"b2\""], conclusao.PartETags.Select(p => p.ETag));
    Assert.Equal(8 * MiB, objeto.Size);
    Assert.Equal("video/mp4", objeto.ContentType);
    Assert.Equal("final-2", objeto.ETag);
  }

  // Testa se a conclusão percorre todas as páginas de partes
  [Fact]
  public async Task CompleteUploadAsync_ShouldReadEveryPageOfParts()
  {
    // Arrange
    var cliente = ClienteDeConclusao();
    cliente
      .SetupSequence(c => c.ListPartsAsync(It.IsAny<ListPartsRequest>(), It.IsAny<CancellationToken>()))
      .ReturnsAsync(new ListPartsResponse { Parts = [new PartDetail { PartNumber = 1, Size = 5 * MiB, ETag = "\"a\"" }], IsTruncated = true, NextPartNumberMarker = 1 })
      .ReturnsAsync(new ListPartsResponse { Parts = [new PartDetail { PartNumber = 2, Size = MiB, ETag = "\"b\"" }], IsTruncated = false });

    // Act
    var falhou = await Record.ExceptionAsync(() => Criar(cliente.Object).CompleteUploadAsync(new DirectUploadCompleteRequest
    {
      Key = "videos/a.mp4",
      UploadId = "upload-1",
      Size = 6 * MiB,
      Parts = [new() { PartNumber = 1, ETag = "a" }, new() { PartNumber = 2, ETag = "b" }]
    }, TestContext.Current.CancellationToken));

    // Assert
    Assert.Null(falhou);
    cliente.Verify(c => c.ListPartsAsync(It.Is<ListPartsRequest>(r => r.PartNumberMarker == "1" && r.UploadId == "upload-1"), It.IsAny<CancellationToken>()), Times.Once);
    cliente.Verify(c => c.CompleteMultipartUploadAsync(It.IsAny<CompleteMultipartUploadRequest>(), It.IsAny<CancellationToken>()), Times.Once);
  }

  // Testa se a parte não recebida ou com ETag diferente recusa a conclusão sem concluir
  [Theory]
  [InlineData(3, "c")]
  [InlineData(2, "outro")]
  public async Task CompleteUploadAsync_ShouldThrow_WhenPartsDoNotMatch(int numero, string etag)
  {
    // Arrange
    var cliente = ClienteDeConclusao((1, 5 * MiB, "\"a\""), (2, MiB, "\"b\""));

    // Act
    var ex = await Assert.ThrowsAsync<BadRequestException>(() => Criar(cliente.Object).CompleteUploadAsync(new DirectUploadCompleteRequest
    {
      Key = "videos/a.mp4",
      UploadId = "upload-1",
      Size = 6 * MiB,
      Parts = [new() { PartNumber = 1, ETag = "a" }, new() { PartNumber = numero, ETag = etag }]
    }, TestContext.Current.CancellationToken));

    // Assert
    Assert.Contains("Storage.UploadPartsInvalid", ex.GetErrorMessages());
    cliente.Verify(c => c.CompleteMultipartUploadAsync(It.IsAny<CompleteMultipartUploadRequest>(), It.IsAny<CancellationToken>()), Times.Never);
  }

  // Testa se a soma das partes diferente do tamanho registrado recusa a conclusão
  [Theory]
  [InlineData(7 * MiB, "Storage.UploadIncomplete")]
  [InlineData(5 * MiB, "Storage.UploadSizeMismatch")]
  public async Task CompleteUploadAsync_ShouldThrow_WhenTotalDiffersFromSize(long tamanho, string mensagem)
  {
    // Arrange
    var cliente = ClienteDeConclusao((1, 5 * MiB, "\"a\""), (2, MiB, "\"b\""));

    // Act
    var ex = await Assert.ThrowsAsync<BadRequestException>(() => Criar(cliente.Object).CompleteUploadAsync(new DirectUploadCompleteRequest
    {
      Key = "videos/a.mp4",
      UploadId = "upload-1",
      Size = tamanho,
      Parts = [new() { PartNumber = 1, ETag = "a" }, new() { PartNumber = 2, ETag = "b" }]
    }, TestContext.Current.CancellationToken));

    // Assert
    Assert.Contains(mensagem, ex.GetErrorMessages());
    cliente.Verify(c => c.CompleteMultipartUploadAsync(It.IsAny<CompleteMultipartUploadRequest>(), It.IsAny<CancellationToken>()), Times.Never);
  }

  // Testa se a conclusão sem partes é recusada antes de consultar o S3
  [Fact]
  public async Task CompleteUploadAsync_ShouldThrow_WhenNoPartsAreInformed()
  {
    // Arrange
    var cliente = ClienteDeConclusao((1, MiB, "\"a\""));

    // Act
    var ex = await Assert.ThrowsAsync<BadRequestException>(() => Criar(cliente.Object).CompleteUploadAsync(
      new DirectUploadCompleteRequest { Key = "videos/a.mp4", UploadId = "upload-1", Size = MiB },
      TestContext.Current.CancellationToken));

    // Assert
    Assert.Contains("Storage.UploadIncomplete", ex.GetErrorMessages());
    cliente.Verify(c => c.ListPartsAsync(It.IsAny<ListPartsRequest>(), It.IsAny<CancellationToken>()), Times.Never);
  }

  // Testa se as falhas do S3 na conclusão viram as exceções do Tooark
  [Theory]
  [InlineData(HttpStatusCode.NotFound, "NoSuchUpload", typeof(NotFoundException), "Storage.UploadNotFound")]
  [InlineData(HttpStatusCode.BadRequest, "InvalidPart", typeof(BadRequestException), "Storage.UploadPartsInvalid")]
  [InlineData(HttpStatusCode.BadRequest, "EntityTooSmall", typeof(BadRequestException), "Storage.UploadPartsInvalid")]
  [InlineData(HttpStatusCode.Forbidden, "AccessDenied", typeof(InternalServerErrorException), "Storage.AccessDenied")]
  public async Task CompleteUploadAsync_ShouldMapS3Errors(HttpStatusCode status, string codigo, Type tipo, string mensagem)
  {
    // Arrange
    var erro = ErroS3(status, codigo);
    var cliente = ClienteDeConclusao((1, MiB, "\"a\""));
    cliente
      .Setup(c => c.CompleteMultipartUploadAsync(It.IsAny<CompleteMultipartUploadRequest>(), It.IsAny<CancellationToken>()))
      .ThrowsAsync(erro);

    // Act
    var ex = (TooarkException)await Assert.ThrowsAsync(tipo, () => Criar(cliente.Object).CompleteUploadAsync(new DirectUploadCompleteRequest
    {
      Key = "videos/a.mp4",
      UploadId = "upload-1",
      Size = MiB,
      Parts = [new() { PartNumber = 1, ETag = "a" }]
    }, TestContext.Current.CancellationToken));

    // Assert
    Assert.Contains(mensagem, ex.GetErrorMessages());
    Assert.Same(erro, ex.InnerException);
  }

  // Testa se o objeto sumido entre a conclusão e a leitura dos metadados vira a exceção do Tooark, também com a exceção
  // própria do 404 do HeadObject (AWSSDK.S3 4.1.4)
  [Fact]
  public async Task CompleteUploadAsync_ShouldMapSdkNotFoundException_WhenMetadataIsMissing()
  {
    // Arrange
    var erro = new Amazon.S3.Model.NotFoundException("Not Found") { StatusCode = HttpStatusCode.NotFound, ErrorCode = "NotFound" };
    var cliente = ClienteDeConclusao((1, MiB, "\"a\""));
    cliente.Setup(c => c.GetObjectMetadataAsync(Bucket, "videos/a.mp4", It.IsAny<CancellationToken>())).ThrowsAsync(erro);

    // Act
    var ex = await Assert.ThrowsAsync<NotFoundException>(() => Criar(cliente.Object).CompleteUploadAsync(new DirectUploadCompleteRequest
    {
      Key = "videos/a.mp4",
      UploadId = "upload-1",
      Size = MiB,
      Parts = [new() { PartNumber = 1, ETag = "a" }]
    }, TestContext.Current.CancellationToken));

    // Assert
    Assert.Contains("Storage.ObjectNotFound", ex.GetErrorMessages());
    Assert.Same(erro, ex.InnerException);
  }

  // Testa se o abort devolve verdadeiro ao abortar e falso quando o upload não existia mais
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task AbortUploadAsync_ShouldReportWhetherUploadExisted(bool existia)
  {
    // Arrange
    var cliente = new Mock<IAmazonS3>();
    var abort = cliente.Setup(c => c.AbortMultipartUploadAsync(It.Is<AbortMultipartUploadRequest>(r => r.BucketName == Bucket && r.Key == "a.mp4" && r.UploadId == "upload-1"), It.IsAny<CancellationToken>()));

    if (existia)
    {
      abort.ReturnsAsync(new AbortMultipartUploadResponse());
    }
    else
    {
      abort.ThrowsAsync(ErroS3(HttpStatusCode.NotFound, "NoSuchUpload"));
    }

    // Act
    var resultado = await Criar(cliente.Object).AbortUploadAsync("a.mp4", "upload-1", cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal(existia, resultado);
  }

  // Testa se o abort com acesso negado vira exceção do Tooark
  [Fact]
  public async Task AbortUploadAsync_ShouldMapS3Errors()
  {
    // Arrange
    var cliente = new Mock<IAmazonS3>();
    cliente
      .Setup(c => c.AbortMultipartUploadAsync(It.IsAny<AbortMultipartUploadRequest>(), It.IsAny<CancellationToken>()))
      .ThrowsAsync(ErroS3(HttpStatusCode.Forbidden, "AccessDenied"));

    // Act
    var ex = await Assert.ThrowsAsync<InternalServerErrorException>(() => Criar(cliente.Object).AbortUploadAsync("a.mp4", "upload-1", cancellationToken: TestContext.Current.CancellationToken));

    // Assert
    Assert.Contains("Storage.AccessDenied", ex.GetErrorMessages());
  }

  // Testa se o formulário é assinado localmente, com chave, tipo, Cache-Control e tamanho na política
  [Fact]
  public async Task CreateUploadFormAsync_ShouldSignPolicyLocally_WithRealClient()
  {
    // Arrange
    using var cliente = ClienteReal();
    var antes = DateTimeOffset.UtcNow;

    // Act
    var formulario = await Criar(cliente).CreateUploadFormAsync(new UploadFormRequest
    {
      Key = "fotos/a.png",
      ContentType = "image/png",
      MaxSize = 2 * MiB,
      CacheControl = "public, max-age=60",
      Expiration = TimeSpan.FromMinutes(10)
    }, TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal(Uri.UriSchemeHttps, formulario.Url.Scheme);
    Assert.Contains(Bucket, formulario.Url.Host + formulario.Url.AbsolutePath);
    Assert.Equal("fotos/a.png", formulario.Fields["key"]);
    Assert.Equal("image/png", formulario.Fields["Content-Type"]);
    Assert.Equal("public, max-age=60", formulario.Fields["Cache-Control"]);
    Assert.Contains("AKIAEXEMPLO", Campo(formulario, "x-amz-credential"));
    Assert.False(string.IsNullOrEmpty(Campo(formulario, "x-amz-signature")));
    Assert.Equal(2 * MiB, formulario.MaxSize);
    Assert.InRange(formulario.ExpiresAt, antes.AddMinutes(10), DateTimeOffset.UtcNow.AddMinutes(10));

    var condicoes = Politica(formulario).GetProperty("conditions").EnumerateArray().Select(c => c.GetRawText()).ToList();
    Assert.Contains($"{{\"bucket\":\"{Bucket}\"}}", condicoes);
    Assert.Contains("{\"key\":\"fotos/a.png\"}", condicoes);
    Assert.Contains("{\"Content-Type\":\"image/png\"}", condicoes);
    Assert.Contains("{\"Cache-Control\":\"public, max-age=60\"}", condicoes);
    Assert.Contains($"[\"content-length-range\",1,{2 * MiB}]", condicoes);
  }

  // Testa se o limite do formulário respeita o teto de 5 GiB do POST no S3
  [Fact]
  public async Task CreateUploadFormAsync_ShouldClampMaxSize_ToS3PostLimit()
  {
    // Arrange
    using var cliente = ClienteReal();
    var servico = Criar(cliente, o => o.MaxUploadSizeMegabytes = 10 * 1024);

    // Act
    var formulario = await servico.CreateUploadFormAsync(new UploadFormRequest { Key = "a.iso", ContentType = "application/octet-stream" }, TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal(AwsDirectUploadService.MaxFormSize, formulario.MaxSize);
    Assert.False(formulario.Fields.ContainsKey("Cache-Control"));
    var condicoes = Politica(formulario).GetProperty("conditions").EnumerateArray().Select(c => c.GetRawText()).ToList();
    Assert.Contains($"[\"content-length-range\",1,{AwsDirectUploadService.MaxFormSize}]", condicoes);
  }

  // Testa se o formulário segue o endereço e o estilo de caminho de um serviço compatível
  [Fact]
  public async Task CreateUploadFormAsync_ShouldUseCompatibleServiceAddress()
  {
    // Arrange
    using var cliente = new AmazonS3Client(
      new BasicAWSCredentials("minio", "minio123"),
      new AmazonS3Config { ServiceURL = "http://localhost:9000", ForcePathStyle = true, AuthenticationRegion = "us-east-1" });

    // Act
    var formulario = await Criar(cliente).CreateUploadFormAsync(new UploadFormRequest { Key = "a.png", ContentType = "image/png" }, TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("localhost", formulario.Url.Host);
    Assert.Equal(9000, formulario.Url.Port);
    Assert.StartsWith($"/{Bucket}", formulario.Url.AbsolutePath);
  }
}
