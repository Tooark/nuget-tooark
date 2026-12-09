using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Google;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Download;
using Google.Apis.Requests;
using Google.Apis.Upload;
using Google.Cloud.Storage.V1;
using Moq;
using Tooark.Exceptions;
using Tooark.Storage.Enums;
using Tooark.Storage.Gcp;
using Tooark.Storage.Gcp.Options;
using StorageObject = Google.Apis.Storage.v1.Data.Object;

namespace Tooark.Tests.Storage.Gcp;

/// <summary>
/// Testes do serviço de storage sobre o Google Cloud Storage.
/// </summary>
public class GcpStorageServiceTests
{
  // Bucket padrão das opções dos testes
  private const string Bucket = "tooark-testes";

  // Chave de conta de serviço falsa, com chave RSA gerada na hora: a assinatura de URL é local e não usa rede
  internal static string ContaDeServicoFalsa(string email = "testes@tooark-testes.iam.gserviceaccount.com")
  {
    using var rsa = RSA.Create(2048);

    return JsonSerializer.Serialize(new Dictionary<string, string>
    {
      ["type"] = "service_account",
      ["project_id"] = "tooark-testes",
      ["private_key_id"] = "chave-teste",
      ["private_key"] = rsa.ExportPkcs8PrivateKeyPem(),
      ["client_email"] = email,
      ["client_id"] = "123456789",
      ["token_uri"] = "https://oauth2.googleapis.com/token"
    });
  }

  // Assinador de URLs com a conta de serviço falsa
  private static UrlSigner AssinadorFalso() =>
    UrlSigner.FromCredential(CredentialFactory.FromJson<ServiceAccountCredential>(ContaDeServicoFalsa()));

  // Cria o serviço sobre o cliente informado
  private static GcpStorageService Criar(StorageClient cliente, UrlSigner? assinador = null, Action<GcpStorageOptions>? configurar = null)
  {
    var opcoes = new GcpStorageOptions { Bucket = Bucket };
    configurar?.Invoke(opcoes);

    return new(cliente, assinador ?? AssinadorFalso(), Microsoft.Extensions.Options.Options.Create(opcoes));
  }

  // Configura o download falso, que recebe o stream de destino e o token repassados pelo serviço
  private static void Baixar(Mock<StorageClient> cliente, Func<Stream, DownloadObjectOptions, CancellationToken, Task> download) =>
    cliente
      .Setup(c => c.DownloadObjectAsync(Bucket, "a.bin", It.IsAny<Stream>(), It.IsAny<DownloadObjectOptions>(), It.IsAny<CancellationToken>(), It.IsAny<IProgress<IDownloadProgress>>()))
      .Returns<string, string, Stream, DownloadObjectOptions, CancellationToken, IProgress<IDownloadProgress>>(async (_, _, destino, opcoes, token, _) =>
      {
        await download(destino, opcoes, token);
        return new StorageObject();
      });

  // Lê o stream até o fim
  private static async Task<byte[]> LerTudo(Stream stream)
  {
    using var leitor = new MemoryStream();
    await stream.CopyToAsync(leitor, TestContext.Current.CancellationToken);

    return leitor.ToArray();
  }

  // Monta a exceção do Google Cloud Storage com o status e a mensagem informados
  private static GoogleApiException ErroGcs(HttpStatusCode status, string mensagem = "falha") =>
    new("storage", mensagem) { HttpStatusCode = status, Error = new RequestError { Code = (int)status, Message = mensagem } };

