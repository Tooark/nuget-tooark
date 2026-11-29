using Tooark.Exceptions;
using Tooark.Storage;
using Tooark.Storage.Dtos;
using Tooark.Storage.Enums;
using Tooark.Storage.Options;

namespace Tooark.Tests.Storage;

/// <summary>
/// Testes da validação comum aos provedores de upload direto.
/// </summary>
public class DirectUploadServiceBaseTests
{
  // Provedor em memória que registra o que chegou do serviço base
  private sealed class ProvedorFalso(StorageOptions options) : DirectUploadServiceBase(options)
  {
    public string? Bucket { get; private set; }
    public string? Chave { get; private set; }
    public long? Tamanho { get; private set; }
    public string? Tipo { get; private set; }
    public string? CacheControl { get; private set; }
    public string? Origem { get; private set; }
    public TimeSpan? Validade { get; private set; }
    public string? UploadId { get; private set; }
    public IReadOnlyList<UploadedPartDto>? Partes { get; private set; }
    public bool Chamado { get; private set; }

    public long TamanhoDaParte => UploadPartSizeBytes;

    public static string? Normalizar(string? etag) => NormalizeETag(etag);

    protected override Task<DirectUploadSessionDto> StartUploadCoreAsync(string bucket, string key, long size, string contentType, string? cacheControl, string? origin, TimeSpan expiration, CancellationToken cancellationToken)
    {
      (Bucket, Chave, Tamanho, Tipo, CacheControl, Origem, Validade, Chamado) = (bucket, key, size, contentType, cacheControl, origin, expiration, true);

      return Task.FromResult(new DirectUploadSessionDto
      {
        Bucket = bucket,
        Key = key,
        Mode = EDirectUploadMode.Parts,
        UploadId = "upload-1",
        Size = size,
        ContentType = contentType,
        PartSize = size,
        ExpiresAt = DateTimeOffset.UtcNow.Add(expiration)
      });
    }

    protected override Task<StorageObjectDto> CompleteUploadCoreAsync(string bucket, string key, string uploadId, long size, IReadOnlyList<UploadedPartDto> parts, CancellationToken cancellationToken)
    {
      (Bucket, Chave, UploadId, Tamanho, Partes, Chamado) = (bucket, key, uploadId, size, parts, true);

      return Task.FromResult(new StorageObjectDto { Bucket = bucket, Key = key, Size = size });
    }

    protected override Task<bool> AbortUploadCoreAsync(string bucket, string key, string uploadId, CancellationToken cancellationToken)
    {
      (Bucket, Chave, UploadId, Chamado) = (bucket, key, uploadId, true);

      return Task.FromResult(true);
    }

    protected override Task<UploadFormDto> CreateUploadFormCoreAsync(string bucket, string key, string contentType, long maxSize, string? cacheControl, TimeSpan expiration, CancellationToken cancellationToken)
    {
      (Bucket, Chave, Tipo, Tamanho, CacheControl, Validade, Chamado) = (bucket, key, contentType, maxSize, cacheControl, expiration, true);

      return Task.FromResult(new UploadFormDto
      {
        Url = new Uri($"https://storage/{bucket}"),
        Fields = new Dictionary<string, string> { ["key"] = key },
        MaxSize = maxSize,
        ExpiresAt = DateTimeOffset.UtcNow.Add(expiration)
      });
    }
  }

  // Um MiB em bytes
  private const long MiB = 1024 * 1024;

  // Cria o provedor com as opções informadas
  private static ProvedorFalso Criar(Action<StorageOptions>? configurar = null)
  {
    var opcoes = new StorageOptions { Bucket = "padrao" };
    configurar?.Invoke(opcoes);

    return new ProvedorFalso(opcoes);
  }

  // Monta um pedido de sessão válido, com os ajustes informados
  private static DirectUploadRequest Pedido(
    string chave = "videos/a.mp4",
    long tamanho = 10 * MiB,
    string tipo = "video/mp4",
    string? cacheControl = null,
    string? origem = null,
    TimeSpan? validade = null,
    string? bucket = null) => new()
    {
      Key = chave,
      Size = tamanho,
      ContentType = tipo,
      CacheControl = cacheControl,
      Origin = origem,
      Expiration = validade,
      Bucket = bucket
    };

