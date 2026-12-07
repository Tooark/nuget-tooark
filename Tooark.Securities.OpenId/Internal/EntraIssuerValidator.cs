using System.IdentityModel.Tokens.Jwt;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Tooark.Securities.OpenId.Options;

namespace Tooark.Securities.OpenId.Internal;

/// <summary>
/// Validador de emissor do Entra ID pelo tenant do próprio token: qualquer tenant
/// (<see cref="EntraOptions.AllowAnyTenant"/>) ou uma lista fechada (<see cref="EntraOptions.AllowedTenants"/>).
/// </summary>
/// <remarks>
/// Com os apelidos multi-tenant, o documento de descoberta publica um emissor com o marcador <c>{tenantid}</c>,
/// que nunca confere com o token. O validador lê o tenant do próprio token (claim <c>tid</c>, um GUID) e, com a
/// lista de tenants, recusa o tenant que não está nela. Depois aceita o emissor somente por igualdade exata com:
/// <list type="bullet">
/// <item><description><c>{Instance}{tid}/v2.0</c>, o emissor dos tokens v2;</description></item>
/// <item><description><c>https://sts.windows.net/{tid}/</c>, o emissor dos tokens v1, apenas na nuvem pública.</description></item>
/// </list>
/// Com <c>consumers</c>, só o tenant das contas pessoais (<see cref="EntraOptions.ConsumersTenantId"/>) é aceito;
/// com <c>organizations</c>, ele é recusado, mesmo se estiver na lista. A recusa é uma
/// <see cref="SecurityTokenInvalidIssuerException"/>, que os handlers tratam como qualquer falha de validação do
/// token.
/// </remarks>
internal static class EntraIssuerValidator
{
  /// <summary>
  /// Mensagem da recusa quando o token não traz um tenant aceito pelo apelido configurado.
  /// </summary>
  internal const string TenantInvalidMessage = "OpenId.Entra.Tenant.Invalid";

  /// <summary>
  /// Mensagem da recusa quando o tenant do token não está na lista de tenants aceitos.
  /// </summary>
  internal const string TenantNotAllowedMessage = "OpenId.Entra.Tenant.NotAllowed";

  /// <summary>
  /// Mensagem da recusa quando o emissor do token não confere com o tenant que ele declara.
  /// </summary>
  internal const string IssuerInvalidMessage = "OpenId.Entra.Issuer.Invalid";

  /// <summary>
  /// Tenant das contas pessoais, já convertido para a comparação.
  /// </summary>
  private static readonly Guid ConsumersTenant = Guid.Parse(EntraOptions.ConsumersTenantId);

  /// <summary>
  /// Cria o validador para a instância e o apelido de tenant configurados.
  /// </summary>
  /// <param name="instance">Instância do Entra ID, terminada em "/".</param>
  /// <param name="tenantAlias">Apelido multi-tenant: <c>common</c>, <c>organizations</c> ou <c>consumers</c>.</param>
  /// <param name="allowedTenants">
  /// Tenants aceitos (<see cref="EntraOptions.AllowedTenants"/>), ou nulo para aceitar qualquer tenant. Um conjunto
  /// vazio recusa todos.
  /// </param>
  /// <returns>Validador para <see cref="TokenValidationParameters.IssuerValidator"/>.</returns>
  internal static IssuerValidator Create(string instance, string tenantAlias, IReadOnlySet<Guid>? allowedTenants = null)
  {
    // Os valores são lidos uma vez: o validador não depende das opções depois de criado
    var publicCloud = string.Equals(instance, EntraOptions.DefaultInstance, StringComparison.OrdinalIgnoreCase);
    var consumers = string.Equals(tenantAlias, "consumers", StringComparison.OrdinalIgnoreCase);
    var organizations = string.Equals(tenantAlias, "organizations", StringComparison.OrdinalIgnoreCase);

    return (issuer, token, _) =>
    {
      // O tenant vem do próprio token e precisa ser um GUID: é ele que compõe o emissor esperado
      var tenant = ReadTenant(token);

      if (tenant is null || !Guid.TryParseExact(tenant, "D", out var tenantId))
      {
        throw Reject(TenantInvalidMessage, issuer);
      }

      // Com a lista fechada, o tenant precisa estar nela (comparado pelo valor do GUID)
      if (allowedTenants is not null && !allowedTenants.Contains(tenantId))
      {
        throw Reject(TenantNotAllowedMessage, issuer);
      }

      // O apelido restringe o tipo de conta: consumers só aceita contas pessoais, organizations nunca as aceita
      var personal = tenantId == ConsumersTenant;

      if ((consumers && !personal) || (organizations && personal))
      {
        throw Reject(TenantInvalidMessage, issuer);
      }

      // Igualdade exata com o emissor v2 do tenant ou, na nuvem pública, com o emissor v1
      if (string.Equals(issuer, $"{instance}{tenant}/v2.0", StringComparison.Ordinal)
        || (publicCloud && string.Equals(issuer, $"{EntraOptions.V1IssuerInstance}{tenant}/", StringComparison.Ordinal)))
      {
        return issuer;
      }

      throw Reject(IssuerInvalidMessage, issuer);
    };
  }

  /// <summary>
  /// Lê a claim <c>tid</c> do token, no formato do handler novo (<see cref="JsonWebToken"/>) ou do legado
  /// (<see cref="JwtSecurityToken"/>).
  /// </summary>
  /// <param name="token">Token em validação.</param>
  /// <returns>O valor da claim, ou nulo quando ela não existe, não é texto ou o token é de outro tipo.</returns>
  internal static string? ReadTenant(SecurityToken? token) => token switch
  {
    JsonWebToken jwt when jwt.TryGetPayloadValue<string>(EntraOptions.TenantIdClaimType, out var tenant) => tenant,
    JwtSecurityToken jwt when jwt.Payload.TryGetValue(EntraOptions.TenantIdClaimType, out var tenant) => tenant as string,
    _ => null
  };

  /// <summary>
  /// Cria a exceção de recusa do emissor.
  /// </summary>
  /// <param name="message">Chave da mensagem.</param>
  /// <param name="issuer">Emissor recusado.</param>
  /// <returns>Exceção com o emissor recusado em <see cref="SecurityTokenInvalidIssuerException.InvalidIssuer"/>.</returns>
  private static SecurityTokenInvalidIssuerException Reject(string message, string issuer) => new(message)
  {
    InvalidIssuer = issuer
  };
}
