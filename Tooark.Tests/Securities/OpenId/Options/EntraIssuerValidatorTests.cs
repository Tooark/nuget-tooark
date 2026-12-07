using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Tooark.Securities.OpenId.Internal;
using Tooark.Securities.OpenId.Options;

namespace Tooark.Tests.Securities.OpenId.Options;

public class EntraIssuerValidatorTests
{
  #region Helpers

  /// <summary>
  /// Tenant de uma organização de exemplo.
  /// </summary>
  private const string TenantId = "11111111-2222-3333-4444-555555555555";

  /// <summary>
  /// Tenant das contas pessoais da Microsoft.
  /// </summary>
  private const string ConsumersTenantId = "9188040d-6c67-4c5b-b112-36a304b66dad";

  /// <summary>
  /// Emissor v2 de um tenant na nuvem pública.
  /// </summary>
  /// <param name="tenant">Tenant do emissor.</param>
  /// <returns>Emissor no formato <c>https://login.microsoftonline.com/{tenant}/v2.0</c>.</returns>
  private static string V2Issuer(string tenant) => $"https://login.microsoftonline.com/{tenant}/v2.0";

  /// <summary>
  /// Emissor v1 de um tenant na nuvem pública.
  /// </summary>
  /// <param name="tenant">Tenant do emissor.</param>
  /// <returns>Emissor no formato <c>https://sts.windows.net/{tenant}/</c>.</returns>
  private static string V1Issuer(string tenant) => $"https://sts.windows.net/{tenant}/";

  /// <summary>
  /// Cria o validador como o pacote o aplica aos handlers, a partir das opções.
  /// </summary>
  /// <param name="tenantAlias">Apelido multi-tenant.</param>
  /// <param name="instance">Instância do Entra ID; nula para a nuvem pública.</param>
  /// <returns>Validador de emissor.</returns>
  private static IssuerValidator CreateValidator(string tenantAlias = "common", string? instance = null)
  {
    var options = new EntraOptions { TenantId = tenantAlias, AllowAnyTenant = true };

    if (instance is not null)
    {
      options.Instance = instance;
    }

    return options.ResolveIssuerValidator()!;
  }

  /// <summary>
  /// Cria um token com as claims informadas, no formato do handler novo ou do legado.
  /// </summary>
  /// <param name="kind">"jwt" para <see cref="JsonWebToken"/>, "legacy" para <see cref="JwtSecurityToken"/>.</param>
  /// <param name="issuer">Emissor do token.</param>
  /// <param name="tenant">Valor da claim <c>tid</c>; nulo para omiti-la.</param>
  /// <returns>Token pronto para o validador.</returns>
  private static SecurityToken CreateToken(string kind, string issuer, object? tenant)
  {
    if (kind == "legacy")
    {
      Claim[] claims = tenant is null ? [] : [new Claim("tid", tenant.ToString()!)];

      return new JwtSecurityToken(issuer: issuer, claims: claims);
    }

    var descriptor = new SecurityTokenDescriptor { Issuer = issuer, Claims = new Dictionary<string, object>() };

    if (tenant is not null)
    {
      descriptor.Claims["tid"] = tenant;
    }

    return new JsonWebToken(new JsonWebTokenHandler().CreateToken(descriptor));
  }

  /// <summary>
  /// Executa o validador e devolve a exceção de recusa.
  /// </summary>
  /// <param name="validator">Validador de emissor.</param>
  /// <param name="issuer">Emissor do token.</param>
  /// <param name="token">Token em validação.</param>
  /// <returns>A exceção lançada pelo validador.</returns>
  private static SecurityTokenInvalidIssuerException Reject(IssuerValidator validator, string issuer, SecurityToken? token) =>
    Assert.Throws<SecurityTokenInvalidIssuerException>(() => validator(issuer, token!, new TokenValidationParameters()));

  #endregion

  #region Accepted

