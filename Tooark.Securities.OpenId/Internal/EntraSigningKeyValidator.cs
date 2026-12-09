using System.IdentityModel.Tokens.Jwt;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Tooark.Securities.OpenId.Options;

namespace Tooark.Securities.OpenId.Internal;

/// <summary>
/// Conferência do emissor da chave que assinou o token do Entra ID, para tokens validados pelo tenant do próprio
/// token (<see cref="EntraOptions.AllowAnyTenant"/> ou <see cref="EntraOptions.AllowedTenants"/>).
/// </summary>
/// <remarks>
/// <para>
/// Equivale ao <c>EnableAadSigningKeyIssuerValidation</c> do <c>Microsoft.IdentityModel.Validators</c> (o mesmo que o
/// <c>Microsoft.Identity.Web</c> liga nas APIs), sem levar o pacote. O JWKS dos apelidos multi-tenant publica, em
/// cada chave, a propriedade <c>issuer</c>: <c>https://login.microsoftonline.com/{tenantid}/v2.0</c> nas chaves
/// compartilhadas e o emissor de um tenant só nas chaves exclusivas dele (as das contas pessoais, por exemplo). A
/// conferência acha no JWKS da configuração a chave que assinou o token (pelo <c>kid</c>), troca
/// <c>{tenantid}</c> pelo <c>tid</c> do token e recusa o token quando o resultado não é o emissor dele: uma chave
/// exclusiva de um tenant não assina por outro.
/// </para>
/// <para>
/// Os casos seguem a implementação de referência: passam sem conferência a chave sem <c>issuer</c> (ou com ele em
/// branco), a chave que não está no JWKS, a configuração ausente ou que não é OpenID Connect e a validação sem
/// chave de assinatura; o token sem <c>tid</c>, com mais de um <c>tid</c> (sem diferenciar maiúsculas) ou de um
/// tipo desconhecido é recusado, assim como o emissor que não contém o <c>tid</c>. O emissor da chave também é
/// aceito quando é igual ao emissor da configuração, com o <c>{tenantid}</c> trocado: isso cobre o token v1
/// (<c>https://sts.windows.net/{tid}/</c>), porque as chaves do JWKS v2 não trazem o emissor v1.
/// </para>
/// <para>
/// A recusa é uma <see cref="SecurityTokenInvalidIssuerException"/>, que os handlers tratam como qualquer falha de
/// validação do token.
/// </para>
/// </remarks>
internal static class EntraSigningKeyValidator
{
  #region Constants

  /// <summary>
  /// Mensagem da recusa quando o emissor do token não confere com o emissor da chave que o assinou.
  /// </summary>
  internal const string SigningKeyInvalidMessage = "OpenId.Entra.SigningKey.Invalid";

  /// <summary>
  /// Marcador do tenant no emissor das chaves compartilhadas e no do documento de descoberta multi-tenant.
  /// </summary>
  internal const string TenantIdTemplate = "{tenantid}";

  /// <summary>
  /// Propriedade do JWK com o emissor da chave.
  /// </summary>
  private const string IssuerProperty = "issuer";

  #endregion

  #region Methods

