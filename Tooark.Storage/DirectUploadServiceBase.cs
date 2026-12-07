using System.Net.Http.Headers;
using Tooark.Exceptions;
using Tooark.Storage.Dtos;
using Tooark.Storage.Interfaces;
using Tooark.Storage.Internal;
using Tooark.Storage.Options;

namespace Tooark.Storage;

/// <summary>
/// Classe base dos provedores de upload direto.
/// </summary>
/// <remarks>
/// Concentra o que não depende do provedor: a validação da chave, do tamanho, do tipo do conteúdo, do
/// <c>Cache-Control</c> e da origem, e a resolução do bucket e das validades, com as mesmas regras e mensagens do
/// <see cref="StorageServiceBase"/>. Cada operação pública valida o pedido e chama o método protegido do provedor já
/// com os valores resolvidos.
/// </remarks>
/// <param name="options">As opções do storage.</param>
public abstract class DirectUploadServiceBase(StorageOptions options) : IDirectUploadService
{
  #region Constants

  /// <summary>
  /// Variável de nome de arquivo dos formulários POST, que trocaria a chave fixa pelo nome escolhido pelo usuário.
  /// </summary>
  private const string FileNameVariable = "${filename}";

  #endregion

  #region Methods

  /// <inheritdoc/>
  public Task<DirectUploadSessionDto> StartUploadAsync(DirectUploadRequest request, CancellationToken cancellationToken = default)
  {
    ArgumentNullException.ThrowIfNull(request);

    var bucket = StorageGuard.ResolveBucket(request.Bucket, options);
    var key = StorageGuard.ValidateKey(request.Key);
    var size = ValidateSize(request.Size);
    var contentType = ValidateContentType(request.ContentType);
    var cacheControl = ResolveCacheControl(request.CacheControl);
    var origin = ValidateOrigin(request.Origin);
    var expiration = StorageGuard.ResolveExpiration(request.Expiration, options.UploadSessionExpirationMinutes);

    return StartUploadCoreAsync(bucket, key, size, contentType, cacheControl, origin, expiration, cancellationToken);
  }

  /// <inheritdoc/>
  public Task<StorageObjectDto> CompleteUploadAsync(DirectUploadCompleteRequest request, CancellationToken cancellationToken = default)
  {
    ArgumentNullException.ThrowIfNull(request);

    var bucket = StorageGuard.ResolveBucket(request.Bucket, options);
    var key = StorageGuard.ValidateKey(request.Key);
    var uploadId = ValidateUploadId(request.UploadId);
    var size = ValidateSize(request.Size);
    var parts = ValidateParts(request.Parts);

    return CompleteUploadCoreAsync(bucket, key, uploadId, size, parts, cancellationToken);
  }

  /// <inheritdoc/>
  public Task<bool> AbortUploadAsync(string key, string uploadId, string? bucket = null, CancellationToken cancellationToken = default)
  {
    var resolvedBucket = StorageGuard.ResolveBucket(bucket, options);
    var validKey = StorageGuard.ValidateKey(key);
    var validUploadId = ValidateUploadId(uploadId);

    return AbortUploadCoreAsync(resolvedBucket, validKey, validUploadId, cancellationToken);
  }

  /// <inheritdoc/>
  public Task<UploadFormDto> CreateUploadFormAsync(UploadFormRequest request, CancellationToken cancellationToken = default)
  {
    ArgumentNullException.ThrowIfNull(request);

    var bucket = StorageGuard.ResolveBucket(request.Bucket, options);
    var key = StorageGuard.ValidateKey(request.Key);

    // A chave do formulário é fixada pelo servidor; com a variável, o storage a trocaria pelo nome do arquivo
    if (key.Contains(FileNameVariable, StringComparison.Ordinal))
    {
      throw new BadRequestException("Storage.UploadFormKeyInvalid");
    }

    var contentType = ValidateContentType(request.ContentType);
    var maxSize = ValidateSize(request.MaxSize ?? MaxUploadSizeBytes);
    var cacheControl = ResolveCacheControl(request.CacheControl);
    var expiration = StorageGuard.ResolveExpiration(request.Expiration, options.SignedUrlExpirationMinutes);

    return CreateUploadFormCoreAsync(bucket, key, contentType, maxSize, cacheControl, expiration, cancellationToken);
  }

  #endregion

  #region Protected Methods

