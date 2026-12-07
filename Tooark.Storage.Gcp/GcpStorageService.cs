using Google;
using Google.Cloud.Storage.V1;
using Microsoft.Extensions.Options;
using Tooark.Storage.Dtos;
using Tooark.Storage.Enums;
using Tooark.Storage.Gcp.Internal;
using Tooark.Storage.Gcp.Options;
using StorageObject = Google.Apis.Storage.v1.Data.Object;

namespace Tooark.Storage.Gcp;

/// <summary>
/// Serviço de storage sobre o Google Cloud Storage.
/// </summary>
/// <remarks>
/// Recebe o <see cref="StorageClient"/> pronto: o registro do pacote monta o cliente a partir das opções, e a
/// aplicação que já registra o próprio cliente tem o dela usado. O <see cref="UrlSigner"/> só é criado na primeira
/// assinatura (de uma URL ou de um formulário), porque nem toda credencial assina (a do
/// <c>gcloud auth application-default login</c>, por exemplo), e isso não deve impedir o upload e o download.
/// </remarks>
public sealed class GcpStorageService : StorageServiceBase
{
  #region Constants

  /// <summary>
  /// Bytes em um MiB.
  /// </summary>
  private const long BytesPerMegabyte = 1024 * 1024;

  /// <summary>
  /// Tamanho dos blocos em que o download é lido do Google e repassado a quem lê: 256 KiB.
  /// </summary>
  /// <remarks>
  /// O cliente do Google só escreve no destino quando completa um bloco: um bloco pequeno devolve o stream mais cedo e
  /// guarda menos bytes por download em andamento.
  /// </remarks>
  private const int DownloadChunkSize = 256 * 1024;

  #endregion

  #region Private Fields

  /// <summary>
  /// O cliente do Google Cloud Storage.
  /// </summary>
  private readonly StorageClient _client;

  /// <summary>
  /// O assinador de URLs, criado no primeiro uso.
  /// </summary>
  private readonly Lazy<UrlSigner> _signer;

  /// <summary>
  /// As opções do storage no Google Cloud.
  /// </summary>
  private readonly GcpStorageOptions _options;

  #endregion

  #region Constructors

  /// <summary>
  /// Cria o serviço com o cliente e o assinador informados.
  /// </summary>
  /// <param name="client">O cliente do Google Cloud Storage.</param>
  /// <param name="signer">O assinador de URLs.</param>
  /// <param name="options">As opções do storage no Google Cloud.</param>
  public GcpStorageService(StorageClient client, UrlSigner signer, IOptions<GcpStorageOptions> options)
    : this(client, new Lazy<UrlSigner>(signer), options)
  {
  }

  /// <summary>
  /// Cria o serviço com o assinador criado no primeiro uso.
  /// </summary>
  /// <param name="client">O cliente do Google Cloud Storage.</param>
  /// <param name="signer">O assinador de URLs, criado no primeiro uso.</param>
  /// <param name="options">As opções do storage no Google Cloud.</param>
  internal GcpStorageService(StorageClient client, Lazy<UrlSigner> signer, IOptions<GcpStorageOptions> options)
    : base(options.Value)
  {
    _client = client;
    _signer = signer;
    _options = options.Value;
  }

  #endregion

  #region Protected Methods

  /// <inheritdoc/>
  /// <remarks>
  /// Usa o upload resumível do cliente do Google em blocos do <c>UploadPartSizeMegabytes</c> das opções: até esse
  /// tamanho, o conteúdo sai num bloco; acima, em vários, e cada bloco fica em memória enquanto é enviado.
  /// </remarks>
  protected override Task<StorageObjectDto> UploadCoreAsync(
    string bucket,
    string key,
    Stream content,
    string? contentType,
    CancellationToken cancellationToken
  ) => GcsErrors.Execute(async () =>
  {
    var destination = new StorageObject
    {
      Bucket = bucket,
      Name = key,
      ContentType = contentType,
      CacheControl = string.IsNullOrWhiteSpace(_options.CacheControl) ? null : _options.CacheControl.Trim()
    };

    // O cliente do Google declara o tamanho inteiro do stream e lê da posição atual: o envio é sempre do stream
    // inteiro, como na AWS
    if (content.CanSeek && content.Position != 0)
    {
      content.Seek(0, SeekOrigin.Begin);
    }

    // Um número inteiro de MiB é sempre múltiplo de 256 KiB, como o Google exige dos blocos
    var options = new UploadObjectOptions { ChunkSize = (int)(_options.UploadPartSizeMegabytes * BytesPerMegabyte) };
    var uploaded = await _client.UploadObjectAsync(destination, content, options, cancellationToken);

    return ToDto(bucket, key, uploaded);
  });