  // Teste para verificar que o emissor v2 do tenant do token é aceito, nos dois formatos de token
  [Theory]
  [InlineData("jwt")]
  [InlineData("legacy")]
  public void Validator_WithV2IssuerOfTokenTenant_ReturnsIssuer(string kind)
  {
    // Arrange
    var validator = CreateValidator();
    var token = CreateToken(kind, V2Issuer(TenantId), TenantId);

    // Act
    var issuer = validator(V2Issuer(TenantId), token, new TokenValidationParameters());

    // Assert
    Assert.Equal(V2Issuer(TenantId), issuer);
  }

  // Teste para verificar que o emissor v1 é aceito na nuvem pública, nos dois formatos de token
  [Theory]
  [InlineData("jwt")]
  [InlineData("legacy")]
  public void Validator_WithV1IssuerOnPublicCloud_ReturnsIssuer(string kind)
  {
    // Arrange
    var validator = CreateValidator("organizations");
    var token = CreateToken(kind, V1Issuer(TenantId), TenantId);

    // Act
    var issuer = validator(V1Issuer(TenantId), token, new TokenValidationParameters());

    // Assert
    Assert.Equal(V1Issuer(TenantId), issuer);
  }

  // Teste para verificar que, numa nuvem soberana, o emissor v2 usa a instância configurada
  [Fact]
  public void Validator_OnSovereignCloud_AcceptsV2IssuerOfInstance()
  {
    // Arrange
    var validator = CreateValidator(instance: "https://login.microsoftonline.us/");
    var issuer = $"https://login.microsoftonline.us/{TenantId}/v2.0";
    var token = CreateToken("jwt", issuer, TenantId);

    // Act & Assert
    Assert.Equal(issuer, validator(issuer, token, new TokenValidationParameters()));
  }

  // Teste para verificar que consumers aceita o tenant das contas pessoais
  [Fact]
  public void Validator_Consumers_AcceptsPersonalAccountsTenant()
  {
    // Arrange
    var validator = CreateValidator("consumers");
    var token = CreateToken("jwt", V2Issuer(ConsumersTenantId), ConsumersTenantId);

    // Act & Assert
    Assert.Equal(V2Issuer(ConsumersTenantId), validator(V2Issuer(ConsumersTenantId), token, new TokenValidationParameters()));
  }

  // Teste para verificar que common aceita também o tenant das contas pessoais
  [Fact]
  public void Validator_Common_AcceptsPersonalAccountsTenant()
  {
    // Arrange
    var validator = CreateValidator("common");
    var token = CreateToken("jwt", V2Issuer(ConsumersTenantId), ConsumersTenantId);

    // Act & Assert
    Assert.Equal(V2Issuer(ConsumersTenantId), validator(V2Issuer(ConsumersTenantId), token, new TokenValidationParameters()));
  }

  #endregion

  #region Rejected

  // Teste para verificar que um token sem tid é recusado, nos dois formatos
  [Theory]
  [InlineData("jwt")]
  [InlineData("legacy")]
  public void Validator_WithoutTenantClaim_ShouldThrow(string kind)
  {
    // Arrange
    var validator = CreateValidator();
    var token = CreateToken(kind, V2Issuer(TenantId), null);

    // Act
    var ex = Reject(validator, V2Issuer(TenantId), token);

    // Assert
    Assert.Equal("OpenId.Entra.Tenant.Invalid", ex.Message);
    Assert.Equal(V2Issuer(TenantId), ex.InvalidIssuer);
  }

  // Teste para verificar que um tid que não é um GUID é recusado, mesmo com o emissor montado a partir dele
  [Theory]
  [InlineData("jwt", "contoso.onmicrosoft.com")]
  [InlineData("jwt", "{tenantid}")]
  [InlineData("jwt", "11111111222233334444555555555555")]
  [InlineData("legacy", "contoso.onmicrosoft.com")]
  public void Validator_WithInvalidTenantClaim_ShouldThrow(string kind, string tenant)
  {
    // Arrange
    var validator = CreateValidator();
    var token = CreateToken(kind, V2Issuer(tenant), tenant);

    // Act
    var ex = Reject(validator, V2Issuer(tenant), token);

    // Assert
    Assert.Equal("OpenId.Entra.Tenant.Invalid", ex.Message);
  }

