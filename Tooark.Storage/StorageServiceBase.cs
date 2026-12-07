using Tooark.Storage.Dtos;
using Tooark.Storage.Enums;
using Tooark.Storage.Interfaces;
using Tooark.Storage.Internal;
using Tooark.Storage.Options;

namespace Tooark.Storage;

/// <summary>
/// Classe base dos provedores de storage.
/// </summary>
/// <remarks>
/// Concentra o que não depende do provedor: a validação da chave, a resolução do bucket e da validade da URL
/// assinada. Cada operação pública valida os argumentos e chama o método protegido do provedor já com o bucket e a
/// chave resolvidos.
/// </remarks>
/// <param name="options">As opções do storage.</param>
public abstract class StorageServiceBase(StorageOptions options) : IStorageService
{
  #region Constants

  /// <summary>
  /// Tamanho máximo da chave em bytes UTF-8: o limite da AWS e do Google Cloud.
  /// </summary>
  public const int MaxKeyBytes = 1024;

  #endregion

  #region Methods

  /// <inheritdoc/>
  public Task<StorageObjectDto> UploadAsync(
    string key,
    Stream content,
    string? contentType = null,
    string? bucket = null,
    CancellationToken cancellationToken = default
  )
  {
    ArgumentNullException.ThrowIfNull(content);

    var resolvedBucket = StorageGuard.ResolveBucket(bucket, options);
    var validKey = StorageGuard.ValidateKey(key);

    // O envio é sempre do stream inteiro: os SDKs leem da posição atual, e um stream fora do início sairia cortado
    if (content.CanSeek && content.Position != 0)
    {
      content.Seek(0, SeekOrigin.Begin);
    }

    return UploadCoreAsync(resolvedBucket, validKey, content, contentType, cancellationToken);
  }

  /// <inheritdoc/>
  public Task<Stream> DownloadAsync(string key, string? bucket = null, CancellationToken cancellationToken = default) =>
    DownloadCoreAsync(StorageGuard.ResolveBucket(bucket, options), StorageGuard.ValidateKey(key), cancellationToken);

  /// <inheritdoc/>
  public Task<bool> DeleteAsync(string key, string? bucket = null, CancellationToken cancellationToken = default) =>
    DeleteCoreAsync(StorageGuard.ResolveBucket(bucket, options), StorageGuard.ValidateKey(key), cancellationToken);

  /// <inheritdoc/>
  public async Task<bool> ExistsAsync(string key, string? bucket = null, CancellationToken cancellationToken = default) =>
    await GetInfoAsync(key, bucket, cancellationToken).ConfigureAwait(false) is not null;

  /// <inheritdoc/>
  public Task<StorageObjectDto?> GetInfoAsync(string key, string? bucket = null, CancellationToken cancellationToken = default) =>
    GetInfoCoreAsync(StorageGuard.ResolveBucket(bucket, options), StorageGuard.ValidateKey(key), cancellationToken);

  /// <inheritdoc/>
  public Task<Uri> GetSignedUrlAsync(
    string key,
    TimeSpan? expiration = null,
    ESignedUrlAccess access = ESignedUrlAccess.Read,
    string? bucket = null,
    CancellationToken cancellationToken = default
  ) => GetSignedUrlCoreAsync(
    StorageGuard.ResolveBucket(bucket, options),
    StorageGuard.ValidateKey(key),
    StorageGuard.ResolveExpiration(expiration, options.SignedUrlExpirationMinutes),
    access,
    cancellationToken
  );

  #endregion

  #region Protected Methods

  /// <summary>
  /// Envia o objeto ao provedor.
  /// </summary>
  /// <param name="bucket">O bucket já resolvido.</param>
  /// <param name="key">A chave já validada.</param>
  /// <param name="content">
  /// O conteúdo do objeto. Um stream que permite busca chega no início; um que não permite chega como veio.
  /// </param>
  /// <param name="contentType">O tipo do conteúdo, quando informado.</param>
  /// <param name="cancellationToken">Token de cancelamento.</param>
  /// <returns>Os dados do objeto enviado.</returns>
  protected abstract Task<StorageObjectDto> UploadCoreAsync(
    string bucket,
    string key,
    Stream content,
    string? contentType,
    CancellationToken cancellationToken
  );

  /// <summary>
  /// Baixa o objeto do provedor.
  /// </summary>
  /// <param name="bucket">O bucket já resolvido.</param>
  /// <param name="key">A chave já validada.</param>
  /// <param name="cancellationToken">Token de cancelamento.</param>
  /// <returns>O conteúdo do objeto.</returns>
  protected abstract Task<Stream> DownloadCoreAsync(string bucket, string key, CancellationToken cancellationToken);

  /// <summary>
  /// Exclui o objeto no provedor.
  /// </summary>
  /// <param name="bucket">O bucket já resolvido.</param>
  /// <param name="key">A chave já validada.</param>
  /// <param name="cancellationToken">Token de cancelamento.</param>
  /// <returns>Verdadeiro quando o objeto foi excluído; falso quando ele não existia.</returns>
  protected abstract Task<bool> DeleteCoreAsync(string bucket, string key, CancellationToken cancellationToken);

  /// <summary>
  /// Obtém os dados do objeto no provedor.
  /// </summary>
  /// <param name="bucket">O bucket já resolvido.</param>
  /// <param name="key">A chave já validada.</param>
  /// <param name="cancellationToken">Token de cancelamento.</param>
  /// <returns>Os dados do objeto, ou nulo quando ele não existe.</returns>
  protected abstract Task<StorageObjectDto?> GetInfoCoreAsync(string bucket, string key, CancellationToken cancellationToken);

  /// <summary>
  /// Gera a URL assinada no provedor.
  /// </summary>
  /// <param name="bucket">O bucket já resolvido.</param>
  /// <param name="key">A chave já validada.</param>
  /// <param name="expiration">A validade já conferida.</param>
  /// <param name="access">O acesso concedido.</param>
  /// <param name="cancellationToken">Token de cancelamento.</param>
  /// <returns>A URL assinada.</returns>
  protected abstract Task<Uri> GetSignedUrlCoreAsync(
    string bucket,
    string key,
    TimeSpan expiration,
    ESignedUrlAccess access,
    CancellationToken cancellationToken
  );

  /// <summary>
  /// Remove os espaços nas pontas e as aspas que o provedor devolve em volta do ETag.
  /// </summary>
  /// <remarks>
  /// A mesma regra do <see cref="DirectUploadServiceBase"/>: o mesmo objeto sai com o mesmo ETag pelos dois serviços.
  /// </remarks>
  /// <param name="etag">O ETag do provedor.</param>
  /// <returns>O ETag sem espaços nas pontas e sem aspas, ou nulo quando vazio.</returns>
  protected static string? NormalizeETag(string? etag) => StorageGuard.NormalizeETag(etag);

  /// <summary>
  /// Tamanho configurado para as partes e os blocos do upload, em bytes: o <c>UploadPartSizeMegabytes</c> das opções.
  /// </summary>
  protected long UploadPartSizeBytes => options.UploadPartSizeMegabytes * StorageGuard.BytesPerMegabyte;

  /// <summary>
  /// <c>Cache-Control</c> padrão das opções, sem espaços nas pontas, ou nulo quando não configurado.
  /// </summary>
  /// <remarks>
  /// É o cabeçalho que o provedor grava no objeto enviado pelo <see cref="UploadCoreAsync"/>.
  /// </remarks>
  protected string? DefaultCacheControl => StorageGuard.DefaultCacheControl(options);

  #endregion
}
