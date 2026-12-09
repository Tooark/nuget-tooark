using Tooark.Exceptions;

namespace Tooark.AspNetCore.Tenancy;

/// <summary>
/// Opções da resolução do tenant a partir do usuário autenticado.
/// </summary>
/// <remarks>
/// <para>
/// Só podem ser definidas por código, pela <c>Action&lt;TooarkTenantOptions&gt;</c> do <c>AddTooarkTenant</c>: não há
/// seção de configuração, porque a claim depende do provedor de identidade que a aplicação integra no código, e não do
/// ambiente em que ela roda. São validadas no registro, e um valor inválido impede a aplicação de subir.
/// </para>
/// <para>
/// A claim é lida das identidades autenticadas do usuário. O valor, que é o identificador externo do tenant no provedor
/// de identidade, passa pelo <see cref="ITenantResolver"/>, que o mapeia para o identificador interno.
/// </para>
/// </remarks>
public class TooarkTenantOptions
{
  #region Constants

  /// <summary>
  /// Claim padrão do tenant: a <c>tid</c> do Microsoft Entra ID.
  /// </summary>
  public const string DefaultClaimType = "tid";

  #endregion

  #region Properties

  /// <summary>
  /// Tipo da claim que traz o identificador externo do tenant. Padrão: <c>tid</c>.
  /// </summary>
  /// <remarks>
  /// <para>
  /// <c>tid</c> é a claim do tenant no Microsoft Entra ID; no Auth0 a organização vem em <c>org_id</c>, e outros
  /// provedores usam claims próprias. A comparação do tipo é a do <c>ClaimsIdentity</c>, sem diferenciar maiúsculas.
  /// </para>
  /// <para>
  /// Com o mapeamento das claims de entrada ligado (<c>MapInboundClaims</c> no <c>AddJwtBearer</c> ou no
  /// <c>AddOpenIdConnect</c> do ASP.NET Core), o handler troca <c>tid</c> por
  /// <c>http://schemas.microsoft.com/identity/claims/tenantid</c>: informe esse tipo aqui, ou desligue o mapeamento. O
  /// <c>AddTooarkJwtBearer</c> e os provedores do <c>Tooark.Securities.OpenId</c> já o deixam desligado.
  /// </para>
  /// <para>
  /// Usuário sem a claim, ou com valores diferentes dela, fica sem tenant. Vazio ou só com espaços falha no registro,
  /// no próprio <c>AddTooarkTenant</c>, com uma <see cref="InternalServerErrorException"/> de chave
  /// <c>Options.Tenant.ClaimTypeRequired</c>.
  /// </para>
  /// </remarks>
  public string ClaimType { get; set; } = DefaultClaimType;

  #endregion

  #region Internal Methods

  /// <summary>
  /// Confere as opções finais, no início da aplicação.
  /// </summary>
  /// <exception cref="InternalServerErrorException">Quando o tipo da claim não está configurado.</exception>
  internal void Validate()
  {
    if (string.IsNullOrWhiteSpace(ClaimType))
    {
      throw new InternalServerErrorException("Options.Tenant.ClaimTypeRequired");
    }
  }

  #endregion
}
