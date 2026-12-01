using Tooark.Exceptions;
using Tooark.Storage.Options;

namespace Tooark.Storage.Aws.Options;

/// <summary>
/// Classe que representa as opções do storage na AWS (Amazon S3 e serviços compatíveis).
/// </summary>
/// <remarks>
/// <para>
/// Lidas da seção <c>Storage</c>, junto com as opções comuns, e validadas no registro: uma combinação inválida impede
/// a aplicação de subir. Região, credenciais, endereço e <see cref="ForcePathStyle"/> montam o cliente do S3; se a
/// aplicação já registrou o próprio <c>IAmazonS3</c>, ele é usado e essas opções não se aplicam.
/// </para>
/// <para>
/// Sem <see cref="AccessKey"/> e <see cref="SecretKey"/>, as credenciais vêm da cadeia da AWS, nesta ordem: as
/// variáveis <c>AWS_ACCESS_KEY_ID</c> e <c>AWS_SECRET_ACCESS_KEY</c>, o web identity do EKS (IRSA), o perfil da AWS
/// em uso, as credenciais do contêiner (role da tarefa no ECS ou EKS Pod Identity) e o perfil da instância no EC2. É
/// o caminho recomendado em produção: nenhuma chave fica na configuração, e as credenciais temporárias são renovadas
/// sem intervenção.
/// </para>
/// <para>
/// O pacote traz os pacotes de credencial que o AWS SDK carrega em tempo de execução: o <c>AWSSDK.SecurityToken</c>,
/// usado pelo web identity do EKS (IRSA) e pelos perfis com role, e o <c>AWSSDK.SSO</c> e o <c>AWSSDK.SSOOIDC</c>,
/// usados por um perfil de login único (SSO). Nenhum deles exige pacote extra. A cadeia recusa perfis SSO; para eles,
/// informe <see cref="Profile"/>.
/// </para>
/// </remarks>
public class AwsStorageOptions : StorageOptions
{
  #region Properties

  /// <summary>
  /// Região do bucket, como <c>sa-east-1</c>. Padrão: nenhuma.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Sem <see cref="ServiceUrl"/>, define a região da AWS para onde as requisições vão e com que região elas e as URLs
  /// assinadas são assinadas. Sem valor, a região vem do ambiente: a variável <c>AWS_REGION</c>, o perfil da AWS em
  /// uso ou os metadados da instância no EC2.
  /// </para>
  /// <para>
  /// Com <see cref="ServiceUrl"/>, o endereço define o destino e a região vale só para a assinatura: informe a região
  /// que o serviço compatível confere.
  /// </para>
  /// </remarks>
  public string? Region { get; set; }

  /// <summary>
  /// Chave de acesso (access key ID) de uma identidade do IAM. Padrão: nenhuma, e as credenciais vêm da cadeia da AWS.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Informe junto com <see cref="SecretKey"/>. Com as duas, o cliente usa só elas, e a cadeia de credenciais do
  /// ambiente não é consultada. Só uma das duas impede a aplicação de subir, com
  /// <c>Options.Storage.Aws.CredentialsIncomplete</c>: cair na cadeia em silêncio faria a aplicação usar outra
  /// identidade.
  /// </para>
  /// <para>
  /// Uma chave de longa duração não expira nem é trocada pela AWS. Guarde-a num cofre de segredos ou numa variável de
  /// ambiente, e não no <c>appsettings.json</c> versionado.
  /// </para>
  /// </remarks>
  public string? AccessKey { get; set; }

  /// <summary>
  /// Chave secreta (secret access key) do par de <see cref="AccessKey"/>. Padrão: nenhuma.
  /// </summary>
  /// <remarks>
  /// Informe junto com <see cref="AccessKey"/>, ou nenhuma das duas. Só uma das duas impede a aplicação de subir,
  /// com <c>Options.Storage.Aws.CredentialsIncomplete</c>.
  /// </remarks>
  public string? SecretKey { get; set; }

  /// <summary>
  /// Token de sessão de uma credencial temporária, informado junto com as duas chaves. Padrão: nenhum.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Com o token, as duas chaves são tratadas como credencial temporária (as de um <c>AssumeRole</c>, por exemplo).
  /// Sem as duas chaves, o token impede a aplicação de subir, com <c>Options.Storage.Aws.CredentialsIncomplete</c>.
  /// </para>
  /// <para>
  /// A credencial informada aqui não é renovada: quando a sessão expira, as operações passam a falhar e as URLs
  /// assinadas com ela deixam de valer, mesmo antes da validade pedida. Para credenciais que se renovam, deixe as
  /// chaves vazias e use a role do ambiente.
  /// </para>
  /// </remarks>
  public string? SessionToken { get; set; }

