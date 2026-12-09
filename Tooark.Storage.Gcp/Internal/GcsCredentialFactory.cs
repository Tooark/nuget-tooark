using Google.Apis.Auth.OAuth2;
using Tooark.Exceptions;
using Tooark.Storage.Gcp.Options;

namespace Tooark.Storage.Gcp.Internal;

/// <summary>
/// Carga da credencial do Google Cloud a partir das opções.
/// </summary>
internal static class GcsCredentialFactory
{
  #region Methods

  /// <summary>
  /// Carrega a credencial a partir das opções.
  /// </summary>
  /// <param name="options">As opções já validadas.</param>
  /// <returns>A credencial da conta de serviço, ou a do Application Default Credentials.</returns>
  /// <exception cref="InternalServerErrorException">
  /// Quando a chave informada não é de uma conta de serviço válida, ou quando não há chave nas opções nem credencial
  /// no ambiente.
  /// </exception>
  internal static GoogleCredential Create(GcpStorageOptions options)
  {
    // Sem chave nas opções, vale a credencial do ambiente
    if (string.IsNullOrWhiteSpace(options.CredentialsJson) && string.IsNullOrWhiteSpace(options.CredentialsPath))
    {
      try
      {
        return GoogleCredential.GetApplicationDefault();
      }
      catch (InvalidOperationException e)
      {
        throw new InternalServerErrorException("Options.Storage.Gcp.CredentialsUnavailable", e);
      }
    }

    try
    {
      // Só conta de serviço: carregar qualquer tipo de credencial de um JSON externo é o que o Google desaconselha
      var credential = string.IsNullOrWhiteSpace(options.CredentialsJson)
        ? CredentialFactory.FromFile<ServiceAccountCredential>(options.CredentialsPath!)
        : CredentialFactory.FromJson<ServiceAccountCredential>(options.CredentialsJson);

      return credential.ToGoogleCredential();
    }
    catch (Exception e)
    {
      // JSON malformado, tipo de credencial diferente ou chave privada ilegível: a biblioteca lança tipos variados,
      // inclusive do serializador que ela usa por dentro, e todos significam a mesma coisa aqui
      throw new InternalServerErrorException("Options.Storage.Gcp.CredentialsInvalid", e);
    }
  }

  #endregion
}
