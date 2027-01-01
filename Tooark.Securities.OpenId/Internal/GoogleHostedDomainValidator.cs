using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Tooark.Securities.OpenId.Options;

namespace Tooark.Securities.OpenId.Internal;

/// <summary>
/// Conferência da claim <c>hd</c> dos tokens do Google durante a validação do token.
/// </summary>
/// <remarks>
/// Os eventos do handler deixam de rodar com <see cref="AuthenticationSchemeOptions.EventsType"/>, e um
/// <c>OnTokenValidated</c> atribuído depois do registro substitui o anterior. A validação do token não passa por eles.
/// </remarks>
internal static class GoogleHostedDomainValidator
{
  /// <summary>
  /// Liga a conferência nos parâmetros de validação, compondo com a validação do tipo já informada.
  /// </summary>
  /// <remarks>
  /// Vai para <see cref="TokenValidationParameters.TypeValidator"/> por ser a última etapa da validação: o token
  /// vencido, de outro emissor ou de outro destinatário continua recusado pelo próprio motivo.
  /// </remarks>
  /// <param name="parameters">Parâmetros de validação do handler.</param>
  /// <param name="hostedDomain">Domínio configurado.</param>
  internal static void Apply(TokenValidationParameters parameters, string hostedDomain)
  {
    // O validador anterior é guardado aqui porque a propriedade é substituída
    var previous = parameters.TypeValidator;

    parameters.TypeValidator = (type, securityToken, validationParameters) =>
    {
      if (!IsValid(ReadClaims(securityToken), hostedDomain))
      {
        // O mesmo tipo e a mesma mensagem da recusa pelo evento, que é o que a aplicação recebe em OnRemoteFailure.
        // Também não é das exceções que fazem o Microsoft.IdentityModel baixar de novo a configuração do provedor
        throw new AuthenticationFailureException(GoogleOptions.HostedDomainInvalidMessage);
      }

      if (previous is not null)
      {
        return previous(type, securityToken, validationParameters);
      }

      // Conferência padrão, em uma cópia sem o validador, para não voltar a esta
      var defaults = validationParameters.Clone();
      defaults.TypeValidator = null;

      return Validators.ValidateTokenType(type, securityToken, defaults);
    };
  }

  /// <summary>
  /// Verifica se a claim <c>hd</c> corresponde ao domínio configurado.
  /// </summary>
  /// <param name="claims">Claims do token.</param>
  /// <param name="hostedDomain">Domínio configurado.</param>
  /// <returns>True quando a claim existe e confere, ignorando maiúsculas e minúsculas.</returns>
  internal static bool IsValid(IEnumerable<Claim> claims, string hostedDomain)
  {
    var claim = claims.FirstOrDefault(claim => string.Equals(claim.Type, GoogleOptions.HostedDomainClaimType, StringComparison.OrdinalIgnoreCase));

    return string.Equals(claim?.Value, hostedDomain, StringComparison.OrdinalIgnoreCase);
  }

  /// <summary>
  /// Lê as claims do token, no formato do handler novo (<see cref="JsonWebToken"/>) ou do legado
  /// (<see cref="JwtSecurityToken"/>).
  /// </summary>
  /// <param name="securityToken">Token em validação.</param>
  /// <returns>As claims, ou nenhuma quando o token é de outro tipo.</returns>
  private static IEnumerable<Claim> ReadClaims(SecurityToken securityToken) => securityToken switch
  {
    JsonWebToken jwt => jwt.Claims,
    JwtSecurityToken jwt => jwt.Claims,
    _ => []
  };
}