  /// <summary>
  /// Abre a sessão de upload direto no provedor.
  /// </summary>
  /// <param name="bucket">O bucket já resolvido.</param>
  /// <param name="key">A chave já validada.</param>
  /// <param name="size">O tamanho do arquivo, já dentro do limite.</param>
  /// <param name="contentType">O tipo do conteúdo, já validado.</param>
  /// <param name="cacheControl">O <c>Cache-Control</c> da chamada ou das opções, quando houver.</param>
  /// <param name="origin">A origem da página, normalizada (<c>esquema://host[:porta]</c>), quando informada.</param>
  /// <param name="expiration">A validade das URLs, já conferida.</param>
  /// <param name="cancellationToken">Token de cancelamento.</param>
  /// <returns>A sessão.</returns>
  protected abstract Task<DirectUploadSessionDto> StartUploadCoreAsync(
    string bucket,
    string key,
    long size,
    string contentType,
    string? cacheControl,
    string? origin,
    TimeSpan expiration,
    CancellationToken cancellationToken
  );

  /// <summary>
  /// Conclui a sessão de upload direto no provedor.
  /// </summary>
  /// <param name="bucket">O bucket já resolvido.</param>
  /// <param name="key">A chave já validada.</param>
  /// <param name="uploadId">O identificador do upload, sem espaços nas pontas.</param>
  /// <param name="size">O tamanho registrado pela aplicação, já dentro do limite.</param>
  /// <param name="parts">As partes informadas, com números positivos e distintos e ETags preenchidos; vazia quando não vieram.</param>
  /// <param name="cancellationToken">Token de cancelamento.</param>
  /// <returns>Os dados do objeto criado.</returns>
  protected abstract Task<StorageObjectDto> CompleteUploadCoreAsync(
    string bucket,
    string key,
    string uploadId,
    long size,
    IReadOnlyList<UploadedPartDto> parts,
    CancellationToken cancellationToken
  );

  /// <summary>
  /// Aborta a sessão de upload direto no provedor.
  /// </summary>
  /// <param name="bucket">O bucket já resolvido.</param>
  /// <param name="key">A chave já validada.</param>
  /// <param name="uploadId">O identificador do upload, sem espaços nas pontas.</param>
  /// <param name="cancellationToken">Token de cancelamento.</param>
  /// <returns>Verdadeiro quando o upload foi abortado; falso quando ele não existia mais.</returns>
  protected abstract Task<bool> AbortUploadCoreAsync(string bucket, string key, string uploadId, CancellationToken cancellationToken);

  /// <summary>
  /// Gera o formulário assinado no provedor.
  /// </summary>
  /// <param name="bucket">O bucket já resolvido.</param>
  /// <param name="key">A chave já validada.</param>
  /// <param name="contentType">O tipo do conteúdo, já validado.</param>
  /// <param name="maxSize">O tamanho máximo do arquivo, já dentro do limite.</param>
  /// <param name="cacheControl">O <c>Cache-Control</c> da chamada ou das opções, quando houver.</param>
  /// <param name="expiration">A validade do formulário, já conferida.</param>
  /// <param name="cancellationToken">Token de cancelamento.</param>
  /// <returns>O formulário.</returns>
  protected abstract Task<UploadFormDto> CreateUploadFormCoreAsync(
    string bucket,
    string key,
    string contentType,
    long maxSize,
    string? cacheControl,
    TimeSpan expiration,
    CancellationToken cancellationToken
  );

  /// <summary>
  /// Tamanho configurado para as partes e os blocos, em bytes.
  /// </summary>
  protected long UploadPartSizeBytes => options.UploadPartSizeMegabytes * StorageGuard.BytesPerMegabyte;

  /// <summary>
  /// Remove os espaços nas pontas e as aspas que o provedor devolve em volta do ETag.
  /// </summary>
  /// <remarks>
  /// A mesma regra do <see cref="StorageServiceBase"/>: o mesmo objeto sai com o mesmo ETag pelos dois serviços.
  /// </remarks>
  /// <param name="etag">O ETag do provedor.</param>
  /// <returns>O ETag sem espaços nas pontas e sem aspas, ou nulo quando vazio.</returns>
  protected static string? NormalizeETag(string? etag) => StorageGuard.NormalizeETag(etag);

  #endregion

  #region Private Methods

  /// <summary>
  /// Limite de upload das opções, em bytes.
  /// </summary>
  private long MaxUploadSizeBytes => options.MaxUploadSizeMegabytes * StorageGuard.BytesPerMegabyte;

  /// <summary>
  /// Confere o tamanho do arquivo com o limite das opções.
  /// </summary>
  /// <param name="size">O tamanho informado.</param>
  /// <returns>O mesmo tamanho.</returns>
  /// <exception cref="BadRequestException">Quando o tamanho é menor que 1 byte ou passa do limite.</exception>
  private long ValidateSize(long size) =>
    size < 1 || size > MaxUploadSizeBytes
      ? throw new BadRequestException($"Storage.UploadSizeInvalid;{options.MaxUploadSizeMegabytes}")
      : size;

