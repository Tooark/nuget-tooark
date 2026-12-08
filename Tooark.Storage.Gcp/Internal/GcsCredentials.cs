using Google.Apis.Auth.OAuth2;
using Google.Cloud.Storage.V1;
using Microsoft.Extensions.Options;
using Tooark.Storage.Gcp.Options;

namespace Tooark.Storage.Gcp.Internal;

/// <summary>
/// Credencial e assinador do storage no Google Cloud, montados a partir das opções finais.
/// </summary>
/// <remarks>
/// As opções finais incluem um <c>services.Configure&lt;GcpStorageOptions&gt;</c> ou <c>PostConfigure</c> da aplicação,
/// que pode informar a chave lida de um cofre. O cliente e os dois serviços usam a mesma instância, registrada como
/// singleton.
/// </remarks>
internal sealed class GcsCredentials
{
  #region Constructors

  /// <summary>
  /// Prepara a credencial e o assinador, que só são lidos no primeiro uso.
  /// </summary>
  /// <param name="options">Opções do storage.</param>
  public GcsCredentials(IOptions<GcpStorageOptions> options)
  {
    // O Application Default Credentials consulta o ambiente. A leitura que falha não fica guardada (um arquivo ainda
    // não montado, o servidor de metadados fora): o uso seguinte tenta de novo
    Credential = new(() => GcsCredentialFactory.Create(options.Value), LazyThreadSafetyMode.PublicationOnly);

    // O assinador também é criado no primeiro uso, porque nem toda credencial assina
    Signer = new(() => UrlSigner.FromCredential(Credential.Value), LazyThreadSafetyMode.PublicationOnly);
  }

  #endregion

  #region Properties

  /// <summary>
  /// Credencial lida no primeiro uso.
  /// </summary>
  internal Lazy<GoogleCredential> Credential { get; }

  /// <summary>
  /// Assinador de URLs e formulários, criado no primeiro uso.
  /// </summary>
  internal Lazy<UrlSigner> Signer { get; }

  #endregion
}