  /// <summary>
  /// Perfil da AWS de onde vêm as credenciais, como <c>dev-sso</c>. Padrão: nenhum (cadeia de credenciais).
  /// </summary>
  /// <remarks>
  /// <para>
  /// Com um nome, as credenciais vêm só desse perfil dos arquivos da AWS (<c>~/.aws/config</c> e
  /// <c>~/.aws/credentials</c>), e a cadeia não é consultada. Serve sobretudo para o login único (SSO) no
  /// desenvolvimento: a cadeia de credenciais do AWS SDK recusa perfis SSO, e com <c>Profile</c> eles funcionam,
  /// usando o token deixado pelo <c>aws sso login</c>. Vale também para perfis com chaves e com role
  /// (<c>role_arn</c>); perfis que pedem código de MFA não são aceitos.
  /// </para>
  /// <para>
  /// Sem <see cref="Region"/> e sem <see cref="ServiceUrl"/>, a região do perfil é usada. Um perfil que não existe, ou
  /// que não forma uma credencial, impede a aplicação de subir (<c>Options.Storage.Aws.ProfileNotFound</c>,
  /// <c>Options.Storage.Aws.ProfileInvalid</c>).
  /// Com o token do SSO vencido, a primeira chamada falha até um novo <c>aws sso login</c>. Não pode ser combinado
  /// com <see cref="AccessKey"/>.
  /// </para>
  /// </remarks>
  public string? Profile { get; set; }

  /// <summary>
  /// Endereço de um serviço compatível com a API do S3, como MinIO, LocalStack ou Cloudflare R2. Padrão: nenhum.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Com valor, as requisições e as URLs assinadas usam esse endereço, e <see cref="Region"/> passa a valer só para a
  /// assinatura. Em geral vem com <see cref="ForcePathStyle"/> em true.
  /// </para>
  /// <para>
  /// Precisa ser uma URL <c>http</c> ou <c>https</c> absoluta, como <c>http://localhost:9000</c>; outro valor impede
  /// a aplicação de subir, com <c>Options.Storage.Aws.ServiceUrlInvalid;{valor}</c>.
  /// </para>
  /// </remarks>
  public string? ServiceUrl { get; set; }

  /// <summary>
  /// Coloca o bucket no caminho da URL (<c>host/bucket/chave</c>) em vez do subdomínio (<c>bucket.host/chave</c>).
  /// Padrão: false.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Vale para as requisições e para as URLs assinadas. Com o bucket <c>arquivos</c> num MinIO em
  /// <c>http://localhost:9000</c>, a URL é <c>http://localhost:9000/arquivos/chave</c> com true e
  /// <c>http://arquivos.localhost:9000/chave</c> com false, que só funciona se o nome com o bucket resolver no DNS.
  /// </para>
  /// <para>
  /// Ligue para serviços compatíveis que não atendem o bucket no subdomínio, como um MinIO local.
  /// </para>
  /// </remarks>
  public bool ForcePathStyle { get; set; }

  #endregion

  #region Validate

  /// <summary>
  /// Valida as opções.
  /// </summary>
  /// <exception cref="InternalServerErrorException">
  /// Quando só uma das chaves foi informada, quando o token de sessão vem sem as chaves, quando as chaves vêm junto
  /// com um perfil, quando a região não está no formato aceito ou quando o endereço do serviço não é uma URL http(s)
  /// absoluta.
  /// </exception>
  public override void Validate()
  {
    base.Validate();

    // Uma chave sem a outra não autentica, e cair na cadeia padrão em silêncio usaria outra identidade
    var hasAccessKey = !string.IsNullOrWhiteSpace(AccessKey);
    var hasSecretKey = !string.IsNullOrWhiteSpace(SecretKey);

    if (hasAccessKey != hasSecretKey || (!hasAccessKey && !string.IsNullOrWhiteSpace(SessionToken)))
    {
      throw new InternalServerErrorException("Options.Storage.Aws.CredentialsIncomplete");
    }

    // Duas fontes de credencial ao mesmo tempo: não há como saber qual a aplicação queria
    if (hasAccessKey && !string.IsNullOrWhiteSpace(Profile))
    {
      throw new InternalServerErrorException("Options.Storage.Aws.ProfileWithKeys");
    }

    // A região errada só apareceria na primeira chamada, assinada para outra região
    AwsSdkSupport.ValidateRegion(Region, !string.IsNullOrWhiteSpace(ServiceUrl), "Options.Storage.Aws.RegionInvalid");

    if (!string.IsNullOrWhiteSpace(ServiceUrl) &&
        !(Uri.TryCreate(ServiceUrl, UriKind.Absolute, out var url) && (url.Scheme == Uri.UriSchemeHttps || url.Scheme == Uri.UriSchemeHttp)))
    {
      throw new InternalServerErrorException($"Options.Storage.Aws.ServiceUrlInvalid;{ServiceUrl}");
    }
  }

  #endregion
}
