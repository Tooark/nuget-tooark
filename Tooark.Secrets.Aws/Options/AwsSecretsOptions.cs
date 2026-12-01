using Tooark.Exceptions;
using Tooark.Secrets.Options;

namespace Tooark.Secrets.Aws.Options;

/// <summary>
/// Classe que representa as opções dos segredos na AWS (Secrets Manager e Parameter Store).
/// </summary>
/// <remarks>
/// <para>
/// Lidas da seção <c>Secrets</c>, junto com as opções comuns. Região, endereço e perfil montam os clientes da fonte
/// de configuração e o do <c>ISecretService</c>; se a aplicação já registrou o próprio <c>IAmazonSecretsManager</c>,
/// ele é usado pelo <c>ISecretService</c>, e a fonte de configuração continua com os clientes das opções.
/// </para>
/// <para>
/// Sem <see cref="Profile"/>, as credenciais vêm da cadeia da AWS, nesta ordem: as variáveis <c>AWS_ACCESS_KEY_ID</c> e
/// <c>AWS_SECRET_ACCESS_KEY</c>, o web identity do EKS (IRSA), o perfil da AWS em uso, as credenciais do contêiner
/// (role da tarefa no ECS ou EKS Pod Identity) e o perfil da instância no EC2. A chave de acesso ao cofre não pode
/// vir do próprio cofre.
/// </para>
/// <para>
/// O pacote traz o <c>AWSSDK.SecurityToken</c>, o <c>AWSSDK.SSO</c> e o <c>AWSSDK.SSOOIDC</c>, que o AWS SDK carrega
/// em tempo de execução: o web identity do EKS (IRSA) e os perfis com role funcionam sem pacote extra. A cadeia
/// recusa perfis de login único (SSO); para eles, informe <see cref="Profile"/>.
/// </para>
/// </remarks>
public class AwsSecretsOptions : SecretsOptions
{
  #region Properties

  /// <summary>
  /// Região do Secrets Manager e do Parameter Store, como <c>sa-east-1</c>. Padrão: nenhuma.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Segredos e parâmetros são lidos só dessa região, na fonte de configuração e no <c>ISecretService</c>. Sem valor,
  /// a região vem do ambiente: a variável <c>AWS_REGION</c>, o perfil da AWS em uso ou os metadados da instância no
  /// EC2. Com <see cref="ServiceUrl"/>, a região vale só para a assinatura das requisições.
  /// </para>
  /// <para>
  /// Fora do formato da AWS (<c>us-east-1</c>, <c>sa-east-1</c>), a aplicação não sobe, com
  /// <c>Options.Secrets.Aws.RegionInvalid;{valor}</c>. Com <see cref="ServiceUrl"/>, vale qualquer valor que caiba
  /// num nome de host, como <c>auto</c>.
  /// </para>
  /// </remarks>
  public string? Region { get; set; }

  /// <summary>
  /// Endereço de um serviço compatível com o Secrets Manager e o Parameter Store, como o LocalStack. Padrão: nenhum.
  /// </summary>
  /// <remarks>
  /// Com valor, os dois serviços são chamados nesse endereço, na fonte de configuração e no <c>ISecretService</c>, e
  /// <see cref="Region"/> passa a valer só para a assinatura. Precisa ser uma URL <c>http</c> ou <c>https</c>
  /// absoluta, como <c>http://localhost:4566</c>; outro valor impede a aplicação de subir, com
  /// <c>Options.Secrets.Aws.ServiceUrlInvalid;{valor}</c>.
  /// </remarks>
  public string? ServiceUrl { get; set; }

  /// <summary>
  /// Perfil da AWS de onde vêm as credenciais, como <c>dev-sso</c>. Padrão: nenhum (cadeia de credenciais).
  /// </summary>
  /// <remarks>
  /// <para>
  /// Com um nome, as credenciais dos dois serviços vêm só desse perfil dos arquivos da AWS (<c>~/.aws/config</c> e
  /// <c>~/.aws/credentials</c>), na fonte de configuração e no <c>ISecretService</c>, e a cadeia não é consultada.
  /// Serve sobretudo para o login único (SSO) no desenvolvimento: a cadeia de credenciais do AWS SDK recusa perfis
  /// SSO, e com <c>Profile</c> eles funcionam, usando o token deixado pelo <c>aws sso login</c>. Vale também para
  /// perfis com chaves e com role (<c>role_arn</c>); perfis que pedem código de MFA não são aceitos.
  /// </para>
  /// <para>
  /// Sem <see cref="Region"/> e sem <see cref="ServiceUrl"/>, a região do perfil é usada. Um perfil que não existe, ou
  /// que não forma uma credencial, impede a aplicação de subir (<c>Options.Secrets.Aws.ProfileNotFound;{perfil}</c>,
  /// <c>Options.Secrets.Aws.ProfileInvalid;{perfil}</c>), mesmo com a fonte opcional. Com o token do SSO vencido, a
  /// carga falha até um novo <c>aws sso login</c>.
  /// </para>
  /// </remarks>
  public string? Profile { get; set; }

