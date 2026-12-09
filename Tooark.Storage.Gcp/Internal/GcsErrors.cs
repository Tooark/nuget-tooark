using System.Net;
using Google;
using Google.Cloud.Storage.V1;
using Tooark.Exceptions;

namespace Tooark.Storage.Gcp.Internal;

/// <summary>
/// Tradução das exceções do Google Cloud Storage para as do Tooark, comum ao storage e ao upload direto.
/// </summary>
internal static class GcsErrors
{
  #region Methods

  /// <summary>
  /// Indica se o erro é de objeto inexistente, e não de bucket inexistente.
  /// </summary>
  /// <remarks>
  /// O Google Cloud Storage responde 404 para os dois; só a mensagem os diferencia.
  /// </remarks>
  /// <param name="exception">O erro do Google Cloud Storage.</param>
  /// <returns>Verdadeiro quando o objeto não existe.</returns>
  internal static bool IsObjectNotFound(GoogleApiException exception) =>
    exception.HttpStatusCode == HttpStatusCode.NotFound && !IsBucketNotFound(exception);

  /// <summary>
  /// Indica se o erro é de bucket inexistente.
  /// </summary>
  /// <param name="exception">O erro do Google Cloud Storage.</param>
  /// <returns>Verdadeiro quando o bucket não existe.</returns>
  internal static bool IsBucketNotFound(GoogleApiException exception) =>
    exception.HttpStatusCode == HttpStatusCode.NotFound &&
    (exception.Error?.Message ?? exception.Message).Contains("bucket does not exist", StringComparison.OrdinalIgnoreCase);

  /// <summary>
  /// Obtém o assinador de URLs, criado no primeiro uso.
  /// </summary>
  /// <param name="signer">O assinador, criado no primeiro uso.</param>
  /// <returns>O assinador.</returns>
  /// <exception cref="InternalServerErrorException">Quando a credencial não assina.</exception>
  internal static UrlSigner ResolveSigner(Lazy<UrlSigner> signer)
  {
    try
    {
      return signer.Value;
    }
    catch (Exception e) when (e is InvalidOperationException or ArgumentException or NotSupportedException)
    {
      // A credencial resolvida não tem chave para assinar nem permissão para pedir a assinatura ao IAM
      throw new InternalServerErrorException("Storage.SigningNotSupported", e);
    }
  }

  /// <summary>
  /// Pede uma assinatura, trocando a recusa do IAM pela chave de mensagem da assinatura.
  /// </summary>
  /// <remarks>
  /// Assinar não chama o Cloud Storage: com a conta de serviço do ambiente, a assinatura é pedida à API IAM Service
  /// Account Credentials (<c>signBlob</c>). Sem o papel Service Account Token Creator, ou com a API desligada, o IAM
  /// recusa o pedido, e a falha é da assinatura, e não de acesso ao bucket.
  /// </remarks>
  /// <typeparam name="T">O tipo do resultado.</typeparam>
  /// <param name="sign">O pedido de assinatura.</param>
  /// <returns>O resultado assinado.</returns>
  /// <exception cref="InternalServerErrorException">Quando o IAM recusa a assinatura.</exception>
  internal static async Task<T> Sign<T>(Func<Task<T>> sign)
  {
    try
    {
      return await sign().ConfigureAwait(false);
    }
    catch (GoogleApiException e) when (e.HttpStatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized or HttpStatusCode.NotFound)
    {
      throw new InternalServerErrorException("Storage.SigningNotSupported", e);
    }
  }

  /// <summary>
  /// Executa uma operação no Google Cloud Storage, trocando as exceções do SDK pelas do Tooark.
  /// </summary>
  /// <typeparam name="T">O tipo do resultado.</typeparam>
  /// <param name="operation">A operação.</param>
  /// <returns>O resultado da operação.</returns>
  /// <exception cref="NotFoundException">Quando o objeto não existe.</exception>
  /// <exception cref="InternalServerErrorException">Quando o bucket não existe, o acesso é negado ou o serviço falha.</exception>
  internal static async Task<T> Execute<T>(Func<Task<T>> operation)
  {
    try
    {
      return await operation().ConfigureAwait(false);
    }
    catch (GoogleApiException e) when (IsBucketNotFound(e))
    {
      throw new InternalServerErrorException("Storage.BucketNotFound", e);
    }
    catch (GoogleApiException e) when (e.HttpStatusCode == HttpStatusCode.NotFound)
    {
      throw new NotFoundException("Storage.ObjectNotFound", e);
    }
    catch (GoogleApiException e) when (e.HttpStatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
    {
      throw new InternalServerErrorException("Storage.AccessDenied", e);
    }
    catch (Exception e) when (e is GoogleApiException or HttpRequestException)
    {
      throw new InternalServerErrorException("Storage.OperationFailed", e);
    }
  }

  #endregion
}