  // Teste para verificar que um tid que não é texto é recusado
  [Fact]
  public void Validator_WithNonStringTenantClaim_ShouldThrow()
  {
    // Arrange
    var validator = CreateValidator();
    var token = CreateToken("jwt", V2Issuer(TenantId), 12345);

    // Act
    var ex = Reject(validator, V2Issuer(TenantId), token);

    // Assert
    Assert.Equal("OpenId.Entra.Tenant.Invalid", ex.Message);
  }

  // Teste para verificar que um token de outro tipo (ou nenhum) é recusado
  [Fact]
  public void Validator_WithUnknownTokenType_ShouldThrow()
  {
    // Arrange
    var validator = CreateValidator();

    // Act
    var ex = Reject(validator, V2Issuer(TenantId), null);

    // Assert
    Assert.Equal("OpenId.Entra.Tenant.Invalid", ex.Message);
  }

  // Teste para verificar que um emissor que não confere com o tid é recusado, nos dois formatos
  [Theory]
  [InlineData("jwt")]
  [InlineData("legacy")]
  public void Validator_WithIssuerOfAnotherTenant_ShouldThrow(string kind)
  {
    // Arrange - o token diz ser de um tenant e traz o emissor de outro
    var validator = CreateValidator();
    var other = "99999999-8888-7777-6666-555555555555";
    var token = CreateToken(kind, V2Issuer(other), TenantId);

    // Act
    var ex = Reject(validator, V2Issuer(other), token);

    // Assert
    Assert.Equal("OpenId.Entra.Issuer.Invalid", ex.Message);
    Assert.Equal(V2Issuer(other), ex.InvalidIssuer);
  }

  // Teste para verificar que a comparação do emissor é exata
  [Theory]
  [InlineData("https://login.microsoftonline.com/11111111-2222-3333-4444-555555555555/v2.0/")]
  [InlineData("https://LOGIN.microsoftonline.com/11111111-2222-3333-4444-555555555555/v2.0")]
  [InlineData("http://login.microsoftonline.com/11111111-2222-3333-4444-555555555555/v2.0")]
  [InlineData("https://login.microsoftonline.com/11111111-2222-3333-4444-555555555555")]
  [InlineData("https://sts.windows.net/11111111-2222-3333-4444-555555555555")]
  [InlineData("https://login.microsoftonline.com/common/v2.0")]
  [InlineData("https://login.microsoftonline.com/{tenantid}/v2.0")]
  [InlineData("")]
  public void Validator_WithIssuerNotExactlyMatching_ShouldThrow(string issuer)
  {
    // Arrange
    var validator = CreateValidator();
    var token = CreateToken("jwt", V2Issuer(TenantId), TenantId);

    // Act
    var ex = Reject(validator, issuer, token);

    // Assert
    Assert.Equal("OpenId.Entra.Issuer.Invalid", ex.Message);
  }

  // Teste para verificar que o emissor v1 é recusado fora da nuvem pública
  [Fact]
  public void Validator_OnSovereignCloud_RejectsV1Issuer()
  {
    // Arrange
    var validator = CreateValidator(instance: "https://login.microsoftonline.us/");
    var token = CreateToken("jwt", V1Issuer(TenantId), TenantId);

    // Act
    var ex = Reject(validator, V1Issuer(TenantId), token);

    // Assert
    Assert.Equal("OpenId.Entra.Issuer.Invalid", ex.Message);
  }

  // Teste para verificar que consumers recusa o tenant de uma organização
  [Fact]
  public void Validator_Consumers_RejectsOrganizationTenant()
  {
    // Arrange
    var validator = CreateValidator("consumers");
    var token = CreateToken("jwt", V2Issuer(TenantId), TenantId);

    // Act
    var ex = Reject(validator, V2Issuer(TenantId), token);

    // Assert
    Assert.Equal("OpenId.Entra.Tenant.Invalid", ex.Message);
  }

  // Teste para verificar que organizations recusa o tenant das contas pessoais, nos dois formatos
  [Theory]
  [InlineData("jwt")]
  [InlineData("legacy")]
  public void Validator_Organizations_RejectsPersonalAccountsTenant(string kind)
  {
    // Arrange
    var validator = CreateValidator("organizations");
    var token = CreateToken(kind, V2Issuer(ConsumersTenantId), ConsumersTenantId);

    // Act
    var ex = Reject(validator, V2Issuer(ConsumersTenantId), token);

    // Assert
    Assert.Equal("OpenId.Entra.Tenant.Invalid", ex.Message);
  }