  /// <summary>
  /// Liga a conferência do emissor da chave de assinatura nos parâmetros de validação, compondo com os validadores
  /// de chave já informados.
  /// </summary>
  /// <remarks>
  /// A conferência vai para <see cref="TokenValidationParameters.IssuerSigningKeyValidatorUsingConfiguration"/>,
  /// o único validador de chave que recebe a configuração. O que já estava nessa propriedade continua rodando
  /// depois da conferência; sem ele, roda o <see cref="TokenValidationParameters.IssuerSigningKeyValidator"/> lido
  /// na hora da validação; sem nenhum dos dois, a conferência padrão do Microsoft.IdentityModel.
  /// </remarks>
  /// <param name="parameters">Parâmetros de validação do handler.</param>
  internal static void Apply(TokenValidationParameters parameters)
  {
    // O validador anterior é guardado aqui porque a propriedade é substituída
    var previous = parameters.IssuerSigningKeyValidatorUsingConfiguration;

    parameters.IssuerSigningKeyValidatorUsingConfiguration = (securityKey, securityToken, validationParameters, configuration) =>
    {
      ValidateSigningKeyIssuer(securityKey, securityToken, configuration);

      // Os validadores do consumidor continuam rodando, depois da conferência
      if (previous is not null)
      {
        return previous(securityKey, securityToken, validationParameters, configuration);
      }

      // Lido dos parâmetros em uso, e não guardado: o consumidor pode tê-lo informado depois
      if (validationParameters.IssuerSigningKeyValidator is { } validator)
      {
        return validator(securityKey, securityToken, validationParameters);
      }

      return ValidateDefault(securityKey, securityToken, validationParameters);
    };
  }

  /// <summary>
  /// Confere o emissor da chave que assinou o token contra o emissor do token.
  /// </summary>
  /// <param name="securityKey">Chave que assinou o token, ou nula quando o token não foi assinado.</param>
  /// <param name="securityToken">Token em validação.</param>
  /// <param name="configuration">Configuração do provedor (documento de descoberta e JWKS), quando houver.</param>
  /// <exception cref="ArgumentNullException">Quando há chave e o token é nulo.</exception>
  /// <exception cref="SecurityTokenInvalidIssuerException">Quando o token não traz um <c>tid</c> único, o emissor não contém o <c>tid</c> ou não confere com o emissor da chave.</exception>
  internal static void ValidateSigningKeyIssuer(SecurityKey? securityKey, SecurityToken? securityToken, BaseConfiguration? configuration)
  {
    // Sem chave não há o que conferir: a exigência de assinatura é da validação padrão
    if (securityKey is null)
    {
      return;
    }

    ArgumentNullException.ThrowIfNull(securityToken);

    // Sem o documento de descoberta não há JWKS de onde ler o emissor da chave
    if (configuration is not OpenIdConnectConfiguration openIdConfiguration)
    {
      return;
    }

    // A chave sem emissor publicado (ou fora do JWKS) não restringe o tenant
    var signingKeyIssuer = FindJsonWebKey(openIdConfiguration, securityKey)?.AdditionalData.TryGetValue(IssuerProperty, out var value) == true
      ? value as string
      : null;

    if (string.IsNullOrWhiteSpace(signingKeyIssuer))
    {
      return;
    }

    // O tenant vem do próprio token, e precisa ser único
    var tenant = ReadSingleTenant(securityToken);
    var issuer = securityToken.Issuer;

    if (string.IsNullOrEmpty(tenant))
    {
      throw Reject(EntraIssuerValidator.TenantInvalidMessage, issuer);
    }

    // O emissor do token, v1 ou v2, sempre traz o tenant
    if (!string.IsNullOrEmpty(issuer) && !issuer.Contains(tenant, StringComparison.Ordinal))
    {
      throw Reject(EntraIssuerValidator.IssuerInvalidMessage, issuer);
    }

    // O emissor da chave e o do documento, com o marcador trocado pelo tenant do token; o segundo cobre o token v1,
    // cujo emissor (sts.windows.net) nenhuma chave do JWKS v2 publica
    var effectiveSigningKeyIssuer = signingKeyIssuer.Replace(TenantIdTemplate, tenant, StringComparison.Ordinal);
    var v2Issuer = openIdConfiguration.Issuer?.Replace(TenantIdTemplate, tenant, StringComparison.Ordinal);

    if (!string.Equals(effectiveSigningKeyIssuer, issuer, StringComparison.Ordinal)
      && !string.Equals(effectiveSigningKeyIssuer, v2Issuer, StringComparison.Ordinal))
    {
      throw Reject(SigningKeyInvalidMessage, issuer);
    }
  }

  #endregion

  #region Private Methods

