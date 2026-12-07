using System.Globalization;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Options;
using Tooark.Exceptions;
using Tooark.Storage.Aws.Internal;
using Tooark.Storage.Aws.Options;
using Tooark.Storage.Dtos;
using Tooark.Storage.Enums;

namespace Tooark.Storage.Aws;

/// <summary>
/// Serviço de upload direto do navegador ao Amazon S3 e aos serviços compatíveis, no modo <c>Parts</c>.
/// </summary>
/// <remarks>
/// <para>
/// A sessão é um multipart do S3: o serviço o cria com o tipo e o <c>Cache-Control</c> pedidos e assina uma URL de
/// <c>UploadPart</c> por parte. O navegador envia as partes e devolve os ETags, e a conclusão confere as partes com
/// as que o S3 recebeu (<c>ListParts</c>) antes de juntá-las: as URLs não limitam o tamanho de cada parte, então é a
/// conclusão que impede um objeto maior que o registrado.
/// </para>
/// <para>
/// O formulário é um POST assinado do S3, com o tamanho, o tipo e o <c>Cache-Control</c> na política. Serviços
/// compatíveis podem não aceitar o POST, como o Cloudflare R2; o multipart funciona neles com <c>ServiceUrl</c> e
/// <c>ForcePathStyle</c>.
/// </para>
/// </remarks>
/// <param name="client">O cliente do S3.</param>
/// <param name="options">As opções do storage na AWS.</param>
public sealed class AwsDirectUploadService(IAmazonS3 client, IOptions<AwsStorageOptions> options)
  : DirectUploadServiceBase(options.Value)
{
  #region Constants

  /// <summary>
  /// Maior número de partes de um multipart no S3.
  /// </summary>
  public const int MaxParts = 10_000;

  /// <summary>
  /// Maior arquivo aceito num POST do S3, em bytes: 5 GiB, o limite do envio numa requisição.
  /// </summary>
  public const long MaxFormSize = 5L * 1024 * 1024 * 1024;

  /// <summary>
  /// Bytes em um MiB.
  /// </summary>
  private const long BytesPerMegabyte = 1024 * 1024;

  #endregion

  #region Protected Methods

  /// <inheritdoc/>
  protected override Task<DirectUploadSessionDto> StartUploadCoreAsync(
    string bucket,
    string key,
    long size,
    string contentType,
    string? cacheControl,
    string? origin,
    TimeSpan expiration,
    CancellationToken cancellationToken
  ) => S3Errors.Execute(async () =>
  {
    // O tipo e o Cache-Control ficam no multipart: o navegador não os escolhe ao enviar as partes
    var initiate = new InitiateMultipartUploadRequest { BucketName = bucket, Key = key, ContentType = contentType };

    if (cacheControl is not null)
    {
      initiate.Headers.CacheControl = cacheControl;
    }

    var created = await client.InitiateMultipartUploadAsync(initiate, cancellationToken);
    var partSize = PartSizeFor(size);
    var expiresAt = DateTime.UtcNow.Add(expiration);

    try
    {
      var parts = new List<DirectUploadPartDto>();

      for (var (number, offset) = (1, 0L); offset < size; number++, offset += partSize)
      {
        var url = await client.GetPreSignedURLAsync(new GetPreSignedUrlRequest
        {
          BucketName = bucket,
          Key = key,
          Verb = HttpVerb.PUT,
          UploadId = created.UploadId,
          PartNumber = number,
          Expires = expiresAt
        });

        parts.Add(new DirectUploadPartDto
        {
          PartNumber = number,
          Offset = offset,
          Size = Math.Min(partSize, size - offset),
          Url = new Uri(url)
        });
      }

      return new DirectUploadSessionDto
      {
        Bucket = bucket,
        Key = key,
        Mode = EDirectUploadMode.Parts,
        UploadId = created.UploadId,
        Size = size,
        ContentType = contentType,
        PartSize = partSize,
        Parts = parts,
        ExpiresAt = new DateTimeOffset(expiresAt, TimeSpan.Zero)
      };
    }
    catch
    {
      // Sem as URLs, a sessão não serve a ninguém, e o multipart aberto seria cobrado até um abort
      await AbortQuietlyAsync(bucket, key, created.UploadId);
      throw;
    }
  });

  /// <inheritdoc/>
  protected override Task<StorageObjectDto> CompleteUploadCoreAsync(
    string bucket,
    string key,
    string uploadId,
    long size,
    IReadOnlyList<UploadedPartDto> parts,
    CancellationToken cancellationToken
  ) => S3Errors.Execute(async () =>
  {
    if (parts.Count == 0)
    {
      throw new BadRequestException("Storage.UploadIncomplete");
    }

    // O que vale é o que o S3 recebeu: as URLs das partes não limitam o tamanho de cada uma
    var received = await ListPartsAsync(bucket, key, uploadId, cancellationToken);
    var total = 0L;
    var etags = new List<PartETag>(parts.Count);

    foreach (var part in parts.OrderBy(p => p.PartNumber))
    {
      if (!received.TryGetValue(part.PartNumber, out var detail) ||
          !string.Equals(NormalizeETag(detail.ETag), NormalizeETag(part.ETag), StringComparison.Ordinal))
      {
        throw new BadRequestException("Storage.UploadPartsInvalid");
      }

      total += detail.Size ?? 0;
      etags.Add(new PartETag(part.PartNumber, detail.ETag));
    }

    // Menos bytes: falta enviar partes, e o upload ainda pode terminar. Mais bytes: o navegador mandou além do pedido
    if (total < size)
    {
      throw new BadRequestException("Storage.UploadIncomplete");
    }

    if (total != size)
    {
      throw new BadRequestException("Storage.UploadSizeMismatch");
    }

    await client.CompleteMultipartUploadAsync(new CompleteMultipartUploadRequest
    {
      BucketName = bucket,
      Key = key,
      UploadId = uploadId,
      PartETags = etags
    }, cancellationToken);

    var metadata = await client.GetObjectMetadataAsync(bucket, key, cancellationToken);

    return new StorageObjectDto
    {
      Bucket = bucket,
      Key = key,
      Size = metadata.Headers.ContentLength,
      ContentType = metadata.Headers.ContentType,
      ETag = NormalizeETag(metadata.ETag),
      LastModified = metadata.LastModified is DateTime modified ? new DateTimeOffset(modified.ToUniversalTime()) : null
    };
  });

  /// <inheritdoc/>
  protected override Task<bool> AbortUploadCoreAsync(string bucket, string key, string uploadId, CancellationToken cancellationToken) =>
    S3Errors.Execute(async () =>
    {
      try
      {
        await client.AbortMultipartUploadAsync(new AbortMultipartUploadRequest
        {
          BucketName = bucket,
          Key = key,
          UploadId = uploadId
        }, cancellationToken);

        return true;
      }
      catch (AmazonS3Exception e) when (S3Errors.IsNoSuchUpload(e))
      {
        // Já concluído, abortado ou com outra chave: não há o que descartar
        return false;
      }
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
  ) => S3Errors.Execute(async () =>
  {
    // O S3 recusa um POST acima de 5 GiB: um limite maior na política não teria efeito
    var limit = Math.Min(maxSize, MaxFormSize);
    var expiresAt = DateTime.UtcNow.Add(expiration);

    var fields = new Dictionary<string, string> { ["Content-Type"] = contentType };
    var conditions = new List<S3PostCondition>
    {
      S3PostCondition.ExactMatch("Content-Type", contentType),
      S3PostCondition.ContentLengthRange(1, limit)
    };

    if (cacheControl is not null)
    {
      fields["Cache-Control"] = cacheControl;
      conditions.Add(S3PostCondition.ExactMatch("Cache-Control", cacheControl));
    }

    var response = await client.CreatePresignedPostAsync(new CreatePresignedPostRequest
    {
      BucketName = bucket,
      Key = key,
      Expires = expiresAt,
      Fields = fields,
      Conditions = conditions
    });

    return new UploadFormDto
    {
      Url = new Uri(response.Url),
      // Os nomes dos campos do POST não diferenciam maiúsculas, e a consulta também não
      Fields = new Dictionary<string, string>(response.Fields, StringComparer.OrdinalIgnoreCase),
      MaxSize = limit,
      ExpiresAt = new DateTimeOffset(expiresAt, TimeSpan.Zero)
    };
  });

  #endregion

  #region Private Methods

  /// <summary>
  /// Calcula o tamanho das partes de um arquivo.
  /// </summary>
  /// <remarks>
  /// Parte do tamanho das opções e sobe, em MiB inteiros, quando o arquivo passaria de 10.000 partes.
  /// </remarks>
  /// <param name="size">O tamanho do arquivo.</param>
  /// <returns>O tamanho de cada parte, menos a última.</returns>
  private long PartSizeFor(long size)
  {
    var minimum = (size + MaxParts - 1) / MaxParts;
    var rounded = (minimum + BytesPerMegabyte - 1) / BytesPerMegabyte * BytesPerMegabyte;

    return Math.Max(UploadPartSizeBytes, rounded);
  }

  /// <summary>
  /// Lista as partes que o S3 recebeu, percorrendo todas as páginas.
  /// </summary>
  /// <param name="bucket">O bucket.</param>
  /// <param name="key">A chave.</param>
  /// <param name="uploadId">O identificador do multipart.</param>
  /// <param name="cancellationToken">Token de cancelamento.</param>
  /// <returns>As partes recebidas, pelo número.</returns>
  private async Task<Dictionary<int, PartDetail>> ListPartsAsync(string bucket, string key, string uploadId, CancellationToken cancellationToken)
  {
    var received = new Dictionary<int, PartDetail>();
    string? marker = null;
    ListPartsResponse page;

    do
    {
      page = await client.ListPartsAsync(new ListPartsRequest
      {
        BucketName = bucket,
        Key = key,
        UploadId = uploadId,
        PartNumberMarker = marker
      }, cancellationToken);

      foreach (var part in page.Parts ?? [])
      {
        if (part.PartNumber is int number)
        {
          received[number] = part;
        }
      }

      marker = page.NextPartNumberMarker is int next ? next.ToString(CultureInfo.InvariantCulture) : null;
    }
    while (page.IsTruncated == true && marker is not null);

    return received;
  }

  /// <summary>
  /// Aborta o multipart sem deixar uma falha do abort esconder a falha original.
  /// </summary>
  /// <param name="bucket">O bucket.</param>
  /// <param name="key">A chave.</param>
  /// <param name="uploadId">O identificador do multipart.</param>
  /// <returns>A tarefa do abort.</returns>
  private async Task AbortQuietlyAsync(string bucket, string key, string uploadId)
  {
    try
    {
      await client.AbortMultipartUploadAsync(new AbortMultipartUploadRequest
      {
        BucketName = bucket,
        Key = key,
        UploadId = uploadId
      });
    }
    catch (Exception e) when (e is AmazonS3Exception or Amazon.Runtime.AmazonClientException)
    {
      // A falha original é a que importa; o multipart esquecido sai pela regra de ciclo de vida do bucket
    }
  }

  #endregion
}
