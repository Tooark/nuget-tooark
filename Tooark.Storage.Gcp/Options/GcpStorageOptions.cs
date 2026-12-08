using Tooark.Exceptions;
using Tooark.Storage.Options;

namespace Tooark.Storage.Gcp.Options;

/// <summary>
/// Classe que representa as opções do storage no Google Cloud Storage.
/// </summary>
/// <remarks>
/// <para>
/// Lidas da seção <c>Storage</c>, junto com as opções comuns, e conferidas no início da aplicação, com as opções
/// finais. A credencial é carregada delas no primeiro uso do storage e fica guardada, e serve às operações e à assinatura das URLs; a carga que falha não fica
/// guardada, e o uso seguinte tenta de novo. Se a aplicação já registrou o
/// próprio <c>StorageClient</c>, ele é usado nas operações, e a credencial das opções vale só para assinar URLs.
/// </para>
/// <para>
/// Sem <see cref="CredentialsJson"/> e <see cref="CredentialsPath"/>, a credencial vem do Application Default
/// Credentials: a variável <c>GOOGLE_APPLICATION_CREDENTIALS</c>, o <c>gcloud auth application-default login</c> ou a
/// conta de serviço do Cloud Run, do GKE ou do Compute Engine. É o caminho recomendado em produção, porque não deixa
/// chave na configuração. Sem credencial no ambiente, o primeiro uso lança
/// <c>Options.Storage.Gcp.CredentialsUnavailable</c>.
/// </para>
/// </remarks>
public class GcpStorageOptions : StorageOptions
{
  #region Properties

  /// <summary>
  /// Conteúdo, em JSON, da chave de uma conta de serviço. Padrão: nenhum, e a credencial vem do Application Default
  /// Credentials.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Para quando um cofre de segredos entrega a chave como texto, como o <c>Tooark.Secrets</c> na chave
  /// <c>Storage:CredentialsJson</c>. Com ela, as operações usam essa conta de serviço e as URLs são assinadas
  /// localmente, com a chave privada.
  /// </para>
  /// <para>
  /// Só chave de conta de serviço é aceita. O conteúdo só é lido no primeiro uso do storage: um JSON malformado ou de
  /// outro tipo de credencial não impede a aplicação de subir, e o primeiro uso lança
  /// <c>Options.Storage.Gcp.CredentialsInvalid</c>. Junto com <see cref="CredentialsPath"/>, impede a aplicação de
  /// subir, com <c>Options.Storage.Gcp.CredentialsAmbiguous</c>.
  /// </para>
  /// </remarks>
  public string? CredentialsJson { get; set; }

  /// <summary>
  /// Caminho do arquivo com a chave de uma conta de serviço. Padrão: nenhum, e a credencial vem do Application Default
  /// Credentials.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Para uma chave entregue como arquivo, como um volume de segredo montado no contêiner. Tem o mesmo efeito de
  /// <see cref="CredentialsJson"/>, e só chave de conta de serviço é aceita. Um caminho relativo parte do diretório de
  /// trabalho do processo.
  /// </para>
  /// <para>
  /// O arquivo precisa existir no início da aplicação; sem ele, a aplicação não sobe, com
  /// <c>Options.Storage.Gcp.CredentialsNotFound;{caminho}</c>. O conteúdo é lido no primeiro uso e fica guardado: um
  /// arquivo trocado depois disso só vale com a aplicação reiniciada. Um conteúdo inválido lança
  /// <c>Options.Storage.Gcp.CredentialsInvalid</c>. Junto com <see cref="CredentialsJson"/>, impede a aplicação de
  /// subir, com <c>Options.Storage.Gcp.CredentialsAmbiguous</c>.
  /// </para>
  /// </remarks>
  public string? CredentialsPath { get; set; }

  #endregion

  #region Validate

  /// <summary>
  /// Valida as opções.
  /// </summary>
  /// <exception cref="InternalServerErrorException">
  /// Quando as duas formas de credencial foram informadas ou quando o arquivo de chave não existe.
  /// </exception>
  public override void Validate()
  {
    base.Validate();

    var hasJson = !string.IsNullOrWhiteSpace(CredentialsJson);
    var hasPath = !string.IsNullOrWhiteSpace(CredentialsPath);

    // Com as duas, não há como saber qual identidade a aplicação pretendia usar
    if (hasJson && hasPath)
    {
      throw new InternalServerErrorException("Options.Storage.Gcp.CredentialsAmbiguous");
    }

    if (hasPath && !File.Exists(CredentialsPath))
    {
      throw new InternalServerErrorException($"Options.Storage.Gcp.CredentialsNotFound;{CredentialsPath}");
    }
  }

  #endregion
}