  /// <summary>
  /// Prefixo do nome dos segredos do Secrets Manager carregados na configuração, como <c>arkuest/prod</c>. Padrão:
  /// nenhum, e nenhum segredo é carregado.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Cada segredo abaixo do prefixo vira uma chave, sem o prefixo e com <c>/</c> e <c>__</c> trocados por <c>:</c>:
  /// <c>arkuest/prod/Storage/SecretKey</c> vira <c>Storage:SecretKey</c>. O prefixo respeita o limite de um nível
  /// (<c>arkuest/prod</c> pega <c>arkuest/prod/...</c> e <c>arkuest/prod__...</c>, mas não
  /// <c>arkuest/production</c>) e diferencia maiúsculas de minúsculas. O segredo com o nome exato do prefixo só entra
  /// com <see cref="SecretsOptions.ExpandJson"/>.
  /// </para>
  /// <para>
  /// Cada segredo encontrado custa uma leitura no startup, dentro de <see cref="SecretsOptions.TimeoutSeconds"/>. Um
  /// segredo binário é lido como texto UTF-8. Só a fonte de configuração usa o prefixo: o <c>ISecretService</c> lê
  /// qualquer nome ou ARN. A fonte exige <see cref="SecretsPrefix"/>, <see cref="ParametersPath"/> ou os dois; sem
  /// nenhum, a aplicação não sobe, com <c>Options.Secrets.SourceNotConfigured</c>.
  /// </para>
  /// </remarks>
  public string? SecretsPrefix { get; set; }

  /// <summary>
  /// Caminho dos parâmetros do Parameter Store carregados na configuração, como <c>/arkuest/prod</c>. Padrão: nenhum,
  /// e nenhum parâmetro é carregado.
  /// </summary>
  /// <remarks>
  /// <para>
  /// O caminho é lido recursivamente, e cada parâmetro abaixo dele vira uma chave: <c>/arkuest/prod/Storage/Bucket</c>
  /// vira <c>Storage:Bucket</c>. A barra inicial é opcional: <c>arkuest/prod</c> e <c>/arkuest/prod</c> têm o mesmo
  /// efeito. Parâmetros <c>SecureString</c> chegam descriptografados.
  /// </para>
  /// <para>
  /// Quando um parâmetro e um segredo de <see cref="SecretsPrefix"/> têm o mesmo nome relativo, o segredo vence. Os
  /// parâmetros só entram pela fonte de configuração: o <c>ISecretService</c> não os lê.
  /// </para>
  /// </remarks>
  public string? ParametersPath { get; set; }

  #endregion

  #region Validate

  /// <summary>
  /// Valida as opções.
  /// </summary>
  /// <exception cref="InternalServerErrorException">
  /// Quando o tempo limite ou o cache estão fora do intervalo, quando a região não está no formato aceito ou quando o
  /// endereço do serviço não é uma URL http(s) absoluta.
  /// </exception>
  public override void Validate()
  {
    base.Validate();

    // A região errada só apareceria na primeira leitura, assinada para outra região
    AwsSdkSupport.ValidateRegion(Region, !string.IsNullOrWhiteSpace(ServiceUrl), "Options.Secrets.Aws.RegionInvalid");

    if (!string.IsNullOrWhiteSpace(ServiceUrl) &&
        !(Uri.TryCreate(ServiceUrl, UriKind.Absolute, out var url) && (url.Scheme == Uri.UriSchemeHttps || url.Scheme == Uri.UriSchemeHttp)))
    {
      throw new InternalServerErrorException($"Options.Secrets.Aws.ServiceUrlInvalid;{ServiceUrl}");
    }
  }

  #endregion
}
