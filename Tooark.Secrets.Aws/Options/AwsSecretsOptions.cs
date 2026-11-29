using Tooark.Exceptions;
using Tooark.Secrets.Options;

namespace Tooark.Secrets.Aws.Options;

/// <summary>
/// Classe que representa as opções dos segredos na AWS (Secrets Manager e Parameter Store).
/// </summary>
/// <remarks>
/// <para>
/// Lidas da seção <c>Secrets</c>, junto com as opções comuns. Região e endereço montam os clientes da fonte de
/// configuração e o do <c>ISecretService</c>; se a aplicação já registrou o próprio <c>IAmazonSecretsManager</c>,
/// ele é usado pelo <c>ISecretService</c>, e a fonte de configuração continua com os clientes das opções.
/// </para>
/// <para>
/// As credenciais vêm sempre da cadeia da AWS, nesta ordem: as variáveis <c>AWS_ACCESS_KEY_ID</c> e
/// <c>AWS_SECRET_ACCESS_KEY</c>, o web identity do EKS (IRSA), o perfil da AWS em uso, as credenciais do contêiner
/// (role da tarefa no ECS ou EKS Pod Identity) e o perfil da instância no EC2. A chave de acesso ao cofre não pode
/// vir do próprio cofre.
/// </para>
/// <para>
/// O web identity do EKS (IRSA) e um perfil que assume uma role precisam do pacote <c>AWSSDK.SecurityToken</c>, e
/// um perfil de login único (SSO), de <c>AWSSDK.SSO</c> e <c>AWSSDK.SSOOIDC</c>, na linha 4.0.x do AWS SDK. O
/// Tooark não os referencia: sem o pacote, a primeira chamada à AWS falha com <c>InvalidOperationException</c>, sem
/// passar para o passo seguinte da cadeia.
/// </para>
/// </remarks>
public class AwsSecretsOptions : SecretsOptions
{
  #region Properties

  /// <summary>
  /// Região do Secrets Manager e do Parameter Store, como <c>sa-east-1</c>. Padrão: nenhuma.
  /// </summary>
  /// <remarks>
  /// Segredos e parâmetros são lidos só dessa região, na fonte de configuração e no <c>ISecretService</c>. Sem valor,
  /// a região vem do ambiente: a variável <c>AWS_REGION</c>, o perfil da AWS em uso ou os metadados da instância no
  /// EC2. Com <see cref="ServiceUrl"/>, a região vale só para a assinatura das requisições.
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
  /// Quando o tempo limite ou o cache estão fora do intervalo, ou o endereço do serviço não é uma URL http(s)
  /// absoluta.
  /// </exception>
  public override void Validate()
  {
    base.Validate();

    if (!string.IsNullOrWhiteSpace(ServiceUrl) &&
        !(Uri.TryCreate(ServiceUrl, UriKind.Absolute, out var url) && (url.Scheme == Uri.UriSchemeHttps || url.Scheme == Uri.UriSchemeHttp)))
    {
      throw new InternalServerErrorException($"Options.Secrets.Aws.ServiceUrlInvalid;{ServiceUrl}");
    }
  }

  #endregion
}
