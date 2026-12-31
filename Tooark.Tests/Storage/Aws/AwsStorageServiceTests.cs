using System.Net;
using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Moq;
using Tooark.Exceptions;
using Tooark.Storage.Aws;
using Tooark.Storage.Aws.Options;
using Tooark.Storage.Enums;
using NotFoundException = Tooark.Exceptions.NotFoundException;

namespace Tooark.Tests.Storage.Aws;

/// <summary>
/// Testes do serviço de storage sobre o Amazon S3.
/// </summary>
public class AwsStorageServiceTests
{
  // Bucket padrão das opções dos testes
  private const string Bucket = "tooark-testes";

  // Um MiB em bytes
  private const int MiB = 1024 * 1024;

  // Cria o serviço sobre o cliente informado
  private static AwsStorageService Criar(IAmazonS3 cliente, Action<AwsStorageOptions>? configurar = null)
  {
    var opcoes = new AwsStorageOptions { Bucket = Bucket };
    configurar?.Invoke(opcoes);

    return new(cliente, Microsoft.Extensions.Options.Options.Create(opcoes));
  }

  // Stream sem busca que registra se foi fechado, como o corpo de uma requisição repassado direto
  internal sealed class StreamSemBusca(byte[] conteudo) : Stream
  {
    private readonly MemoryStream _interno = new(conteudo);

