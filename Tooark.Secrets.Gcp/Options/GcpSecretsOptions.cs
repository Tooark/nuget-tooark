using Tooark.Exceptions;
using Tooark.Secrets.Options;

namespace Tooark.Secrets.Gcp.Options;

/// <summary>
/// Classe que representa as opções dos segredos no Google Cloud (Secret Manager e Parameter Manager).
/// </summary>
/// <remarks>
/// <para>
/// Lidas da seção <c>Secrets</c>, junto com as opções comuns. Os clientes são criados no primeiro uso; se a
/// aplicação já registrou o próprio <c>SecretManagerServiceClient</c>, ele é usado pelo <c>ISecretService</c>, e a
/// fonte de configuração continua com os clientes que ela mesma cria.
/// </para>
/// <para>
/// A credencial vem sempre do Application Default Credentials: a variável <c>GOOGLE_APPLICATION_CREDENTIALS</c>, o
/// <c>gcloud auth application-default login</c> ou a conta de serviço do Cloud Run, do GKE ou do Compute Engine. Sem
/// credencial no ambiente, a leitura do <c>ISecretService</c> lança <c>Options.Secrets.Gcp.CredentialsUnavailable</c>,
/// e a carga da configuração falha com esse erro na <c>InnerException</c>. A chave de acesso ao cofre não pode vir do
/// próprio cofre.
/// </para>
/// </remarks>
public class GcpSecretsOptions : SecretsOptions
{
  #region Properties

  /// <summary>
  /// ID do projeto do Google Cloud onde ficam os segredos e os parâmetros. Obrigatório.
  /// </summary>
  /// <remarks>
  /// Vale para a fonte de configuração e para o <c>ISecretService</c>, que só lê segredos deste projeto. Não é
  /// deduzido da credencial nem do ambiente: sem valor, a aplicação não sobe, com
  /// <c>Options.Secrets.Gcp.ProjectIdNotConfigured</c>.
  /// </remarks>
  public string? ProjectId { get; set; }

  /// <summary>
  /// Prefixo do nome dos segredos do Secret Manager carregados na configuração, como <c>arkuest-prod</c>. Padrão:
  /// nenhum, e nenhum segredo é carregado.
  /// </summary>
  /// <remarks>
  /// <para>
  /// O nome de um segredo no Google aceita só letras, dígitos, <c>_</c> e <c>-</c>, então os níveis usam
  /// <c>__</c>: o segredo <c>arkuest-prod__Storage__CredentialsJson</c> vira a chave <c>Storage:CredentialsJson</c>.
  /// O prefixo respeita o limite de um nível (<c>arkuest-prod</c> não pega <c>arkuest-production</c>) e diferencia
  /// maiúsculas de minúsculas. O segredo com o nome exato do prefixo só entra com
  /// <see cref="SecretsOptions.ExpandJson"/>.
  /// </para>
  /// <para>
  /// A carga lista todos os segredos do projeto e lê a versão <c>latest</c>, a criada por último, de cada um que passa
  /// pelo prefixo. Quando essa versão está desabilitada ou o segredo não tem versão, ele fica de fora, sem erro. Só a
  /// fonte de configuração usa o prefixo: o <c>ISecretService</c> lê qualquer segredo do projeto. A fonte exige
  /// <see cref="SecretsPrefix"/>, <see cref="ParametersPrefix"/> ou os dois; sem nenhum, a aplicação não sobe, com
  /// <c>Options.Secrets.SourceNotConfigured</c>.
  /// </para>
  /// </remarks>
  public string? SecretsPrefix { get; set; }

  /// <summary>
  /// Prefixo do nome dos parâmetros do Parameter Manager carregados na configuração. Padrão: nenhum, e nenhum
  /// parâmetro é carregado.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Só o local <c>global</c> é lido, e os níveis do nome usam <c>__</c>, como em <see cref="SecretsPrefix"/>. De cada
  /// parâmetro vale a versão habilitada criada por último, já renderizada: as referências a segredos do Secret
  /// Manager chegam resolvidas. Um parâmetro sem versão habilitada fica de fora.
  /// </para>
  /// <para>
  /// Um parâmetro cujo valor é um objeto JSON vira várias chaves com <see cref="SecretsOptions.ExpandJson"/>; um em
  /// YAML chega como texto. Quando um parâmetro e um segredo têm o mesmo nome relativo, o segredo vence. Os
  /// parâmetros só entram pela fonte de configuração: o <c>ISecretService</c> não os lê.
  /// </para>
  /// </remarks>
  public string? ParametersPrefix { get; set; }

  #endregion

  #region Validate

  /// <summary>
  /// Valida as opções.
  /// </summary>
  /// <exception cref="InternalServerErrorException">
  /// Quando o tempo limite ou o cache estão fora do intervalo, ou o projeto não foi informado.
  /// </exception>
  public override void Validate()
  {
    base.Validate();

    if (string.IsNullOrWhiteSpace(ProjectId))
    {
      throw new InternalServerErrorException("Options.Secrets.Gcp.ProjectIdNotConfigured");
    }
  }

  #endregion
}
