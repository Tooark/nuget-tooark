using System.Text.RegularExpressions;
using Amazon;
using Amazon.Runtime;
using Amazon.Runtime.CredentialManagement;
using Tooark.Exceptions;

namespace Tooark.Shared;

/// <summary>
/// Regras comuns aos pacotes da AWS: validação da região e do endereço do serviço, região e endereço na configuração
/// do cliente e credenciais lidas de um perfil nomeado.
/// </summary>
/// <remarks>
/// Este arquivo é compilado dentro de cada pacote da AWS (item <c>Compile</c> com <c>Link</c> no .csproj), como
/// tipo interno, para a regra ficar em um lugar só sem criar API pública.
/// </remarks>
internal static partial class AwsSdkSupport
{
  #region Methods

  /// <summary>
  /// Valida a região informada, quando houver.
  /// </summary>
  /// <param name="region">Região das opções; nula ou em branco não é validada.</param>
  /// <param name="hasServiceUrl">Indica se há endereço de serviço compatível, em que a região vale só para a assinatura.</param>
  /// <param name="errorKey">Chave da mensagem de erro, sem o argumento.</param>
  /// <remarks>
  /// Na AWS, a região segue o formato <c>us-east-1</c>, <c>sa-east-1</c> ou <c>us-gov-west-1</c>, em minúsculas: um
  /// valor fora dele assinaria as requisições com a região errada e só falharia na primeira chamada. Com um serviço
  /// compatível, valores próprios como <c>auto</c> (Cloudflare R2) são aceitos, desde que caibam no nome de um host,
  /// que é o que o AWS SDK exige.
  /// </remarks>
  /// <exception cref="InternalServerErrorException">Quando a região não está no formato aceito.</exception>
  internal static void ValidateRegion(string? region, bool hasServiceUrl, string errorKey)
  {
    // Sem região, ela vem do ambiente
    if (string.IsNullOrWhiteSpace(region))
    {
      return;
    }

    var value = region.Trim();
    var valid = hasServiceUrl ? HostLabelRegex().IsMatch(value) : AwsRegionRegex().IsMatch(value);

    if (!valid)
    {
      throw new InternalServerErrorException($"{errorKey};{region}");
    }
  }

  /// <summary>
  /// Valida o endereço de um serviço compatível, quando houver.
  /// </summary>
  /// <param name="serviceUrl">Endereço das opções; nulo ou em branco não é validado.</param>
  /// <param name="errorKey">Chave da mensagem de erro, sem o argumento.</param>
  /// <exception cref="InternalServerErrorException">Quando o endereço não é uma URL http(s) absoluta.</exception>
  internal static void ValidateServiceUrl(string? serviceUrl, string errorKey)
  {
    if (!string.IsNullOrWhiteSpace(serviceUrl) &&
        !(Uri.TryCreate(serviceUrl, UriKind.Absolute, out var url) && (url.Scheme == Uri.UriSchemeHttps || url.Scheme == Uri.UriSchemeHttp)))
    {
      throw new InternalServerErrorException($"{errorKey};{serviceUrl}");
    }
  }

  /// <summary>
  /// Aplica a região e o endereço do serviço à configuração do cliente.
  /// </summary>
  /// <typeparam name="T">O tipo da configuração do cliente.</typeparam>
  /// <param name="config">A configuração do cliente.</param>
  /// <param name="region">Região das opções, já validada.</param>
  /// <param name="serviceUrl">Endereço de um serviço compatível, já validado.</param>
  /// <param name="profile">Perfil escolhido, cuja região vale quando as opções não informam uma.</param>
  /// <returns>A mesma configuração.</returns>
  /// <remarks>
  /// Sem endereço, a região das opções, ou a do perfil, define para onde vão as requisições. Com endereço, ele
  /// substitui o da AWS, e a região vale só para a assinatura, que é o que o serviço compatível confere.
  /// </remarks>
  internal static T Configure<T>(T config, string? region, string? serviceUrl, AwsProfile? profile) where T : ClientConfig
  {
    var trimmed = region?.Trim();

    if (string.IsNullOrWhiteSpace(serviceUrl))
    {
      if (!string.IsNullOrEmpty(trimmed))
      {
        config.RegionEndpoint = RegionEndpoint.GetBySystemName(trimmed);
      }
      else if (profile?.Region is { } profileRegion)
      {
        // Sem região nas opções, vale a do perfil escolhido
        config.RegionEndpoint = profileRegion;
      }
    }
    else
    {
      // O SDK descarta a região ao receber o endereço: ela passa a valer só para a assinatura
      config.ServiceURL = serviceUrl.Trim();

      if (!string.IsNullOrEmpty(trimmed))
      {
        config.AuthenticationRegion = trimmed;
      }
    }

    return config;
  }