  #endregion

  #region AllowedTenants

  /// <summary>
  /// Tenant de outra organização, fora da lista dos testes.
  /// </summary>
  private const string OtherTenantId = "99999999-8888-7777-6666-555555555555";

  /// <summary>
  /// Cria o validador com a lista fechada de tenants, como o pacote o aplica aos handlers.
  /// </summary>
  /// <param name="tenantAlias">Apelido multi-tenant.</param>
  /// <param name="allowedTenants">Itens de <see cref="EntraOptions.AllowedTenants"/>.</param>
  /// <returns>Validador de emissor.</returns>
  private static IssuerValidator CreateAllowedValidator(string tenantAlias, params string[] allowedTenants) =>
    new EntraOptions { TenantId = tenantAlias, AllowedTenants = allowedTenants }.ResolveIssuerValidator()!;

  // Testa se um tenant da lista é aceito com o emissor v2 e com o v1, nos dois formatos de token
  [Theory]
  [InlineData("jwt", true)]
  [InlineData("jwt", false)]
  [InlineData("legacy", true)]
  [InlineData("legacy", false)]
  public void Validator_AllowedTenants_WithListedTenant_ReturnsIssuer(string kind, bool v2)
  {
    // Arrange
    var validator = CreateAllowedValidator("organizations", TenantId, OtherTenantId);
    var issuer = v2 ? V2Issuer(TenantId) : V1Issuer(TenantId);
    var token = CreateToken(kind, issuer, TenantId);

    // Act & Assert
    Assert.Equal(issuer, validator(issuer, token, new TokenValidationParameters()));
  }

  // Testa se a lista compara o valor do GUID: um item em maiúsculas aceita o tid em minúsculas
  [Fact]
  public void Validator_AllowedTenants_WithUpperCaseItem_AcceptsLowerCaseTenant()
  {
    // Arrange
    var tenant = "aaaaaaaa-2222-3333-4444-555555555555";
    var validator = CreateAllowedValidator("common", " AAAAAAAA-2222-3333-4444-555555555555 ");
    var token = CreateToken("jwt", V2Issuer(tenant), tenant);

    // Act & Assert
    Assert.Equal(V2Issuer(tenant), validator(V2Issuer(tenant), token, new TokenValidationParameters()));
  }

  // Testa se um tenant fora da lista é recusado com o emissor v2 e com o v1, nos dois formatos de token
  [Theory]
  [InlineData("jwt", true)]
  [InlineData("jwt", false)]
  [InlineData("legacy", true)]
  [InlineData("legacy", false)]
  public void Validator_AllowedTenants_WithUnlistedTenant_ShouldThrow(string kind, bool v2)
  {
    // Arrange
    var validator = CreateAllowedValidator("organizations", TenantId);
    var issuer = v2 ? V2Issuer(OtherTenantId) : V1Issuer(OtherTenantId);
    var token = CreateToken(kind, issuer, OtherTenantId);

    // Act
    var ex = Reject(validator, issuer, token);

    // Assert
    Assert.Equal("OpenId.Entra.Tenant.NotAllowed", ex.Message);
    Assert.Equal(issuer, ex.InvalidIssuer);
  }

  // Testa se o tid que não é GUID é recusado antes da lista, com a mensagem de tenant inválido
  [Fact]
  public void Validator_AllowedTenants_WithoutTenantClaim_ShouldThrowTenantInvalid()
  {
    // Arrange
    var validator = CreateAllowedValidator("common", TenantId);
    var token = CreateToken("jwt", V2Issuer(TenantId), null);

    // Act
    var ex = Reject(validator, V2Issuer(TenantId), token);

    // Assert
    Assert.Equal("OpenId.Entra.Tenant.Invalid", ex.Message);
  }