  /// <summary>
  /// Acha no JWKS da configuração a chave com o mesmo identificador (<c>kid</c>) da chave que assinou o token.
  /// </summary>
  /// <param name="configuration">Configuração do provedor.</param>
  /// <param name="securityKey">Chave que assinou o token.</param>
  /// <returns>A chave do JWKS, ou nula quando o JWKS não existe ou não tem a chave.</returns>
  private static JsonWebKey? FindJsonWebKey(OpenIdConnectConfiguration configuration, SecurityKey securityKey) =>
    configuration.JsonWebKeySet?.Keys.FirstOrDefault(key => key is not null && string.Equals(key.Kid, securityKey.KeyId, StringComparison.Ordinal));

  /// <summary>
  /// Lê a claim <c>tid</c> do token, recusando o token que a traz mais de uma vez.
  /// </summary>
  /// <param name="securityToken">Token em validação.</param>
  /// <returns>O valor da claim, ou nulo quando ela não existe ou não é texto.</returns>
  /// <exception cref="SecurityTokenInvalidIssuerException">Quando a claim aparece mais de uma vez, sem diferenciar maiúsculas, ou o token é de um tipo desconhecido.</exception>
  private static string? ReadSingleTenant(SecurityToken securityToken)
  {
    // Os nomes das claims do payload, cada um uma vez (uma claim com lista de valores repete o nome)
    IEnumerable<string> names = securityToken switch
    {
      JsonWebToken jwt => jwt.Claims.Select(claim => claim.Type).Distinct(StringComparer.Ordinal),
      JwtSecurityToken jwt => jwt.Payload.Keys,
      _ => throw Reject(EntraIssuerValidator.TenantInvalidMessage, securityToken.Issuer)
    };

    var tenant = EntraIssuerValidator.ReadTenant(securityToken);

    // Um segundo tid com outra grafia deixaria em dúvida qual tenant o token declara
    if (tenant is not null && names.Count(name => string.Equals(name, EntraOptions.TenantIdClaimType, StringComparison.OrdinalIgnoreCase)) > 1)
    {
      throw Reject(EntraIssuerValidator.TenantInvalidMessage, securityToken.Issuer);
    }

    return tenant;
  }

  /// <summary>
  /// Conferência padrão do Microsoft.IdentityModel, a que roda quando nenhum validador de chave é informado.
  /// </summary>
  /// <remarks>
  /// Com <see cref="TokenValidationParameters.ValidateIssuerSigningKey"/> desligado (o padrão dos handlers), não
  /// faz nada; ligado, confere a validade do certificado da chave. Roda numa cópia dos parâmetros sem os
  /// validadores, para não voltar a esta conferência.
  /// </remarks>
  /// <param name="securityKey">Chave que assinou o token.</param>
  /// <param name="securityToken">Token em validação.</param>
  /// <param name="validationParameters">Parâmetros de validação em uso.</param>
  /// <returns>Sempre true; a recusa é por exceção, como na conferência padrão.</returns>
  private static bool ValidateDefault(SecurityKey? securityKey, SecurityToken? securityToken, TokenValidationParameters validationParameters)
  {
    if (!validationParameters.ValidateIssuerSigningKey)
    {
      return true;
    }

    var defaults = validationParameters.Clone();
    defaults.IssuerSigningKeyValidator = null;
    defaults.IssuerSigningKeyValidatorUsingConfiguration = null;

    Validators.ValidateIssuerSecurityKey(securityKey, securityToken, defaults);

    return true;
  }

  /// <summary>
  /// Cria a exceção de recusa do emissor.
  /// </summary>
  /// <param name="message">Chave da mensagem.</param>
  /// <param name="issuer">Emissor recusado.</param>
  /// <returns>Exceção com o emissor recusado em <see cref="SecurityTokenInvalidIssuerException.InvalidIssuer"/>.</returns>
  private static SecurityTokenInvalidIssuerException Reject(string message, string? issuer) => new(message)
  {
    InvalidIssuer = issuer
  };

  #endregion
}