  /// <summary>
  /// Lê as credenciais de um perfil nomeado dos arquivos da AWS (<c>~/.aws/config</c> e <c>~/.aws/credentials</c>).
  /// </summary>
  /// <param name="profile">Nome do perfil; nulo ou em branco devolve nulo (cadeia padrão).</param>
  /// <param name="errorKeyPrefix">Prefixo das chaves de erro, como <c>Options.Storage.Aws</c>.</param>
  /// <param name="source">Fonte dos perfis; nula usa os arquivos da AWS do ambiente.</param>
  /// <returns>As credenciais e a região do perfil, ou nulo sem perfil.</returns>
  /// <remarks>
  /// <para>
  /// A cadeia padrão do AWS SDK recusa um perfil de login único (SSO): ele só funciona quando as credenciais são
  /// montadas a partir do perfil, como aqui. O perfil SSO usa o token que o <c>aws sso login</c> deixa em cache; sem
  /// ele, ou com ele vencido, a primeira chamada à AWS falha com <c>No valid SSO Token could be found</c>.
  /// </para>
  /// <para>
  /// As credenciais são criadas no startup, mas a renovação (STS, SSO) acontece na primeira chamada e depois quando
  /// vencem, como na cadeia padrão.
  /// </para>
  /// </remarks>
  /// <exception cref="InternalServerErrorException">Quando o perfil não existe ou não forma uma credencial.</exception>
  internal static AwsProfile? ResolveProfile(string? profile, string errorKeyPrefix, ICredentialProfileSource? source = null)
  {
    if (string.IsNullOrWhiteSpace(profile))
    {
      return null;
    }

    var name = profile.Trim();
    source ??= new CredentialProfileStoreChain();

    if (!source.TryGetProfile(name, out var stored))
    {
      throw new InternalServerErrorException($"{errorKeyPrefix}.ProfileNotFound;{name}");
    }

    try
    {
      return new AwsProfile(AWSCredentialsFactory.GetAWSCredentials(stored, source), stored.Region);
    }
    catch (Exception e) when (e is not InternalServerErrorException)
    {
      // Perfil incompleto ou de um tipo que o SDK não monta: a mensagem do SDK fica na exceção interna
      throw new InternalServerErrorException($"{errorKeyPrefix}.ProfileInvalid;{name}", e);
    }
  }

  #endregion

  #region Regex Generated Methods

  /// <summary>
  /// Formato das regiões da AWS: dois a quatro letras, um ou mais grupos de letras e um número, com sufixo opcional
  /// (<c>us-east-1</c>, <c>us-gov-west-1</c>, <c>eusc-de-east-1</c>, <c>us-east-1-regional</c>).
  /// </summary>
  /// <returns>Regex compilada.</returns>
  [GeneratedRegex(@"^[a-z]{2,4}(-[a-z]+)+-\d+(-[a-z]+)?$", RegexOptions.None, matchTimeoutMilliseconds: 250)]
  internal static partial Regex AwsRegionRegex();

  /// <summary>
  /// Um rótulo de nome de host: letras, dígitos e hífens, sem hífen nas pontas, até 63 caracteres.
  /// </summary>
  /// <returns>Regex compilada.</returns>
  [GeneratedRegex(@"^[A-Za-z0-9]([A-Za-z0-9-]{0,61}[A-Za-z0-9])?$", RegexOptions.None, matchTimeoutMilliseconds: 250)]
  internal static partial Regex HostLabelRegex();

  #endregion
}

/// <summary>
/// Credenciais e região lidas de um perfil nomeado.
/// </summary>
/// <param name="Credentials">Credenciais montadas a partir do perfil.</param>
/// <param name="Region">Região do perfil, quando ele informa uma.</param>
internal sealed record AwsProfile(AWSCredentials Credentials, RegionEndpoint? Region);