  // Testa se a sessão chega ao provedor com o bucket, o Cache-Control e a validade das opções
  [Fact]
  public async Task StartUploadAsync_ShouldResolveDefaultsFromOptions()
  {
    // Arrange
    var provedor = Criar(o =>
    {
      o.CacheControl = " private, max-age=600 ";
      o.UploadSessionExpirationMinutes = 90;
    });

    // Act
    await provedor.StartUploadAsync(Pedido(tipo: " video/mp4 "), TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("padrao", provedor.Bucket);
    Assert.Equal("videos/a.mp4", provedor.Chave);
    Assert.Equal(10 * MiB, provedor.Tamanho);
    Assert.Equal("video/mp4", provedor.Tipo);
    Assert.Equal("private, max-age=600", provedor.CacheControl);
    Assert.Null(provedor.Origem);
    Assert.Equal(TimeSpan.FromMinutes(90), provedor.Validade);
  }

  // Testa se os valores da chamada têm precedência sobre os das opções
  [Fact]
  public async Task StartUploadAsync_ShouldUseCallValues_OverOptions()
  {
    // Arrange
    var provedor = Criar(o => o.CacheControl = "no-store");

    // Act
    await provedor.StartUploadAsync(
      Pedido(cacheControl: "public, max-age=60", validade: TimeSpan.FromHours(3), bucket: " outro "),
      TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("outro", provedor.Bucket);
    Assert.Equal("public, max-age=60", provedor.CacheControl);
    Assert.Equal(TimeSpan.FromHours(3), provedor.Validade);
  }

  // Testa se o tamanho fora do intervalo é recusado antes de chegar ao provedor
  [Theory]
  [InlineData(0)]
  [InlineData(-1)]
  [InlineData(MiB + 1)]
  public async Task StartUploadAsync_ShouldThrow_WhenSizeIsOutOfRange(long tamanho)
  {
    // Arrange
    var provedor = Criar(o => o.MaxUploadSizeMegabytes = 1);

    // Act
    var ex = await Assert.ThrowsAsync<BadRequestException>(() => provedor.StartUploadAsync(Pedido(tamanho: tamanho), TestContext.Current.CancellationToken));

    // Assert
    Assert.Contains("Storage.UploadSizeInvalid;1", ex.GetErrorMessages());
    Assert.False(provedor.Chamado);
  }

  // Testa se o tamanho igual ao limite é aceito
  [Fact]
  public async Task StartUploadAsync_ShouldAcceptSize_AtTheLimit()
  {
    // Arrange
    var provedor = Criar(o => o.MaxUploadSizeMegabytes = 1);

    // Act
    await provedor.StartUploadAsync(Pedido(tamanho: MiB), TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal(MiB, provedor.Tamanho);
  }

  // Testa se o tipo que não é um tipo MIME concreto é recusado
  [Theory]
  [InlineData(null)]
  [InlineData("")]
  [InlineData("   ")]
  [InlineData("png")]
  [InlineData("image/*")]
  [InlineData("*/*")]
  [InlineData("text/plain\r\nX-Injetado: 1")]
  [InlineData("image/pngé")]
  public async Task StartUploadAsync_ShouldThrow_WhenContentTypeIsInvalid(string? tipo)
  {
    // Arrange
    var provedor = Criar();

    // Act
    var ex = await Assert.ThrowsAsync<BadRequestException>(() => provedor.StartUploadAsync(Pedido(tipo: tipo!), TestContext.Current.CancellationToken));

    // Assert
    Assert.Contains("Storage.ContentTypeInvalid", ex.GetErrorMessages());
  }

  // Testa se o tipo com parâmetros é aceito como está
  [Fact]
  public async Task StartUploadAsync_ShouldAcceptContentType_WithParameters()
  {
    // Arrange
    var provedor = Criar();

    // Act
    await provedor.StartUploadAsync(Pedido(tipo: "text/plain; charset=utf-8"), TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("text/plain; charset=utf-8", provedor.Tipo);
  }

  // Testa se o Cache-Control inválido da chamada é recusado
  [Theory]
  [InlineData("")]
  [InlineData("   ")]
  [InlineData("max-age=abc")]
  [InlineData("no-cache\r\nX-Injetado: 1")]
  public async Task StartUploadAsync_ShouldThrow_WhenCacheControlIsInvalid(string cacheControl)
  {
    // Arrange
    var provedor = Criar();

    // Act
    var ex = await Assert.ThrowsAsync<BadRequestException>(() => provedor.StartUploadAsync(Pedido(cacheControl: cacheControl), TestContext.Current.CancellationToken));

    // Assert
    Assert.Contains("Storage.CacheControlInvalid", ex.GetErrorMessages());
  }

  // Testa se a origem é normalizada para esquema, host e porta
  [Theory]
  [InlineData("https://App.Exemplo.com", "https://app.exemplo.com")]
  [InlineData("https://app.exemplo.com/", "https://app.exemplo.com")]
  [InlineData("http://localhost:5173", "http://localhost:5173")]
  public async Task StartUploadAsync_ShouldNormalizeOrigin(string origem, string esperado)
  {
    // Arrange
    var provedor = Criar();

    // Act
    await provedor.StartUploadAsync(Pedido(origem: origem), TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal(esperado, provedor.Origem);
  }

  // Testa se a origem que não veio de um navegador é recusada
  [Theory]
  [InlineData("null")]
  [InlineData("app.exemplo.com")]
  [InlineData("ftp://app.exemplo.com")]
  [InlineData("https://app.exemplo.com/pagina")]
  [InlineData("https://app.exemplo.com/?x=1")]
  [InlineData("https://app.exemplo.com/#topo")]
  [InlineData("https://usuario@app.exemplo.com")]
  public async Task StartUploadAsync_ShouldThrow_WhenOriginIsInvalid(string origem)
  {
    // Arrange
    var provedor = Criar();

    // Act
    var ex = await Assert.ThrowsAsync<BadRequestException>(() => provedor.StartUploadAsync(Pedido(origem: origem), TestContext.Current.CancellationToken));

    // Assert
    Assert.Contains("Storage.UploadOriginInvalid", ex.GetErrorMessages());
  }

  // Testa se a origem em branco, como o cabeçalho Origin ausente, equivale a não informada
  [Theory]
  [InlineData("")]
  [InlineData("   ")]
  public async Task StartUploadAsync_ShouldTreatBlankOrigin_AsNotInformed(string origem)
  {
    // Arrange
    var provedor = Criar();

    // Act
    await provedor.StartUploadAsync(Pedido(origem: origem), TestContext.Current.CancellationToken);

    // Assert
    Assert.True(provedor.Chamado);
    Assert.Null(provedor.Origem);
  }

  // Testa se a chave e a validade seguem as mesmas regras do IStorageService
  [Fact]
  public async Task StartUploadAsync_ShouldReuseStorageValidations()
  {
    // Arrange
    var provedor = Criar();

    // Act
    var chave = await Assert.ThrowsAsync<BadRequestException>(() => provedor.StartUploadAsync(Pedido(chave: " "), TestContext.Current.CancellationToken));
    var longa = await Assert.ThrowsAsync<BadRequestException>(() => provedor.StartUploadAsync(Pedido(chave: new string('ç', 513)), TestContext.Current.CancellationToken));
    var validade = await Assert.ThrowsAsync<BadRequestException>(() => provedor.StartUploadAsync(Pedido(validade: TimeSpan.FromDays(8)), TestContext.Current.CancellationToken));

    // Assert
    Assert.Contains("Storage.KeyRequired", chave.GetErrorMessages());
    Assert.Contains("Storage.KeyTooLong;1024", longa.GetErrorMessages());
    Assert.Contains("Storage.SignedUrlExpirationInvalid;10080", validade.GetErrorMessages());
    Assert.False(provedor.Chamado);
  }

  // Testa se a falta de bucket é erro de configuração
  [Fact]
  public async Task StartUploadAsync_ShouldThrow_WhenNoBucketIsAvailable()
  {
    // Arrange
    var provedor = Criar(o => o.Bucket = null);

    // Act
    var ex = await Assert.ThrowsAsync<InternalServerErrorException>(() => provedor.StartUploadAsync(Pedido(), TestContext.Current.CancellationToken));

    // Assert
    Assert.Contains("Storage.BucketNotConfigured", ex.GetErrorMessages());
  }

  // Testa se o pedido nulo é erro de programação
  [Fact]
  public async Task Operations_ShouldThrow_WhenRequestIsNull()
  {
    // Arrange
    var provedor = Criar();

    // Act & Assert
    await Assert.ThrowsAsync<ArgumentNullException>(() => provedor.StartUploadAsync(null!, TestContext.Current.CancellationToken));
    await Assert.ThrowsAsync<ArgumentNullException>(() => provedor.CompleteUploadAsync(null!, TestContext.Current.CancellationToken));
    await Assert.ThrowsAsync<ArgumentNullException>(() => provedor.CreateUploadFormAsync(null!, TestContext.Current.CancellationToken));
  }

  // Testa se a conclusão repassa o identificador sem espaços e as partes informadas
  [Fact]
  public async Task CompleteUploadAsync_ShouldPassValidatedValues()
  {
    // Arrange
    var provedor = Criar();
    UploadedPartDto[] partes = [new() { PartNumber = 2, ETag = "\"b\"" }, new() { PartNumber = 1, ETag = "a" }];

    // Act
    await provedor.CompleteUploadAsync(
      new DirectUploadCompleteRequest { Key = "a.mp4", UploadId = " upload-1 ", Size = 10, Parts = partes },
      TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("upload-1", provedor.UploadId);
    Assert.Equal(10, provedor.Tamanho);
    Assert.Same(partes, provedor.Partes);
  }

  // Testa se a conclusão sem partes, como no modo Resumable, chega com uma lista vazia
  [Fact]
  public async Task CompleteUploadAsync_ShouldPassEmptyParts_WhenNoneAreInformed()
  {
    // Arrange
    var provedor = Criar();

    // Act
    await provedor.CompleteUploadAsync(
      new DirectUploadCompleteRequest { Key = "a.mp4", UploadId = "u", Size = 10, Parts = null! },
      TestContext.Current.CancellationToken);

    // Assert
    Assert.NotNull(provedor.Partes);
    Assert.Empty(provedor.Partes);
  }

  // Testa se o identificador em branco é recusado
  [Theory]
  [InlineData(null)]
  [InlineData("")]
  [InlineData("  ")]
  public async Task CompleteAndAbort_ShouldThrow_WhenUploadIdIsBlank(string? uploadId)
  {
    // Arrange
    var provedor = Criar();

    // Act
    var conclusao = await Assert.ThrowsAsync<BadRequestException>(() => provedor.CompleteUploadAsync(
      new DirectUploadCompleteRequest { Key = "a.mp4", UploadId = uploadId!, Size = 10 },
      TestContext.Current.CancellationToken));
    var abort = await Assert.ThrowsAsync<BadRequestException>(() => provedor.AbortUploadAsync("a.mp4", uploadId!, cancellationToken: TestContext.Current.CancellationToken));

    // Assert
    Assert.Contains("Storage.UploadIdInvalid", conclusao.GetErrorMessages());
    Assert.Contains("Storage.UploadIdInvalid", abort.GetErrorMessages());
    Assert.False(provedor.Chamado);
  }

  // Testa se as partes com número inválido, repetido ou sem ETag são recusadas
  [Theory]
  [InlineData(0, "a", 2, "b")]
  [InlineData(1, " ", 2, "b")]
  [InlineData(1, "a", 1, "b")]
  public async Task CompleteUploadAsync_ShouldThrow_WhenPartsAreInvalid(int numero1, string etag1, int numero2, string etag2)
  {
    // Arrange
    var provedor = Criar();
    UploadedPartDto[] partes = [new() { PartNumber = numero1, ETag = etag1 }, new() { PartNumber = numero2, ETag = etag2 }];

    // Act
    var ex = await Assert.ThrowsAsync<BadRequestException>(() => provedor.CompleteUploadAsync(
      new DirectUploadCompleteRequest { Key = "a.mp4", UploadId = "u", Size = 10, Parts = partes },
      TestContext.Current.CancellationToken));

    // Assert
    Assert.Contains("Storage.UploadPartsInvalid", ex.GetErrorMessages());
  }

  // Testa se uma parte nula é recusada
  [Fact]
  public async Task CompleteUploadAsync_ShouldThrow_WhenAPartIsNull()
  {
    // Arrange
    var provedor = Criar();

    // Act
    var ex = await Assert.ThrowsAsync<BadRequestException>(() => provedor.CompleteUploadAsync(
      new DirectUploadCompleteRequest { Key = "a.mp4", UploadId = "u", Size = 10, Parts = [null!] },
      TestContext.Current.CancellationToken));

    // Assert
    Assert.Contains("Storage.UploadPartsInvalid", ex.GetErrorMessages());
  }

  // Testa se o tamanho registrado também passa pelo limite na conclusão
  [Fact]
  public async Task CompleteUploadAsync_ShouldThrow_WhenSizeIsOutOfRange()
  {
    // Arrange
    var provedor = Criar();

    // Act
    var ex = await Assert.ThrowsAsync<BadRequestException>(() => provedor.CompleteUploadAsync(
      new DirectUploadCompleteRequest { Key = "a.mp4", UploadId = "u", Size = 0 },
      TestContext.Current.CancellationToken));

    // Assert
    Assert.Contains("Storage.UploadSizeInvalid;5120", ex.GetErrorMessages());
  }

  // Testa se o abort repassa o bucket da chamada e o identificador sem espaços
  [Fact]
  public async Task AbortUploadAsync_ShouldPassValidatedValues()
  {
    // Arrange
    var provedor = Criar();

    // Act
    var resultado = await provedor.AbortUploadAsync("a.mp4", " u ", "outro", TestContext.Current.CancellationToken);

    // Assert
    Assert.True(resultado);
    Assert.Equal("outro", provedor.Bucket);
    Assert.Equal("u", provedor.UploadId);
  }

  // Testa se o formulário usa o limite das opções e a validade das URLs assinadas
  [Fact]
  public async Task CreateUploadFormAsync_ShouldResolveDefaultsFromOptions()
  {
    // Arrange
    var provedor = Criar(o =>
    {
      o.MaxUploadSizeMegabytes = 20;
      o.SignedUrlExpirationMinutes = 15;
      o.CacheControl = "no-cache";
    });

    // Act
    await provedor.CreateUploadFormAsync(new UploadFormRequest { Key = "fotos/a.png", ContentType = "image/png" }, TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal(20 * MiB, provedor.Tamanho);
    Assert.Equal(TimeSpan.FromMinutes(15), provedor.Validade);
    Assert.Equal("no-cache", provedor.CacheControl);
    Assert.Equal("image/png", provedor.Tipo);
  }

  // Testa se o tamanho máximo do formulário passa pelo mesmo limite
  [Theory]
  [InlineData(0)]
  [InlineData(5120 * MiB + 1)]
  public async Task CreateUploadFormAsync_ShouldThrow_WhenMaxSizeIsOutOfRange(long maximo)
  {
    // Arrange
    var provedor = Criar();

    // Act
    var ex = await Assert.ThrowsAsync<BadRequestException>(() => provedor.CreateUploadFormAsync(
      new UploadFormRequest { Key = "a.png", ContentType = "image/png", MaxSize = maximo },
      TestContext.Current.CancellationToken));

    // Assert
    Assert.Contains("Storage.UploadSizeInvalid;5120", ex.GetErrorMessages());
  }

  // Testa se a chave com a variável de nome de arquivo é recusada no formulário
  [Fact]
  public async Task CreateUploadFormAsync_ShouldThrow_WhenKeyUsesFileNameVariable()
  {
    // Arrange
    var provedor = Criar();

    // Act
    var ex = await Assert.ThrowsAsync<BadRequestException>(() => provedor.CreateUploadFormAsync(
      new UploadFormRequest { Key = "uploads/${filename}", ContentType = "image/png" },
      TestContext.Current.CancellationToken));

    // Assert
    Assert.Contains("Storage.UploadFormKeyInvalid", ex.GetErrorMessages());
    Assert.False(provedor.Chamado);
  }

  // Testa se o tamanho da parte das opções chega ao provedor em bytes
  [Fact]
  public void UploadPartSizeBytes_ShouldComeFromOptions()
  {
    // Arrange & Act
    var provedor = Criar(o => o.UploadPartSizeMegabytes = 8);

    // Assert
    Assert.Equal(8 * MiB, provedor.TamanhoDaParte);
  }

  // Testa se as aspas e os espaços do ETag saem
  [Theory]
  [InlineData("\"abc\"", "abc")]
  [InlineData(" \"abc\" ", "abc")]
  [InlineData("", null)]
  [InlineData(null, null)]
  public void NormalizeETag_ShouldRemoveQuotes(string? etag, string? esperado)
  {
    // Arrange & Act
    var resultado = ProvedorFalso.Normalizar(etag);

    // Assert
    Assert.Equal(esperado, resultado);
  }
}
