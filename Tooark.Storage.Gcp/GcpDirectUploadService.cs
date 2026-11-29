using System.Globalization;
using System.Net;
using Google;
using Google.Cloud.Storage.V1;
using Microsoft.Extensions.Options;
using Tooark.Exceptions;
using Tooark.Storage.Dtos;
using Tooark.Storage.Enums;
using Tooark.Storage.Gcp.Options;
using StorageObject = Google.Apis.Storage.v1.Data.Object;

namespace Tooark.Storage.Gcp;

/// <summary>
/// Serviço de upload direto do navegador ao Google Cloud Storage, no modo <c>Resumable</c>.
/// </summary>
/// <remarks>
/// <para>
/// O servidor abre a sessão resumível com a própria credencial, declarando o tamanho exato, o tipo, o
/// <c>Cache-Control</c> e a origem da página. O Google recusa um conteúdo de outro tamanho, e a sessão só responde com
/// os cabeçalhos de CORS à origem declarada. Abrir a sessão não exige que a credencial assine URLs.
/// </para>
/// <para>
/// O navegador envia os blocos em sequência na URI da sessão, e o último bloco cria o objeto. A sessão vale uma
/// semana; a URI dá acesso de escrita à chave sem outra credencial. O formulário é um POST assinado com política V4,
/// que precisa de uma credencial que assine, como as URLs assinadas.
/// </para>
/// </remarks>
public sealed class GcpDirectUploadService : DirectUploadServiceBase
{
  #region Constants

  /// <summary>
  /// Validade de uma sessão resumível no Google Cloud Storage, em dias.
  /// </summary>
  public const int SessionLifetimeDays = 7;

  /// <summary>
  /// Status com que o Google responde ao cancelamento de uma sessão resumível na API JSON.
  /// </summary>
  private const int SessionCancelledStatus = 499;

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

  #endregion

  #region Constructors

  /// <summary>
  /// Cria o serviço com o cliente e o assinador informados.
  /// </summary>
  /// <param name="client">O cliente do Google Cloud Storage.</param>
  /// <param name="signer">O assinador dos formulários.</param>
  /// <param name="options">As opções do storage no Google Cloud.</param>
  public GcpDirectUploadService(StorageClient client, UrlSigner signer, IOptions<GcpStorageOptions> options)
    : this(client, new Lazy<UrlSigner>(signer), options)
  {
  }

  /// <summary>
  /// Cria o serviço com o assinador criado no primeiro uso.
  /// </summary>
  /// <param name="client">O cliente do Google Cloud Storage.</param>
  /// <param name="signer">O assinador dos formulários, criado no primeiro uso.</param>
  /// <param name="options">As opções do storage no Google Cloud.</param>
  internal GcpDirectUploadService(StorageClient client, Lazy<UrlSigner> signer, IOptions<GcpStorageOptions> options)
    : base(options.Value)
  {
    _client = client;
    _signer = signer;
  }

  #endregion

  #region Protected Methods

  /// <inheritdoc/>
  /// <remarks>
  /// A validade pedida não se aplica: a sessão vale uma semana, prazo fixado pelo Google, e
  /// <see cref="DirectUploadSessionDto.ExpiresAt"/> reflete isso.
  /// </remarks>
  protected override Task<DirectUploadSessionDto> StartUploadCoreAsync(
    string bucket,
    string key,
    long size,
    string contentType,
    string? cacheControl,
    string? origin,
    TimeSpan expiration,
    CancellationToken cancellationToken
  ) => GcsErrors.Execute(async () =>
  {
    var destination = new StorageObject { Bucket = bucket, Name = key, ContentType = contentType, CacheControl = cacheControl };

    // Com o tamanho declarado, o Google recusa um conteúdo maior ou menor; com a origem, responde CORS só a ela
    var session = await _client.InitiateUploadSessionAsync(destination, size, new UploadObjectOptions { Origin = origin }, cancellationToken);

    return new DirectUploadSessionDto
    {
      Bucket = bucket,
      Key = key,
      Mode = EDirectUploadMode.Resumable,
      UploadId = session.AbsoluteUri,
      Size = size,
      ContentType = contentType,
      PartSize = UploadPartSizeBytes,
      SessionUri = session,
      ExpiresAt = DateTimeOffset.UtcNow.AddDays(SessionLifetimeDays)
    };
  });