    public bool Fechado { get; private set; }

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override int Read(byte[] buffer, int offset, int count) => _interno.Read(buffer, offset, count);
    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
      Fechado = true;
      base.Dispose(disposing);
    }
  }

  // Cliente falso que aceita o multipart do SDK e registra as partes recebidas
  private static Mock<IAmazonS3> ClienteMultipart(List<UploadPartRequest> partes, Action<InitiateMultipartUploadRequest>? iniciado = null)
  {
    var cliente = new Mock<IAmazonS3>();
    cliente.Setup(c => c.Config).Returns(new AmazonS3Config());
    cliente
      .Setup(c => c.InitiateMultipartUploadAsync(It.IsAny<InitiateMultipartUploadRequest>(), It.IsAny<CancellationToken>()))
      .Callback<InitiateMultipartUploadRequest, CancellationToken>((request, _) => iniciado?.Invoke(request))
      .ReturnsAsync(new InitiateMultipartUploadResponse { UploadId = "upload-1" });
    cliente
      .Setup(c => c.UploadPartAsync(It.IsAny<UploadPartRequest>(), It.IsAny<CancellationToken>()))
      .ReturnsAsync((UploadPartRequest request, CancellationToken _) =>
      {
        // O SDK lê o stream da parte ao enviar; aqui o tamanho declarado basta
        partes.Add(request);
        return new UploadPartResponse { PartNumber = request.PartNumber, ETag = $"\"etag-{request.PartNumber}\"" };
      });
    cliente
      .Setup(c => c.CompleteMultipartUploadAsync(It.IsAny<CompleteMultipartUploadRequest>(), It.IsAny<CancellationToken>()))
      .ReturnsAsync(new CompleteMultipartUploadResponse { ETag = "\"etag-final-3\"" });
    cliente
      .Setup(c => c.AbortMultipartUploadAsync(It.IsAny<AbortMultipartUploadRequest>(), It.IsAny<CancellationToken>()))
      .ReturnsAsync(new AbortMultipartUploadResponse());

    return cliente;
  }

  // Monta a exceção do S3 com o status e o código informados
  private static AmazonS3Exception ErroS3(HttpStatusCode status, string codigo = "") =>
    new("falha") { StatusCode = status, ErrorCode = codigo };

  // Testa se o upload envia bucket, chave e tipo, sem fechar o stream de quem chamou
  [Fact]
  public async Task UploadAsync_ShouldSendRequest_AndReturnObject()
  {
    // Arrange
    PutObjectRequest? enviado = null;
    var cliente = new Mock<IAmazonS3>();
    // O envio em partes do SDK lê a configuração do cliente, sempre presente num cliente real
    cliente.Setup(c => c.Config).Returns(new AmazonS3Config());
    cliente
      .Setup(c => c.PutObjectAsync(It.IsAny<PutObjectRequest>(), It.IsAny<CancellationToken>()))
      .Callback<PutObjectRequest, CancellationToken>((request, _) => enviado = request)
      .ReturnsAsync(new PutObjectResponse { ETag = "\"etag-1\"" });
    using var conteudo = new MemoryStream([1, 2, 3]);

    // Act
    var resultado = await Criar(cliente.Object).UploadAsync("docs/a.pdf", conteudo, "application/pdf", cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.NotNull(enviado);
    Assert.Equal(Bucket, enviado.BucketName);
    Assert.Equal("docs/a.pdf", enviado.Key);
    Assert.Equal("application/pdf", enviado.ContentType);
    Assert.False(enviado.AutoCloseStream);
    Assert.Same(conteudo, enviado.InputStream);
    Assert.Equal(Bucket, resultado.Bucket);
    Assert.Equal("docs/a.pdf", resultado.Key);
    Assert.Equal(3, resultado.Size);
    Assert.Equal("etag-1", resultado.ETag);
  }

  // Testa se o conteúdo maior que a parte sai em multipart, com o tamanho de parte e o Cache-Control das opções
  [Fact]
  public async Task UploadAsync_ShouldUseMultipart_WhenContentIsLargerThanPartSize()
  {
    // Arrange
    var partes = new List<UploadPartRequest>();
    InitiateMultipartUploadRequest? inicio = null;
    var cliente = ClienteMultipart(partes, request => inicio = request);
    var servico = Criar(cliente.Object, o =>
    {
      o.UploadPartSizeMegabytes = 5;
      o.CacheControl = "private, max-age=600";
    });
    using var conteudo = new MemoryStream(new byte[(11 * MiB) + 7]);

    // Act
    var resultado = await servico.UploadAsync("videos/a.mp4", conteudo, "video/mp4", cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.NotNull(inicio);
    Assert.Equal("video/mp4", inicio.ContentType);
    Assert.Equal("private, max-age=600", inicio.Headers.CacheControl);
    Assert.Equal([5L * MiB, 5L * MiB, MiB + 7], partes.OrderBy(p => p.PartNumber).Select(p => p.PartSize!.Value));
    cliente.Verify(c => c.PutObjectAsync(It.IsAny<PutObjectRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    Assert.Equal((11 * MiB) + 7, resultado.Size);
    Assert.Equal("etag-final-3", resultado.ETag);
    Assert.True(conteudo.CanRead);
  }

  // Testa se o stream com busca fora do início é enviado inteiro, e não só do ponto atual em diante
  [Theory]
  [InlineData(3)]
  [InlineData(11)]
  public async Task UploadAsync_ShouldSendWholeStream_WhenPositionIsNotAtStart(int megabytesLidos)
  {
    // Arrange
    var partes = new List<UploadPartRequest>();
    var cliente = ClienteMultipart(partes);
    var servico = Criar(cliente.Object, o => o.UploadPartSizeMegabytes = 5);
    using var conteudo = new MemoryStream(new byte[(11 * MiB) + 7]);
    conteudo.Position = Math.Min(megabytesLidos * (long)MiB, conteudo.Length);

    // Act
    var resultado = await servico.UploadAsync("videos/a.mp4", conteudo, "video/mp4", cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal((11 * MiB) + 7, partes.Sum(p => p.PartSize!.Value));
    Assert.Equal((11 * MiB) + 7, resultado.Size);
  }

  // Testa se o stream pequeno já lido até o fim também é enviado inteiro, numa requisição só
  [Fact]
  public async Task UploadAsync_ShouldRewindSmallStream_BeforeSingleRequest()
  {
    // Arrange
    long? posicao = null;
    var cliente = new Mock<IAmazonS3>();
    cliente.Setup(c => c.Config).Returns(new AmazonS3Config());
    cliente
      .Setup(c => c.PutObjectAsync(It.IsAny<PutObjectRequest>(), It.IsAny<CancellationToken>()))
      .Callback<PutObjectRequest, CancellationToken>((request, _) => posicao = request.InputStream.Position)
      .ReturnsAsync(new PutObjectResponse());
    using var conteudo = new MemoryStream([1, 2, 3]);
    conteudo.Position = 3;

    // Act
    await Criar(cliente.Object).UploadAsync("a.txt", conteudo, cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal(0, posicao);
  }

  // Testa se o stream sem busca sai em multipart e continua aberto, como o contrato promete
  [Fact]
  public async Task UploadAsync_ShouldUploadNonSeekableStream_WithoutClosingIt()
  {
    // Arrange
    var partes = new List<UploadPartRequest>();
    var cliente = ClienteMultipart(partes);
    var servico = Criar(cliente.Object, o => o.UploadPartSizeMegabytes = 5);
    using var conteudo = new StreamSemBusca(new byte[(5 * MiB) + (MiB / 2)]);

    // Act
    var resultado = await servico.UploadAsync("logs/a.gz", conteudo, "application/gzip", cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.False(conteudo.Fechado);
    Assert.Equal((5 * MiB) + (MiB / 2), partes.Sum(p => p.PartSize!.Value));
    Assert.All(partes.SkipLast(1), parte => Assert.True(parte.PartSize >= 5 * MiB));
    cliente.Verify(c => c.CompleteMultipartUploadAsync(It.Is<CompleteMultipartUploadRequest>(r => r.UploadId == "upload-1"), It.IsAny<CancellationToken>()), Times.Once);
    Assert.Null(resultado.Size);
  }

  // Testa se o conteúdo pequeno sai numa requisição só, com o Cache-Control das opções
  [Fact]
  public async Task UploadAsync_ShouldSendCacheControl_InSingleRequest()
  {
    // Arrange
    PutObjectRequest? enviado = null;
    var cliente = new Mock<IAmazonS3>();
    cliente.Setup(c => c.Config).Returns(new AmazonS3Config());
    cliente
      .Setup(c => c.PutObjectAsync(It.IsAny<PutObjectRequest>(), It.IsAny<CancellationToken>()))
      .Callback<PutObjectRequest, CancellationToken>((request, _) => enviado = request)
      .ReturnsAsync(new PutObjectResponse { ETag = "\"etag-1\"" });
    using var conteudo = new MemoryStream([1, 2, 3]);

    // Act
    await Criar(cliente.Object, o => o.CacheControl = " public, max-age=60 ").UploadAsync("a.txt", conteudo, cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.NotNull(enviado);
    Assert.Equal("public, max-age=60", enviado.Headers.CacheControl);
    cliente.Verify(c => c.InitiateMultipartUploadAsync(It.IsAny<InitiateMultipartUploadRequest>(), It.IsAny<CancellationToken>()), Times.Never);
  }

  // Testa se a falha do multipart vira exceção do Tooark
  [Fact]
  public async Task UploadAsync_ShouldMapS3Errors_FromMultipart()
  {
    // Arrange
    var cliente = new Mock<IAmazonS3>();
    cliente.Setup(c => c.Config).Returns(new AmazonS3Config());
    cliente
      .Setup(c => c.InitiateMultipartUploadAsync(It.IsAny<InitiateMultipartUploadRequest>(), It.IsAny<CancellationToken>()))
      .ThrowsAsync(ErroS3(HttpStatusCode.Forbidden, "AccessDenied"));
    using var conteudo = new StreamSemBusca([1, 2, 3]);

    // Act
    var ex = await Assert.ThrowsAsync<InternalServerErrorException>(() => Criar(cliente.Object).UploadAsync("a.txt", conteudo, cancellationToken: TestContext.Current.CancellationToken));

    // Assert
    Assert.Contains("Storage.AccessDenied", ex.GetErrorMessages());
  }

  // Testa se o download devolve o stream da resposta
  [Fact]
  public async Task DownloadAsync_ShouldReturnResponseStream()
  {
    // Arrange
    var conteudo = new MemoryStream([9]);
    var cliente = new Mock<IAmazonS3>();
    cliente
      .Setup(c => c.GetObjectAsync(Bucket, "a.txt", It.IsAny<CancellationToken>()))
      .ReturnsAsync(new GetObjectResponse { ResponseStream = conteudo });

    // Act
    var resultado = await Criar(cliente.Object).DownloadAsync("a.txt", cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.Same(conteudo, resultado);
  }

  // Testa se as falhas do S3 viram as exceções do Tooark
  [Theory]
  [InlineData(HttpStatusCode.NotFound, "NoSuchKey", typeof(NotFoundException), "Storage.ObjectNotFound")]
  [InlineData(HttpStatusCode.NotFound, "NoSuchBucket", typeof(InternalServerErrorException), "Storage.BucketNotFound")]
  [InlineData(HttpStatusCode.Forbidden, "AccessDenied", typeof(InternalServerErrorException), "Storage.AccessDenied")]
  [InlineData(HttpStatusCode.InternalServerError, "InternalError", typeof(InternalServerErrorException), "Storage.OperationFailed")]
  public async Task DownloadAsync_ShouldMapS3Errors(HttpStatusCode status, string codigo, Type tipo, string chave)
  {
    // Arrange
    var erro = ErroS3(status, codigo);
    var cliente = new Mock<IAmazonS3>();
    cliente.Setup(c => c.GetObjectAsync(Bucket, "a.txt", It.IsAny<CancellationToken>())).ThrowsAsync(erro);

    // Act
    var ex = (TooarkException)await Assert.ThrowsAsync(tipo, () => Criar(cliente.Object).DownloadAsync("a.txt", cancellationToken: TestContext.Current.CancellationToken));

    // Assert
    Assert.Contains(chave, ex.GetErrorMessages());
    Assert.Same(erro, ex.InnerException);
  }

  // Testa se a falha do lado do cliente do SDK também vira exceção do Tooark
  [Fact]
  public async Task DownloadAsync_ShouldMapClientErrors()
  {
    // Arrange
    var cliente = new Mock<IAmazonS3>();
    cliente
      .Setup(c => c.GetObjectAsync(Bucket, "a.txt", It.IsAny<CancellationToken>()))
      .ThrowsAsync(new AmazonClientException("sem credenciais"));

    // Act
    var ex = await Assert.ThrowsAsync<InternalServerErrorException>(() => Criar(cliente.Object).DownloadAsync("a.txt", cancellationToken: TestContext.Current.CancellationToken));

    // Assert
    Assert.Contains("Storage.OperationFailed", ex.GetErrorMessages());
  }

  // Testa se o cancelamento não é trocado por exceção do Tooark
  [Fact]
  public async Task DownloadAsync_ShouldPropagateCancellation()
  {
    // Arrange
    var cliente = new Mock<IAmazonS3>();
    cliente
      .Setup(c => c.GetObjectAsync(Bucket, "a.txt", It.IsAny<CancellationToken>()))
      .ThrowsAsync(new OperationCanceledException());

    // Act & Assert
    await Assert.ThrowsAsync<OperationCanceledException>(() => Criar(cliente.Object).DownloadAsync("a.txt", cancellationToken: TestContext.Current.CancellationToken));
  }

  // Testa se os metadados viram os dados do objeto
  [Fact]
  public async Task GetInfoAsync_ShouldMapMetadata()
  {
    // Arrange
    var alterado = new DateTime(2026, 9, 29, 12, 0, 0, DateTimeKind.Utc);
    var resposta = new GetObjectMetadataResponse { ETag = "\"etag-2\"", LastModified = alterado };
    resposta.Headers.ContentLength = 2048;
    resposta.Headers.ContentType = "image/png";
    var cliente = new Mock<IAmazonS3>();
    cliente.Setup(c => c.GetObjectMetadataAsync(Bucket, "a.png", It.IsAny<CancellationToken>())).ReturnsAsync(resposta);

    // Act
    var resultado = await Criar(cliente.Object).GetInfoAsync("a.png", cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.NotNull(resultado);
    Assert.Equal(2048, resultado.Size);
    Assert.Equal("image/png", resultado.ContentType);
    Assert.Equal("etag-2", resultado.ETag);
    Assert.Equal(new DateTimeOffset(alterado), resultado.LastModified);
  }

  // Testa se o objeto inexistente devolve nulo nos metadados e falso na existência
  [Fact]
  public async Task GetInfoAsync_ShouldReturnNull_WhenObjectIsMissing()
  {
    // Arrange
    var cliente = new Mock<IAmazonS3>();
    cliente
      .Setup(c => c.GetObjectMetadataAsync(Bucket, "a.txt", It.IsAny<CancellationToken>()))
      .ThrowsAsync(ErroS3(HttpStatusCode.NotFound, "NotFound"));
    var servico = Criar(cliente.Object);

    // Act & Assert
    Assert.Null(await servico.GetInfoAsync("a.txt", cancellationToken: TestContext.Current.CancellationToken));
    Assert.False(await servico.ExistsAsync("a.txt", cancellationToken: TestContext.Current.CancellationToken));
  }

  // Testa se o objeto inexistente devolve nulo também com a exceção própria do 404 do HeadObject (AWSSDK.S3 4.1.4)
  [Fact]
  public async Task GetInfoAsync_ShouldReturnNull_WhenSdkThrowsNotFoundException()
  {
    // Arrange
    var cliente = new Mock<IAmazonS3>();
    cliente
      .Setup(c => c.GetObjectMetadataAsync(Bucket, "a.txt", It.IsAny<CancellationToken>()))
      .ThrowsAsync(new Amazon.S3.Model.NotFoundException("Not Found") { StatusCode = HttpStatusCode.NotFound, ErrorCode = "NotFound" });
    var servico = Criar(cliente.Object);

    // Act & Assert
    Assert.Null(await servico.GetInfoAsync("a.txt", cancellationToken: TestContext.Current.CancellationToken));
    Assert.False(await servico.ExistsAsync("a.txt", cancellationToken: TestContext.Current.CancellationToken));
  }

  // Testa se a exclusão de objeto existente o exclui e devolve verdadeiro
  [Fact]
  public async Task DeleteAsync_ShouldDelete_WhenObjectExists()
  {
    // Arrange
    var cliente = new Mock<IAmazonS3>();
    cliente
      .Setup(c => c.GetObjectMetadataAsync(Bucket, "a.txt", It.IsAny<CancellationToken>()))
      .ReturnsAsync(new GetObjectMetadataResponse());
    cliente
      .Setup(c => c.DeleteObjectAsync(Bucket, "a.txt", It.IsAny<CancellationToken>()))
      .ReturnsAsync(new DeleteObjectResponse());

    // Act
    var resultado = await Criar(cliente.Object).DeleteAsync("a.txt", cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.True(resultado);
    cliente.Verify(c => c.DeleteObjectAsync(Bucket, "a.txt", It.IsAny<CancellationToken>()), Times.Once);
  }

  // Testa se a exclusão de objeto inexistente devolve falso sem chamar a exclusão
  [Fact]
  public async Task DeleteAsync_ShouldReturnFalse_WhenObjectIsMissing()
  {
    // Arrange
    var cliente = new Mock<IAmazonS3>();
    cliente
      .Setup(c => c.GetObjectMetadataAsync(Bucket, "a.txt", It.IsAny<CancellationToken>()))
      .ThrowsAsync(ErroS3(HttpStatusCode.NotFound));

    // Act
    var resultado = await Criar(cliente.Object).DeleteAsync("a.txt", cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.False(resultado);
    cliente.Verify(c => c.DeleteObjectAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
  }

  // Testa se a URL assinada pede o verbo e a validade corretos
  [Theory]
  [InlineData(ESignedUrlAccess.Read, "GET")]
  [InlineData(ESignedUrlAccess.Write, "PUT")]
  public async Task GetSignedUrlAsync_ShouldRequestVerbAndExpiration(ESignedUrlAccess acesso, string verbo)
  {
    // Arrange
    GetPreSignedUrlRequest? pedido = null;
    var cliente = new Mock<IAmazonS3>();
    cliente
      .Setup(c => c.GetPreSignedURLAsync(It.IsAny<GetPreSignedUrlRequest>()))
      .Callback<GetPreSignedUrlRequest>(request => pedido = request)
      .ReturnsAsync("https://tooark-testes.s3.amazonaws.com/a.txt?X-Amz-Signature=x");
    var antes = DateTime.UtcNow;

    // Act
    var url = await Criar(cliente.Object).GetSignedUrlAsync("a.txt", TimeSpan.FromMinutes(10), acesso, cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.NotNull(pedido);
    Assert.Equal(verbo, pedido.Verb.ToString());
    Assert.Equal(Bucket, pedido.BucketName);
    Assert.Equal("a.txt", pedido.Key);
    Assert.InRange(pedido.Expires!.Value, antes.AddMinutes(10), DateTime.UtcNow.AddMinutes(10));
    Assert.Equal("tooark-testes.s3.amazonaws.com", url.Host);
  }

  // Testa se a URL assinada é calculada localmente, com credencial fixa e sem acesso à rede
  [Fact]
  public async Task GetSignedUrlAsync_ShouldSignLocally_WithRealClient()
  {
    // Arrange
    using var cliente = new AmazonS3Client(new BasicAWSCredentials("AKIAEXEMPLO", "segredo"), RegionEndpoint.SAEast1);
    var relogio = System.Diagnostics.Stopwatch.StartNew();

    // Act
    var url = await Criar(cliente).GetSignedUrlAsync("pasta/a b.txt", TimeSpan.FromMinutes(5), cancellationToken: TestContext.Current.CancellationToken);
    var decorrido = (int)Math.Ceiling(relogio.Elapsed.TotalSeconds);

    // Assert
    Assert.Equal(Uri.UriSchemeHttps, url.Scheme);
    Assert.Contains(Bucket, url.Host + url.AbsolutePath);
    // O SDK conta os segundos restantes no momento da assinatura: desconta o que a própria chamada demorou, mais um
    // segundo do arredondamento dele
    var validade = int.Parse(System.Web.HttpUtility.ParseQueryString(url.Query)["X-Amz-Expires"]!, System.Globalization.CultureInfo.InvariantCulture);
    Assert.InRange(validade, 300 - decorrido - 1, 300);
    Assert.Contains("X-Amz-Signature=", url.Query);
    Assert.Contains("AKIAEXEMPLO", url.Query);
  }
}
