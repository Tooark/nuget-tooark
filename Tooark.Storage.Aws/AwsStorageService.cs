using System.Net;
using Amazon.S3;
using Amazon.S3.Model;
using Amazon.S3.Transfer;
using Microsoft.Extensions.Options;
using Tooark.Storage.Aws.Internal;
using Tooark.Storage.Aws.Options;
using Tooark.Storage.Dtos;
using Tooark.Storage.Enums;

namespace Tooark.Storage.Aws;

/// <summary>
/// Serviço de storage sobre o Amazon S3 e serviços compatíveis.
/// </summary>
/// <remarks>
/// Recebe o <see cref="IAmazonS3"/> pronto: o registro do pacote monta o cliente a partir das opções, e a aplicação
/// que já registra o próprio cliente tem o dela usado.
/// </remarks>
/// <param name="client">O cliente do S3.</param>
/// <param name="options">As opções do storage na AWS.</param>
public sealed class AwsStorageService(IAmazonS3 client, IOptions<AwsStorageOptions> options) : StorageServiceBase(options.Value)
{
  #region Constants

  /// <summary>
  /// Bytes em um MiB.
  /// </summary>
  private const long BytesPerMegabyte = 1024 * 1024;

  #endregion

  #region Protected Methods

  /// <inheritdoc/>
  /// <remarks>
  /// Usa o envio em partes do AWS SDK (<see cref="TransferUtility"/>): abaixo do <c>UploadPartSizeMegabytes</c> das
  /// opções, o objeto sai num <c>PutObject</c>; a partir dele, e sempre que o stream não permite busca, sai em multipart
  /// com partes desse tamanho, e o SDK aborta o multipart se o envio falhar.
  /// </remarks>
  protected override Task<StorageObjectDto> UploadCoreAsync(
    string bucket,
    string key,
    Stream content,
    string? contentType,
    CancellationToken cancellationToken
  ) => S3Errors.Execute(async () =>
  {
    var settings = options.Value;
    var partSize = settings.UploadPartSizeMegabytes * BytesPerMegabyte;

    // O SDK mede o conteúdo a partir da posição atual e depois volta ao início: um stream fora do início sairia
    // cortado no multipart. O envio é sempre do stream inteiro, como no PutObject
    if (content.CanSeek && content.Position != 0)
    {
      content.Seek(0, SeekOrigin.Begin);
    }

    var request = new TransferUtilityUploadRequest
    {
      BucketName = bucket,
      Key = key,
      // O multipart de um stream sem busca o fecha ao terminar, mesmo com AutoCloseStream desligado
      InputStream = content.CanSeek ? content : new NonClosingStream(content),
      ContentType = contentType,
      PartSize = partSize,
      // O stream é de quem chamou, e o contrato diz que o serviço não o fecha
      AutoCloseStream = false
    };

    if (!string.IsNullOrWhiteSpace(settings.CacheControl))
    {
      request.Headers.CacheControl = settings.CacheControl.Trim();
    }

    // Abaixo do tamanho da parte, uma requisição só; a partir dele, multipart
    using var transfer = new TransferUtility(client, new TransferUtilityConfig { MinSizeBeforePartUpload = partSize });
    var response = await transfer.UploadWithResponseAsync(request, cancellationToken);

    return new StorageObjectDto
    {
      Bucket = bucket,
      Key = key,
      Size = content.CanSeek ? content.Length : null,
      ContentType = contentType,
      ETag = NormalizeETag(response.ETag)
    };
  });

  /// <inheritdoc/>
  protected override Task<Stream> DownloadCoreAsync(string bucket, string key, CancellationToken cancellationToken) =>
    S3Errors.Execute(async () =>
    {
      // Fechar o stream devolvido libera a resposta e a conexão
      var response = await client.GetObjectAsync(bucket, key, cancellationToken);

      return response.ResponseStream;
    });

  /// <inheritdoc/>
  protected override Task<bool> DeleteCoreAsync(string bucket, string key, CancellationToken cancellationToken) =>
    S3Errors.Execute(async () =>
    {
      // O S3 responde sucesso ao excluir um objeto que não existe: saber se ele existia custa uma consulta antes
      if (await GetInfoCoreAsync(bucket, key, cancellationToken) is null)
      {
        return false;
      }

      await client.DeleteObjectAsync(bucket, key, cancellationToken);

      return true;
    });

  /// <inheritdoc/>
  protected override Task<StorageObjectDto?> GetInfoCoreAsync(string bucket, string key, CancellationToken cancellationToken) =>
    S3Errors.Execute(async () =>
    {
      try
      {
        return ToDto(bucket, key, await client.GetObjectMetadataAsync(bucket, key, cancellationToken).ConfigureAwait(false));
      }
      catch (AmazonS3Exception e) when (e.StatusCode == HttpStatusCode.NotFound)
      {
        // A consulta de metadados não traz corpo, então objeto e bucket inexistentes chegam iguais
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
  ) => S3Errors.Execute(async () =>
  {
    var request = new GetPreSignedUrlRequest
    {
      BucketName = bucket,
      Key = key,
      Verb = access == ESignedUrlAccess.Write ? HttpVerb.PUT : HttpVerb.GET,
      Expires = DateTime.UtcNow.Add(expiration)
    };

    return new Uri(await client.GetPreSignedURLAsync(request));
  });

  #endregion

  #region Internal Methods

  /// <summary>
  /// Monta os dados do objeto a partir da consulta de metadados do S3.
  /// </summary>
  /// <param name="bucket">O bucket.</param>
  /// <param name="key">A chave do objeto.</param>
  /// <param name="response">A resposta da consulta de metadados.</param>
  /// <returns>Os dados do objeto.</returns>
  internal static StorageObjectDto ToDto(string bucket, string key, GetObjectMetadataResponse response) => new()
  {
    Bucket = bucket,
    Key = key,
    Size = response.Headers.ContentLength,
    ContentType = response.Headers.ContentType,
    ETag = NormalizeETag(response.ETag),
    LastModified = response.LastModified is DateTime modified ? new DateTimeOffset(modified.ToUniversalTime()) : null
  };

  #endregion
}