  /// <inheritdoc/>
  /// <remarks>
  /// O último bloco já criou o objeto: as partes são ignoradas, e a conclusão confere que o objeto existe com o
  /// tamanho registrado. A conferência é pela chave e pelo tamanho, e não pela sessão: com uma chave nova a cada upload,
  /// um objeto antigo na mesma chave não passa pelo novo upload.
  /// </remarks>
  protected override Task<StorageObjectDto> CompleteUploadCoreAsync(
    string bucket,
    string key,
    string uploadId,
    long size,
    IReadOnlyList<UploadedPartDto> parts,
    CancellationToken cancellationToken
  ) => GcsErrors.Execute(async () =>
  {
    ValidateSessionUri(uploadId);

    StorageObject created;

    try
    {
      created = await _client.GetObjectAsync(bucket, key, cancellationToken: cancellationToken);
    }
    catch (GoogleApiException e) when (GcsErrors.IsObjectNotFound(e))
    {
      // Sem objeto, o navegador ainda não mandou o último bloco
      throw new BadRequestException("Storage.UploadIncomplete", e);
    }

    if (created.Size is not ulong received || (long)received != size)
    {
      throw new BadRequestException("Storage.UploadSizeMismatch");
    }

    return GcpStorageService.ToDto(bucket, key, created);
  });

  /// <inheritdoc/>
  /// <remarks>
  /// Cancela a sessão com um <c>DELETE</c> na URI dela, que só é enviado ao mesmo endereço do cliente do Google, para
  /// que a credencial do cliente não vá para outro host.
  /// </remarks>
  protected override Task<bool> AbortUploadCoreAsync(string bucket, string key, string uploadId, CancellationToken cancellationToken) =>
    GcsErrors.Execute(async () =>
    {
      var session = ValidateSessionUri(uploadId);

      using var request = new HttpRequestMessage(HttpMethod.Delete, session);
      using var response = await _client.Service.HttpClient.SendAsync(request, cancellationToken);

      return (int)response.StatusCode switch
      {
        // 499 na API JSON e 204 na API XML: a sessão foi cancelada
        SessionCancelledStatus or (int)HttpStatusCode.NoContent => true,
        // Já concluída, já cancelada ou vencida: não há o que descartar
        (int)HttpStatusCode.OK or (int)HttpStatusCode.Created or (int)HttpStatusCode.NotFound or (int)HttpStatusCode.Gone => false,
        _ => throw new InternalServerErrorException("Storage.OperationFailed")
      };
    });

  /// <inheritdoc/>
  protected override Task<UploadFormDto> CreateUploadFormCoreAsync(
    string bucket,
    string key,
    string contentType,
    long maxSize,
    string? cacheControl,
    TimeSpan expiration,
    CancellationToken cancellationToken
  ) => GcsErrors.Execute(async () =>
  {
    var signer = GcsErrors.ResolveSigner(_signer);

    var policy = UrlSigner.PostPolicy.ForBucketAndKey(bucket, key);
    policy.SetField(UrlSigner.PostPolicyStandardElement.ContentType, contentType);
    policy.SetRange(UrlSigner.PostPolicyStandardElement.ContentLength, 1L, maxSize);

    if (cacheControl is not null)
    {
      policy.SetField(UrlSigner.PostPolicyStandardElement.CacheControl, cacheControl);
    }

    var expiresAt = DateTimeOffset.UtcNow.Add(expiration);
    var signed = await signer.SignAsync(policy, UrlSigner.Options.FromExpiration(expiresAt), cancellationToken);

    return new UploadFormDto
    {
      Url = signed.PostUrl,
      // O Google nomeia os campos em minúsculas; os nomes dos campos do POST não diferenciam maiúsculas, e a consulta
      // também não
      Fields = signed.Fields.ToDictionary(
        field => field.Key,
        field => Convert.ToString(field.Value, CultureInfo.InvariantCulture) ?? string.Empty,
        StringComparer.OrdinalIgnoreCase),
      MaxSize = maxSize,
      ExpiresAt = expiresAt
    };
  });

  #endregion

  #region Private Methods

  /// <summary>
  /// Confere que o identificador é a URI de uma sessão resumível do mesmo endereço do cliente do Google.
  /// </summary>
  /// <remarks>
  /// O identificador pode vir de fora da aplicação. Aceitar outro host faria o servidor enviar uma requisição, com a
  /// credencial do cliente, para um endereço escolhido por terceiros.
  /// </remarks>
  /// <param name="uploadId">O identificador do upload.</param>
  /// <returns>A URI da sessão.</returns>
  /// <exception cref="BadRequestException">Quando o identificador não é uma URI de sessão do mesmo endereço.</exception>
  private Uri ValidateSessionUri(string uploadId)
  {
    var service = new Uri(_client.Service.BaseUri);

    if (!Uri.TryCreate(uploadId, UriKind.Absolute, out var session) ||
        session.Scheme != service.Scheme ||
        !string.Equals(session.Host, service.Host, StringComparison.OrdinalIgnoreCase) ||
        session.Port != service.Port ||
        !session.Query.Contains("upload_id=", StringComparison.Ordinal))
    {
      throw new BadRequestException("Storage.UploadIdInvalid");
    }

    return session;
  }

  #endregion
}