  /// <summary>
  /// Valida o tipo do conteúdo.
  /// </summary>
  /// <param name="contentType">O tipo informado.</param>
  /// <returns>O tipo sem espaços nas pontas.</returns>
  /// <exception cref="BadRequestException">Quando o tipo está em branco ou não é um tipo MIME concreto.</exception>
  private static string ValidateContentType(string contentType)
  {
    var trimmed = contentType?.Trim();

    // O tipo vai para um cabeçalho e para a política assinada: precisa ser um tipo/subtipo concreto, sem curinga
    if (string.IsNullOrEmpty(trimmed) ||
        !trimmed.All(c => c is >= ' ' and <= '~') ||
        !MediaTypeHeaderValue.TryParse(trimmed, out var parsed) ||
        parsed.MediaType is not { } mediaType ||
        mediaType.Contains('*'))
    {
      throw new BadRequestException("Storage.ContentTypeInvalid");
    }

    return trimmed;
  }

  /// <summary>
  /// Resolve o <c>Cache-Control</c> da chamada ou das opções.
  /// </summary>
  /// <param name="cacheControl">O valor informado na chamada.</param>
  /// <returns>O valor da chamada, ou o das opções, sem espaços nas pontas; nulo quando não há nenhum.</returns>
  /// <exception cref="BadRequestException">Quando o valor da chamada não é um <c>Cache-Control</c> válido.</exception>
  private string? ResolveCacheControl(string? cacheControl)
  {
    if (cacheControl is null)
    {
      return string.IsNullOrWhiteSpace(options.CacheControl) ? null : options.CacheControl.Trim();
    }

    return StorageGuard.IsValidCacheControl(cacheControl)
      ? cacheControl.Trim()
      : throw new BadRequestException("Storage.CacheControlInvalid");
  }

  /// <summary>
  /// Valida e normaliza a origem da página.
  /// </summary>
  /// <param name="origin">A origem informada.</param>
  /// <returns>A origem como <c>esquema://host[:porta]</c>, ou nulo quando não foi informada.</returns>
  /// <exception cref="BadRequestException">Quando a origem não é um endereço http(s) sem caminho.</exception>
  private static string? ValidateOrigin(string? origin)
  {
    // Em branco é o cabeçalho Origin ausente: a sessão sai sem origem, como num cliente fora do navegador
    if (string.IsNullOrWhiteSpace(origin))
    {
      return null;
    }

    // Uma origem é só esquema, host e porta: caminho, consulta ou credencial indicam um valor que não veio do navegador
    if (!Uri.TryCreate(origin.Trim(), UriKind.Absolute, out var url) ||
        (url.Scheme != Uri.UriSchemeHttps && url.Scheme != Uri.UriSchemeHttp) ||
        string.IsNullOrEmpty(url.Host) ||
        url.AbsolutePath != "/" ||
        !string.IsNullOrEmpty(url.Query) ||
        !string.IsNullOrEmpty(url.Fragment) ||
        !string.IsNullOrEmpty(url.UserInfo))
    {
      throw new BadRequestException("Storage.UploadOriginInvalid");
    }

    return url.GetLeftPart(UriPartial.Authority);
  }

  /// <summary>
  /// Valida o identificador do upload.
  /// </summary>
  /// <param name="uploadId">O identificador informado.</param>
  /// <returns>O identificador sem espaços nas pontas.</returns>
  /// <exception cref="BadRequestException">Quando o identificador está em branco.</exception>
  private static string ValidateUploadId(string uploadId) =>
    string.IsNullOrWhiteSpace(uploadId)
      ? throw new BadRequestException("Storage.UploadIdInvalid")
      : uploadId.Trim();

  /// <summary>
  /// Valida as partes informadas na conclusão.
  /// </summary>
  /// <param name="parts">As partes informadas.</param>
  /// <returns>As mesmas partes, ou uma lista vazia quando não vieram.</returns>
  /// <exception cref="BadRequestException">
  /// Quando uma parte é nula, tem número menor que 1 ou ETag em branco, ou quando um número se repete.
  /// </exception>
  private static IReadOnlyList<UploadedPartDto> ValidateParts(IReadOnlyList<UploadedPartDto>? parts)
  {
    if (parts is null || parts.Count == 0)
    {
      return [];
    }

    var numbers = new HashSet<int>();

    foreach (var part in parts)
    {
      if (part is null || part.PartNumber < 1 || string.IsNullOrWhiteSpace(part.ETag) || !numbers.Add(part.PartNumber))
      {
        throw new BadRequestException("Storage.UploadPartsInvalid");
      }
    }

    return parts;
  }

  #endregion
}
