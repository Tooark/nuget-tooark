using System.Net;
using Amazon.Runtime;
using Amazon.S3;
using Tooark.Exceptions;

namespace Tooark.Storage.Aws.Internal;

/// <summary>
/// Tradução das exceções do S3 para as do Tooark, comum ao storage e ao upload direto.
/// </summary>
internal static class S3Errors
{
  #region Constants

  /// <summary>
  /// Código do S3 para um multipart que não existe mais (concluído, abortado ou com outra chave).
  /// </summary>
  internal const string NoSuchUpload = "NoSuchUpload";

  #endregion

  #region Methods

  /// <summary>
  /// Indica se o erro é de um multipart que não existe mais.
  /// </summary>
  /// <param name="exception">O erro do S3.</param>
  /// <returns>Verdadeiro quando o upload não existe.</returns>
  internal static bool IsNoSuchUpload(AmazonS3Exception exception) =>
    exception.StatusCode == HttpStatusCode.NotFound && exception.ErrorCode == NoSuchUpload;

  /// <summary>
  /// Executa uma operação no S3, trocando as exceções do SDK pelas do Tooark.
  /// </summary>
  /// <typeparam name="T">O tipo do resultado.</typeparam>
  /// <param name="operation">A operação.</param>
  /// <returns>O resultado da operação.</returns>
  /// <exception cref="NotFoundException">Quando o objeto ou o upload não existe.</exception>
  /// <exception cref="BadRequestException">Quando as partes informadas na conclusão de um multipart não conferem.</exception>
  /// <exception cref="InternalServerErrorException">Quando o bucket não existe, o acesso é negado ou o S3 falha.</exception>
  internal static async Task<T> Execute<T>(Func<Task<T>> operation)
  {
    try
    {
      return await operation().ConfigureAwait(false);
    }
    catch (AmazonS3Exception e) when (e.StatusCode == HttpStatusCode.NotFound && e.ErrorCode == "NoSuchBucket")
    {
      throw new InternalServerErrorException("Storage.BucketNotFound", e);
    }
    catch (AmazonS3Exception e) when (IsNoSuchUpload(e))
    {
      throw new NotFoundException("Storage.UploadNotFound", e);
    }
    catch (AmazonS3Exception e) when (e.StatusCode == HttpStatusCode.NotFound)
    {
      throw new NotFoundException("Storage.ObjectNotFound", e);
    }
    catch (AmazonS3Exception e) when (e.StatusCode == HttpStatusCode.BadRequest &&
                                      e.ErrorCode is "InvalidPart" or "InvalidPartOrder" or "EntityTooSmall")
    {
      // Parte não recebida, ETag diferente, fora de ordem ou menor que 5 MiB sem ser a última
      throw new BadRequestException("Storage.UploadPartsInvalid", e);
    }
    catch (AmazonS3Exception e) when (e.StatusCode == HttpStatusCode.Forbidden)
    {
      throw new InternalServerErrorException("Storage.AccessDenied", e);
    }
    catch (Exception e) when (e is AmazonServiceException or AmazonClientException)
    {
      throw new InternalServerErrorException("Storage.OperationFailed", e);
    }
  }

  #endregion
}