  // Testa se o upload envia bucket, chave, tipo, Cache-Control e o tamanho de bloco das opções
  [Fact]
  public async Task UploadAsync_ShouldUploadAndMapObject()
  {
    // Arrange
    var alterado = new DateTimeOffset(2026, 9, 29, 12, 0, 0, TimeSpan.Zero);
    StorageObject? destino = null;
    UploadObjectOptions? opcoes = null;
    var cliente = new Mock<StorageClient>();
    cliente
      .Setup(c => c.UploadObjectAsync(It.IsAny<StorageObject>(), It.IsAny<Stream>(), It.IsAny<UploadObjectOptions>(), It.IsAny<CancellationToken>(), It.IsAny<IProgress<IUploadProgress>>()))
      .Callback<StorageObject, Stream, UploadObjectOptions, CancellationToken, IProgress<IUploadProgress>>((objeto, _, o, _, _) => (destino, opcoes) = (objeto, o))
      .ReturnsAsync(new StorageObject { Size = 3, ContentType = "application/pdf", ETag = "CJ7s9Z8CEAE=", UpdatedDateTimeOffset = alterado });
    using var conteudo = new MemoryStream([1, 2, 3]);
    var servico = Criar(cliente.Object, configurar: o => o.CacheControl = " private, max-age=600 ");

    // Act
    var resultado = await servico.UploadAsync("docs/a.pdf", conteudo, "application/pdf", cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.NotNull(destino);
    Assert.Equal(Bucket, destino.Bucket);
    Assert.Equal("docs/a.pdf", destino.Name);
    Assert.Equal("application/pdf", destino.ContentType);
    Assert.Equal("private, max-age=600", destino.CacheControl);
    Assert.Equal(16 * 1024 * 1024, opcoes!.ChunkSize);
    Assert.Equal(0, opcoes.ChunkSize % UploadObjectOptions.MinimumChunkSize);
    Assert.Equal(Bucket, resultado.Bucket);
    Assert.Equal("docs/a.pdf", resultado.Key);
    Assert.Equal(3, resultado.Size);
    Assert.Equal("application/pdf", resultado.ContentType);
    Assert.Equal("CJ7s9Z8CEAE=", resultado.ETag);
    Assert.Equal(alterado, resultado.LastModified);
  }

  // Testa se o download devolve o conteúdo do início
  [Fact]
  public async Task DownloadAsync_ShouldReturnContentFromStart()
  {
    // Arrange
    var cliente = new Mock<StorageClient>();
    cliente
      .Setup(c => c.DownloadObjectAsync(Bucket, "a.txt", It.IsAny<Stream>(), It.IsAny<DownloadObjectOptions>(), It.IsAny<CancellationToken>(), It.IsAny<IProgress<IDownloadProgress>>()))
      .Callback<string, string, Stream, DownloadObjectOptions, CancellationToken, IProgress<IDownloadProgress>>((_, _, destino, _, _, _) => destino.Write([7, 8, 9]))
      .ReturnsAsync(new StorageObject());

    // Act
    await using var resultado = await Criar(cliente.Object).DownloadAsync("a.txt", cancellationToken: TestContext.Current.CancellationToken);
    using var leitor = new MemoryStream();
    await resultado.CopyToAsync(leitor, TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal([7, 8, 9], leitor.ToArray());
  }

  // Testa se o stream com busca fora do início é enviado inteiro
  [Fact]
  public async Task UploadAsync_ShouldRewindSeekableStream()
  {
    // Arrange
    long? posicao = null;
    var cliente = new Mock<StorageClient>();
    cliente
      .Setup(c => c.UploadObjectAsync(It.IsAny<StorageObject>(), It.IsAny<Stream>(), It.IsAny<UploadObjectOptions>(), It.IsAny<CancellationToken>(), It.IsAny<IProgress<IUploadProgress>>()))
      .Callback<StorageObject, Stream, UploadObjectOptions, CancellationToken, IProgress<IUploadProgress>>((_, stream, _, _, _) => posicao = stream.Position)
      .ReturnsAsync(new StorageObject());
    using var conteudo = new MemoryStream([1, 2, 3]);
    conteudo.Position = 2;

    // Act
    await Criar(cliente.Object).UploadAsync("a.txt", conteudo, cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal(0, posicao);
  }

  // Testa se o upload sem Cache-Control nas opções não envia o cabeçalho, com o bloco configurado
  [Fact]
  public async Task UploadAsync_ShouldUseConfiguredChunk_WithoutCacheControl()
  {
    // Arrange
    StorageObject? destino = null;
    UploadObjectOptions? opcoes = null;
    var cliente = new Mock<StorageClient>();
    cliente
      .Setup(c => c.UploadObjectAsync(It.IsAny<StorageObject>(), It.IsAny<Stream>(), It.IsAny<UploadObjectOptions>(), It.IsAny<CancellationToken>(), It.IsAny<IProgress<IUploadProgress>>()))
      .Callback<StorageObject, Stream, UploadObjectOptions, CancellationToken, IProgress<IUploadProgress>>((objeto, _, o, _, _) => (destino, opcoes) = (objeto, o))
      .ReturnsAsync(new StorageObject());
    using var conteudo = new MemoryStream([1]);

    // Act
    await Criar(cliente.Object, configurar: o => o.UploadPartSizeMegabytes = 5).UploadAsync("a.txt", conteudo, cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.Null(destino!.CacheControl);
    Assert.Equal(5 * 1024 * 1024, opcoes!.ChunkSize);
  }

  // Testa se o stream sai antes do fim do download, sem esperar o objeto inteiro
  [Fact]
  public async Task DownloadAsync_ShouldStream_BeforeDownloadFinishes()
  {
    // Arrange
    var liberar = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    DownloadObjectOptions? opcoesRecebidas = null;
    var cliente = new Mock<StorageClient>();
    Baixar(cliente, async (destino, opcoes, token) =>
    {
      opcoesRecebidas = opcoes;
      await destino.WriteAsync(new byte[] { 1, 2, 3 }, token);
      await liberar.Task.WaitAsync(token);
      await destino.WriteAsync(new byte[] { 4, 5 }, token);
    });

    // Act
    await using var resultado = await Criar(cliente.Object).DownloadAsync("a.bin", cancellationToken: TestContext.Current.CancellationToken);
    var inicio = new byte[3];
    await resultado.ReadExactlyAsync(inicio, TestContext.Current.CancellationToken);
    liberar.SetResult();
    var resto = await LerTudo(resultado);

    // Assert
    Assert.Equal([1, 2, 3], inicio);
    Assert.Equal([4, 5], resto);
    Assert.False(resultado.CanSeek);
    Assert.Equal(256 * 1024, opcoesRecebidas!.ChunkSize);
  }

  // Testa se o objeto vazio devolve um stream vazio
  [Fact]
  public async Task DownloadAsync_ShouldReturnEmptyStream_ForEmptyObject()
  {
    // Arrange
    var cliente = new Mock<StorageClient>();
    Baixar(cliente, (_, _, _) => Task.CompletedTask);

    // Act
    await using var resultado = await Criar(cliente.Object).DownloadAsync("a.bin", cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.Empty(await LerTudo(resultado));
  }

  // Testa se a falha depois do primeiro bloco aparece na leitura, já traduzida
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task DownloadAsync_ShouldSurfaceMidStreamFailure_OnRead(bool integridade)
  {
    // Arrange
    Exception erro = integridade ? new IOException("Incorrect hash") : ErroGcs(HttpStatusCode.ServiceUnavailable, "Backend error.");
    var cliente = new Mock<StorageClient>();
    Baixar(cliente, async (destino, _, token) =>
    {
      await destino.WriteAsync(new byte[] { 1, 2, 3 }, token);
      throw erro;
    });

    // Act
    await using var resultado = await Criar(cliente.Object).DownloadAsync("a.bin", cancellationToken: TestContext.Current.CancellationToken);
    var ex = await Assert.ThrowsAsync<InternalServerErrorException>(() => LerTudo(resultado));

    // Assert
    Assert.Contains("Storage.DownloadFailed", ex.GetErrorMessages());
    Assert.Same(erro, ex.InnerException);
  }

  // Testa se o stream devolvido é só de leitura e sem busca, e se o de destino do download é só de escrita
  [Fact]
  public async Task DownloadAsync_ShouldExposeForwardOnlyStreams()
  {
    // Arrange
    (bool Le, bool Busca, bool Escreve)? destinoVisto = null;
    Exception? falhaDoDestino = null;
    var cliente = new Mock<StorageClient>();
    Baixar(cliente, async (destino, _, token) =>
    {
      destinoVisto = (destino.CanRead, destino.CanSeek, destino.CanWrite);
      falhaDoDestino = Record.Exception(() =>
      {
        Assert.Throws<NotSupportedException>(() => destino.Length);
        Assert.Throws<NotSupportedException>(() => destino.Position);
        Assert.Throws<NotSupportedException>(() => destino.Position = 0);
        Assert.Throws<NotSupportedException>(() => destino.Read(new byte[1], 0, 1));
        Assert.Throws<NotSupportedException>(() => destino.Seek(0, SeekOrigin.Begin));
        Assert.Throws<NotSupportedException>(() => destino.SetLength(0));
      });

      await destino.WriteAsync(new byte[] { 1, 2 }, 0, 2, token);
      destino.Write(new byte[] { 3 }, 0, 1);
      destino.Write([4]);
      destino.Flush();
    });
    var bloco = new byte[1];
    var lidos = new List<byte>();

    // Act
    var resultado = await Criar(cliente.Object).DownloadAsync("a.bin", cancellationToken: TestContext.Current.CancellationToken);
    lidos.Add(resultado.Read(bloco, 0, 1) == 1 ? bloco[0] : (byte)0);
    lidos.Add(resultado.Read(bloco.AsSpan()) == 1 ? bloco[0] : (byte)0);
    lidos.Add(await resultado.ReadAsync(bloco, 0, 1, TestContext.Current.CancellationToken) == 1 ? bloco[0] : (byte)0);
    lidos.Add(await resultado.ReadAsync(bloco.AsMemory(), TestContext.Current.CancellationToken) == 1 ? bloco[0] : (byte)0);
    var fim = await resultado.ReadAsync(bloco.AsMemory(), TestContext.Current.CancellationToken);
    resultado.Flush();

    // Assert
    Assert.Equal([1, 2, 3, 4], lidos);
    Assert.Equal(0, fim);
    Assert.Equal((false, false, true), destinoVisto);
    Assert.Null(falhaDoDestino);
    Assert.True(resultado.CanRead);
    Assert.False(resultado.CanSeek);
    Assert.False(resultado.CanWrite);
    Assert.Throws<NotSupportedException>(() => resultado.Length);
    Assert.Throws<NotSupportedException>(() => resultado.Position);
    Assert.Throws<NotSupportedException>(() => resultado.Position = 0);
    Assert.Throws<NotSupportedException>(() => resultado.Seek(0, SeekOrigin.Begin));
    Assert.Throws<NotSupportedException>(() => resultado.SetLength(0));
    Assert.Throws<NotSupportedException>(() => resultado.Write([1], 0, 1));

    // Fechar sem await também encerra a leitura
    resultado.Dispose();
    Assert.False(resultado.CanRead);
  }

  // Testa se fechar o stream sem ler cancela o download em andamento
  [Fact]
  public async Task DownloadAsync_ShouldCancelDownload_WhenStreamIsDisposedEarly()
  {
    // Arrange
    var cancelado = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var cliente = new Mock<StorageClient>();
    Baixar(cliente, async (destino, _, token) =>
    {
      // Sem using: o cancelamento chama os callbacks do último para o primeiro, e o do pipe faz este download terminar;
      // um registro desfeito no fim do download podia sair antes da vez dele, e o aviso nunca chegava
      token.Register(() => cancelado.TrySetResult());
      var bloco = new byte[64 * 1024];

      // Escreve até alguém parar o download: com o pipe cheio e ninguém lendo, a escrita espera
      while (true)
      {
        await destino.WriteAsync(bloco, token);
      }
    });

    // Act
    var resultado = await Criar(cliente.Object).DownloadAsync("a.bin", cancellationToken: TestContext.Current.CancellationToken);
    await resultado.DisposeAsync();

    // Assert
    await cancelado.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    Assert.False(resultado.CanRead);
  }

  // Testa se o cancelamento de quem chamou vale enquanto o primeiro bloco não chega
  [Fact]
  public async Task DownloadAsync_ShouldPropagateCancellation_BeforeFirstByte()
  {
    // Arrange
    using var cancelamento = new CancellationTokenSource();
    var cliente = new Mock<StorageClient>();
    Baixar(cliente, (_, _, token) => Task.Delay(Timeout.Infinite, token));

    // Act
    var download = Criar(cliente.Object).DownloadAsync("a.bin", cancellationToken: cancelamento.Token);
    await cancelamento.CancelAsync();

    // Assert
    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => download);
  }

  // Testa se as falhas do Google Cloud Storage viram as exceções do Tooark
  [Theory]
  [InlineData(HttpStatusCode.NotFound, "No such object: tooark-testes/a.txt", typeof(NotFoundException), "Storage.ObjectNotFound")]
  [InlineData(HttpStatusCode.NotFound, "The specified bucket does not exist.", typeof(InternalServerErrorException), "Storage.BucketNotFound")]
  [InlineData(HttpStatusCode.Forbidden, "Access denied.", typeof(InternalServerErrorException), "Storage.AccessDenied")]
  [InlineData(HttpStatusCode.Unauthorized, "Invalid credentials.", typeof(InternalServerErrorException), "Storage.AccessDenied")]
  [InlineData(HttpStatusCode.ServiceUnavailable, "Backend error.", typeof(InternalServerErrorException), "Storage.OperationFailed")]
  public async Task DownloadAsync_ShouldMapGcsErrors(HttpStatusCode status, string mensagem, Type tipo, string chave)
  {
    // Arrange
    var erro = ErroGcs(status, mensagem);
    var cliente = new Mock<StorageClient>();
    cliente
      .Setup(c => c.DownloadObjectAsync(Bucket, "a.txt", It.IsAny<Stream>(), It.IsAny<DownloadObjectOptions>(), It.IsAny<CancellationToken>(), It.IsAny<IProgress<IDownloadProgress>>()))
      .ThrowsAsync(erro);

    // Act
    var ex = (TooarkException)await Assert.ThrowsAsync(tipo, () => Criar(cliente.Object).DownloadAsync("a.txt", cancellationToken: TestContext.Current.CancellationToken));

    // Assert
    Assert.Contains(chave, ex.GetErrorMessages());
    Assert.Same(erro, ex.InnerException);
  }

  // Testa se os dados do objeto são lidos sem baixar o conteúdo
  [Fact]
  public async Task GetInfoAsync_ShouldMapObject()
  {
    // Arrange
    var cliente = new Mock<StorageClient>();
    cliente
      .Setup(c => c.GetObjectAsync(Bucket, "a.png", It.IsAny<GetObjectOptions>(), It.IsAny<CancellationToken>()))
      .ReturnsAsync(new StorageObject { Size = 2048, ContentType = "image/png" });

    // Act
    var resultado = await Criar(cliente.Object).GetInfoAsync("a.png", cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.NotNull(resultado);
    Assert.Equal(2048, resultado.Size);
    Assert.Equal("image/png", resultado.ContentType);
  }

  // Testa se o objeto inexistente devolve nulo nos dados e falso na existência
  [Fact]
  public async Task GetInfoAsync_ShouldReturnNull_WhenObjectIsMissing()
  {
    // Arrange
    var cliente = new Mock<StorageClient>();
    cliente
      .Setup(c => c.GetObjectAsync(Bucket, "a.txt", It.IsAny<GetObjectOptions>(), It.IsAny<CancellationToken>()))
      .ThrowsAsync(ErroGcs(HttpStatusCode.NotFound, "No such object: tooark-testes/a.txt"));
    var servico = Criar(cliente.Object);

    // Act & Assert
    Assert.Null(await servico.GetInfoAsync("a.txt", cancellationToken: TestContext.Current.CancellationToken));
    Assert.False(await servico.ExistsAsync("a.txt", cancellationToken: TestContext.Current.CancellationToken));
  }

  // Testa se o bucket inexistente não é tratado como objeto inexistente
  [Fact]
  public async Task GetInfoAsync_ShouldThrow_WhenBucketIsMissing()
  {
    // Arrange
    var cliente = new Mock<StorageClient>();
    cliente
      .Setup(c => c.GetObjectAsync(Bucket, "a.txt", It.IsAny<GetObjectOptions>(), It.IsAny<CancellationToken>()))
      .ThrowsAsync(ErroGcs(HttpStatusCode.NotFound, "The specified bucket does not exist."));

    // Act
    var ex = await Assert.ThrowsAsync<InternalServerErrorException>(() => Criar(cliente.Object).GetInfoAsync("a.txt", cancellationToken: TestContext.Current.CancellationToken));

    // Assert
    Assert.Contains("Storage.BucketNotFound", ex.GetErrorMessages());
  }

  // Testa se a exclusão devolve verdadeiro quando exclui e falso quando o objeto não existia
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task DeleteAsync_ShouldReportWhetherObjectExisted(bool existia)
  {
    // Arrange
    var cliente = new Mock<StorageClient>();
    var exclusao = cliente.Setup(c => c.DeleteObjectAsync(Bucket, "a.txt", It.IsAny<DeleteObjectOptions>(), It.IsAny<CancellationToken>()));

    if (existia)
    {
      exclusao.Returns(Task.CompletedTask);
    }
    else
    {
      exclusao.ThrowsAsync(ErroGcs(HttpStatusCode.NotFound, "No such object: tooark-testes/a.txt"));
    }

    // Act
    var resultado = await Criar(cliente.Object).DeleteAsync("a.txt", cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal(existia, resultado);
  }

  // Testa se a URL assinada V4 é calculada localmente, com a validade pedida
  [Theory]
  [InlineData(ESignedUrlAccess.Read)]
  [InlineData(ESignedUrlAccess.Write)]
  public async Task GetSignedUrlAsync_ShouldSignLocallyWithV4(ESignedUrlAccess acesso)
  {
    // Arrange
    var servico = Criar(new Mock<StorageClient>().Object);

    // Act
    var url = await servico.GetSignedUrlAsync("pasta/a.txt", TimeSpan.FromMinutes(5), acesso, cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("storage.googleapis.com", url.Host);
    Assert.Equal($"/{Bucket}/pasta/a.txt", url.AbsolutePath);
    Assert.Contains("X-Goog-Algorithm=GOOG4-RSA-SHA256", url.Query);
    Assert.Contains("X-Goog-Expires=300", url.Query);
    Assert.Contains("X-Goog-Signature=", url.Query);
  }

  // Testa se leitura e escrita geram assinaturas diferentes, porque o verbo entra na assinatura
  [Fact]
  public async Task GetSignedUrlAsync_ShouldSignVerb()
  {
    // Arrange
    var servico = Criar(new Mock<StorageClient>().Object);

    // Act
    var leitura = await servico.GetSignedUrlAsync("a.txt", TimeSpan.FromMinutes(5), ESignedUrlAccess.Read, cancellationToken: TestContext.Current.CancellationToken);
    var escrita = await servico.GetSignedUrlAsync("a.txt", TimeSpan.FromMinutes(5), ESignedUrlAccess.Write, cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.NotEqual(leitura, escrita);
  }

  // Assinador que pede a assinatura ao IAM e recebe a recusa informada
  private sealed class AssinadorRecusado(HttpStatusCode status) : UrlSigner.IBlobSigner
  {
    public string Id => "conta@projeto.iam.gserviceaccount.com";

    public string Algorithm => "GOOG4-RSA-SHA256";

    public string CreateSignature(byte[] data, UrlSigner.BlobSignerParameters parameters) => throw ErroGcs(status, "signBlob");

    public Task<string> CreateSignatureAsync(byte[] data, UrlSigner.BlobSignerParameters parameters, CancellationToken cancellationToken) =>
      Task.FromException<string>(ErroGcs(status, "signBlob"));
  }

  // Testa se a recusa do IAM ao assinar (sem o Service Account Token Creator, ou com a API desligada) sai como falha
  // da assinatura, e não como falta de acesso ao bucket; uma falha do serviço continua sendo falha da operação
  [Theory]
  [InlineData(HttpStatusCode.Forbidden, "Storage.SigningNotSupported")]
  [InlineData(HttpStatusCode.NotFound, "Storage.SigningNotSupported")]
  [InlineData(HttpStatusCode.InternalServerError, "Storage.OperationFailed")]
  public async Task GetSignedUrlAsync_ShouldThrowSigningError_WhenIamRefusesTheSignature(HttpStatusCode status, string mensagem)
  {
    // Arrange
    var assinador = new Lazy<UrlSigner>(() => UrlSigner.FromBlobSigner(new AssinadorRecusado(status)));
    var servico = new GcpStorageService(new Mock<StorageClient>().Object, assinador, Microsoft.Extensions.Options.Options.Create(new GcpStorageOptions { Bucket = Bucket }));

    // Act
    var ex = await Assert.ThrowsAsync<InternalServerErrorException>(() => servico.GetSignedUrlAsync("a.txt", cancellationToken: TestContext.Current.CancellationToken));

    // Assert
    Assert.Equal(mensagem, ex.Message);
  }

  // Testa se a credencial que não assina vira erro de configuração só na URL assinada
  [Fact]
  public async Task GetSignedUrlAsync_ShouldThrow_WhenCredentialCannotSign()
  {
    // Arrange
    var cliente = new Mock<StorageClient>();
    cliente
      .Setup(c => c.GetObjectAsync(Bucket, "a.txt", It.IsAny<GetObjectOptions>(), It.IsAny<CancellationToken>()))
      .ReturnsAsync(new StorageObject());
    var assinador = new Lazy<UrlSigner>(() => throw new InvalidOperationException("credencial de usuário não assina"));
    var servico = new GcpStorageService(cliente.Object, assinador, Microsoft.Extensions.Options.Options.Create(new GcpStorageOptions { Bucket = Bucket }));

    // Act
    var existe = await servico.ExistsAsync("a.txt", cancellationToken: TestContext.Current.CancellationToken);
    var ex = await Assert.ThrowsAsync<InternalServerErrorException>(() => servico.GetSignedUrlAsync("a.txt", cancellationToken: TestContext.Current.CancellationToken));

    // Assert
    Assert.True(existe);
    Assert.Contains("Storage.SigningNotSupported", ex.GetErrorMessages());
  }
}