  /// <inheritdoc/>
  /// <remarks>
  /// O conteúdo chega em streaming, sem ficar inteiro em memória: o stream é devolvido quando o primeiro bloco
  /// chega, e o download avança conforme a leitura. Um objeto inexistente ou um acesso negado saem daqui; uma falha
  /// depois disso, inclusive a verificação de integridade do Google no fim do conteúdo, aparece na leitura com
  /// <c>Storage.DownloadFailed</c>. Fechar o stream antes do fim cancela o download.
  /// </remarks>
  protected override Task<Stream> DownloadCoreAsync(string bucket, string key, CancellationToken cancellationToken) =>
    GcsErrors.Execute(() => StreamingDownload.OpenAsync(
      (destination, token) => _client.DownloadObjectAsync(
        bucket,
        key,
        destination,
        new DownloadObjectOptions { ChunkSize = DownloadChunkSize },
        token),
      cancellationToken));

  /// <inheritdoc/>
  protected override Task<bool> DeleteCoreAsync(string bucket, string key, CancellationToken cancellationToken) =>
    GcsErrors.Execute(async () =>
    {
      try
      {
        await _client.DeleteObjectAsync(bucket, key, cancellationToken: cancellationToken);

        return true;
      }
      catch (GoogleApiException e) when (GcsErrors.IsObjectNotFound(e))
      {
        return false;
      }
    });

  /// <inheritdoc/>
  protected override Task<StorageObjectDto?> GetInfoCoreAsync(string bucket, string key, CancellationToken cancellationToken) =>
    GcsErrors.Execute<StorageObjectDto?>(async () =>
    {
      try
      {
        return ToDto(bucket, key, await _client.GetObjectAsync(bucket, key, cancellationToken: cancellationToken));
      }
      catch (GoogleApiException e) when (GcsErrors.IsObjectNotFound(e))
      {
        return null;
      }
    });

  /// <inheritdoc/>
  protected override Task<Uri> GetSignedUrlCoreAsync(
    string bucket,
    string key,
    TimeSpan expiration,
    ESignedUrlAccess access,
    CancellationToken cancellationToken
  ) => GcsErrors.Execute(async () =>
  {
    var signer = GcsErrors.ResolveSigner(_signer);

    var method = access == ESignedUrlAccess.Write ? HttpMethod.Put : HttpMethod.Get;
    var url = await GcsErrors.Sign(() => signer.SignAsync(bucket, key, expiration, method, SigningVersion.V4, cancellationToken));

    return new Uri(url);
  });

  #endregion

  #region Private Methods

  /// <summary>
  /// Monta os dados do objeto a partir da resposta do Google Cloud Storage.
  /// </summary>
  /// <param name="bucket">O bucket.</param>
  /// <param name="key">A chave do objeto.</param>
  /// <param name="source">O objeto devolvido pelo Google Cloud Storage.</param>
  /// <returns>Os dados do objeto.</returns>
  internal static StorageObjectDto ToDto(string bucket, string key, StorageObject source) => new()
  {
    Bucket = bucket,
    Key = key,
    Size = source.Size is ulong size ? (long)size : null,
    ContentType = source.ContentType,
    ETag = NormalizeETag(source.ETag),
    LastModified = source.UpdatedDateTimeOffset
  };

  #endregion
}
