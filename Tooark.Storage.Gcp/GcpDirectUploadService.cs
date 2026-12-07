using System.Globalization;
using System.Net;
using Google;
using Google.Cloud.Storage.V1;
using Microsoft.Extensions.Options;
using Tooark.Exceptions;
using Tooark.Storage.Dtos;
using Tooark.Storage.Enums;
using Tooark.Storage.Gcp.Internal;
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

  /// <summary>
  /// Status com que o Google responde à consulta de uma sessão resumível que ainda não recebeu todo o conteúdo.
  /// </summary>
  private const int ResumeIncompleteStatus = 308;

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
    var session = await _client.InitiateUploadSessionAsync(destination, size, new UploadObjectOptions { Origin = origin }, cancellationToken).ConfigureAwait(false);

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
  /// <para>
  /// O último bloco já criou o objeto: as partes são ignoradas. A conclusão pergunta à própria sessão se ela terminou,
  /// com um <c>PUT</c> vazio e <c>Content-Range: bytes */*</c> na URI dela, enviado só ao mesmo endereço do cliente do
  /// Google: o objeto conferido é o que esta sessão criou, e não outro que já estivesse na chave.
  /// </para>
  /// <para>
  /// A sessão terminada responde com o objeto, que precisa ter o bucket, a chave e o tamanho registrados; em seguida, o
  /// objeto atual da chave precisa ser a mesma geração, para que um objeto apagado ou trocado depois não volte como se
  /// fosse este upload.
  /// </para>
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
    var session = ValidateSessionUri(uploadId, bucket, key);
    var uploaded = await QuerySessionAsync(session, cancellationToken).ConfigureAwait(false);

    // A sessão é de outro objeto: o identificador não pertence a esta chave
    if (!string.Equals(uploaded.Bucket, bucket, StringComparison.Ordinal) || !string.Equals(uploaded.Name, key, StringComparison.Ordinal))
    {
      throw new BadRequestException("Storage.UploadIdInvalid");
    }

    if (uploaded.Size is not ulong received || (long)received != size)
    {
      throw new BadRequestException("Storage.UploadSizeMismatch");
    }

    StorageObject current;

    try
    {
      current = await _client.GetObjectAsync(bucket, key, cancellationToken: cancellationToken).ConfigureAwait(false);
    }
    catch (GoogleApiException e) when (GcsErrors.IsObjectNotFound(e))
    {
      // Concluído e apagado depois: não há mais o objeto deste upload
      throw new NotFoundException("Storage.UploadNotFound", e);
    }

    // Outro envio gravou a chave depois desta sessão: o objeto atual não é o deste upload
    if (current.Generation is null || current.Generation != uploaded.Generation)
    {
      throw new NotFoundException("Storage.UploadNotFound");
    }

    return GcpStorageService.ToDto(bucket, key, current);
  });

  /// <inheritdoc/>
  /// <remarks>
  /// Cancela a sessão com um <c>DELETE</c> na URI dela, que só é enviado ao caminho de upload do bucket da chamada, no
  /// mesmo endereço do cliente do Google: a credencial do cliente não vai para outro host nem alcança outro objeto. A
  /// URI da sessão já é a credencial dela no Google, que a cancela para quem a tiver, sem outra autenticação.
  /// </remarks>
  protected override Task<bool> AbortUploadCoreAsync(string bucket, string key, string uploadId, CancellationToken cancellationToken) =>
    GcsErrors.Execute(async () =>
    {
      var session = ValidateSessionUri(uploadId, bucket, key);

      using var request = new HttpRequestMessage(HttpMethod.Delete, session);
      using var response = await _client.Service.HttpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);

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
    var signed = await GcsErrors.Sign(() => signer.SignAsync(policy, UrlSigner.Options.FromExpiration(expiresAt), cancellationToken)).ConfigureAwait(false);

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
  /// Pergunta à sessão resumível se o upload terminou e devolve o objeto que ela criou.
  /// </summary>
  /// <param name="session">A URI da sessão, já conferida.</param>
  /// <param name="cancellationToken">Token de cancelamento.</param>
  /// <returns>O objeto criado pela sessão.</returns>
  /// <exception cref="BadRequestException">Quando a sessão ainda não recebeu todo o conteúdo.</exception>
  /// <exception cref="NotFoundException">Quando a sessão foi cancelada ou venceu.</exception>
  /// <exception cref="InternalServerErrorException">Quando o Google responde de outro jeito.</exception>
  private async Task<StorageObject> QuerySessionAsync(Uri session, CancellationToken cancellationToken)
  {
    using var request = new HttpRequestMessage(HttpMethod.Put, session) { Content = new ByteArrayContent([]) };
    request.Content.Headers.TryAddWithoutValidation("Content-Range", "bytes */*");

    using var response = await _client.Service.HttpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);

    switch ((int)response.StatusCode)
    {
      case (int)HttpStatusCode.OK or (int)HttpStatusCode.Created:
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        try
        {
          return _client.Service.Serializer.Deserialize<StorageObject>(body)
            ?? throw new InternalServerErrorException("Storage.OperationFailed");
        }
        catch (Newtonsoft.Json.JsonException e)
        {
          throw new InternalServerErrorException("Storage.OperationFailed", e);
        }

      case ResumeIncompleteStatus:
        // O navegador ainda não mandou o último bloco
        throw new BadRequestException("Storage.UploadIncomplete");

      case (int)HttpStatusCode.NotFound or (int)HttpStatusCode.Gone:
        // Cancelada ou vencida: a sessão não existe mais
        throw new NotFoundException("Storage.UploadNotFound");

      default:
        throw new InternalServerErrorException("Storage.OperationFailed");
    }
  }

  /// <summary>
  /// Confere que o identificador é a URI de uma sessão resumível deste bucket, no mesmo endereço do cliente do Google.
  /// </summary>
  /// <remarks>
  /// <para>
  /// O identificador pode vir de fora da aplicação, e o servidor envia a requisição com a credencial do cliente. Aceitar
  /// outro host mandaria a credencial a um endereço escolhido por terceiros; aceitar outro caminho no mesmo host faria o
  /// servidor apagar ou tocar um objeto qualquer (<c>/storage/v1/b/outro/o/arquivo</c>). Só passa o caminho de upload do
  /// bucket da chamada, com o <c>upload_id</c> como parâmetro de verdade.
  /// </para>
  /// <para>
  /// A URI da sessão não traz a chave quando o Google a recebe no corpo da abertura; quando traz (<c>name</c>), ela
  /// precisa ser a da chamada. A conclusão confere a chave pelo objeto que a sessão criou.
  /// </para>
  /// </remarks>
  /// <param name="uploadId">O identificador do upload.</param>
  /// <param name="bucket">O bucket da chamada.</param>
  /// <param name="key">A chave da chamada.</param>
  /// <returns>A URI da sessão.</returns>
  /// <exception cref="BadRequestException">Quando o identificador não é uma URI de sessão deste bucket e desta chave.</exception>
  private Uri ValidateSessionUri(string uploadId, string bucket, string key)
  {
    var service = new Uri(_client.Service.BaseUri);

    if (!Uri.TryCreate(uploadId, UriKind.Absolute, out var session) ||
        session.Scheme != service.Scheme ||
        !string.Equals(session.Host, service.Host, StringComparison.OrdinalIgnoreCase) ||
        session.Port != service.Port ||
        session.UserInfo.Length > 0 ||
        session.Fragment.Length > 0)
    {
      throw new BadRequestException("Storage.UploadIdInvalid");
    }

    // O caminho de upload do bucket: o da API com /upload na frente (/upload/storage/v1/b/{bucket}/o)
    var expected = $"/upload{service.AbsolutePath.TrimEnd('/')}/b/{bucket}/o";

    if (!string.Equals(Uri.UnescapeDataString(session.AbsolutePath), expected, StringComparison.Ordinal))
    {
      throw new BadRequestException("Storage.UploadIdInvalid");
    }

    string? id = null;
    string? name = null;

    foreach (var pair in session.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
    {
      var parts = pair.Split('=', 2);
      var value = parts.Length == 2 ? Uri.UnescapeDataString(parts[1].Replace('+', ' ')) : string.Empty;

      if (parts[0] == "upload_id")
      {
        id = value;
      }
      else if (parts[0] == "name")
      {
        name = value;
      }
    }

    if (string.IsNullOrEmpty(id) || (name is not null && !string.Equals(name, key, StringComparison.Ordinal)))
    {
      throw new BadRequestException("Storage.UploadIdInvalid");
    }

    return session;
  }

  #endregion
}