  // Testa se a regra do apelido vale depois da lista: organizations recusa as contas pessoais mesmo se listadas
  [Fact]
  public void Validator_AllowedTenants_Organizations_RejectsListedPersonalAccountsTenant()
  {
    // Arrange
    var validator = CreateAllowedValidator("organizations", TenantId, ConsumersTenantId);
    var token = CreateToken("jwt", V2Issuer(ConsumersTenantId), ConsumersTenantId);

    // Act
    var ex = Reject(validator, V2Issuer(ConsumersTenantId), token);

    // Assert
    Assert.Equal("OpenId.Entra.Tenant.Invalid", ex.Message);
  }

  // Testa se a igualdade do emissor vale depois da lista: um tenant listado com o emissor de outro é recusado
  [Fact]
  public void Validator_AllowedTenants_WithIssuerOfAnotherTenant_ShouldThrowIssuerInvalid()
  {
    // Arrange
    var validator = CreateAllowedValidator("common", TenantId, OtherTenantId);
    var token = CreateToken("jwt", V2Issuer(OtherTenantId), TenantId);

    // Act
    var ex = Reject(validator, V2Issuer(OtherTenantId), token);

    // Assert
    Assert.Equal("OpenId.Entra.Issuer.Invalid", ex.Message);
  }

  // Testa se, sem a validação do startup, os itens que não são GUID ficam de fora e uma lista sem nenhum recusa todos
  [Fact]
  public void Validator_AllowedTenants_WithoutAnyGuid_RejectsEveryTenant()
  {
    // Arrange
    var validator = CreateAllowedValidator("common", "contoso.onmicrosoft.com", "");
    var token = CreateToken("jwt", V2Issuer(TenantId), TenantId);

    // Act
    var ex = Reject(validator, V2Issuer(TenantId), token);

    // Assert
    Assert.Equal("OpenId.Entra.Tenant.NotAllowed", ex.Message);
  }

  // Testa se o conjunto nulo aceita qualquer tenant e o conjunto vazio não aceita nenhum
  [Fact]
  public void Create_WithNullOrEmptySet_AcceptsAnyOrNoTenant()
  {
    // Arrange
    var any = EntraIssuerValidator.Create(EntraOptions.DefaultInstance, "common", null);
    var none = EntraIssuerValidator.Create(EntraOptions.DefaultInstance, "common", new HashSet<Guid>());
    var token = CreateToken("jwt", V2Issuer(TenantId), TenantId);

    // Act
    var accepted = any(V2Issuer(TenantId), token, new TokenValidationParameters());
    var ex = Reject(none, V2Issuer(TenantId), token);

    // Assert
    Assert.Equal(V2Issuer(TenantId), accepted);
    Assert.Equal("OpenId.Entra.Tenant.NotAllowed", ex.Message);
  }

  #endregion

  #region Token Handler

  // Teste para verificar que o validador é usado pelo JsonWebTokenHandler e que a recusa chega como falha de emissor
  [Fact]
  public async Task Validator_ThroughJsonWebTokenHandler_AcceptsTenantIssuerAndRejectsMismatch()
  {
    // Arrange - o emissor do documento de descoberta de common, com o marcador, como os handlers o informam
    var key = new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32));
    var handler = new JsonWebTokenHandler();
    var parameters = new TokenValidationParameters
    {
      ValidIssuer = "https://login.microsoftonline.com/{tenantid}/v2.0",
      IssuerValidator = CreateValidator(),
      IssuerSigningKey = key,
      ValidateAudience = false,
      ValidateLifetime = false
    };

    string Sign(string issuer) => handler.CreateToken(new SecurityTokenDescriptor
    {
      Issuer = issuer,
      Claims = new Dictionary<string, object> { ["tid"] = TenantId },
      SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256)
    });

    // Act
    var accepted = await handler.ValidateTokenAsync(Sign(V2Issuer(TenantId)), parameters);
    var rejected = await handler.ValidateTokenAsync(Sign(V2Issuer("99999999-8888-7777-6666-555555555555")), parameters);

    // Assert
    Assert.True(accepted.IsValid, accepted.Exception?.Message);
    Assert.Equal(V2Issuer(TenantId), accepted.Issuer);
    Assert.False(rejected.IsValid);
    Assert.IsType<SecurityTokenInvalidIssuerException>(rejected.Exception);
  }

  #endregion
}
