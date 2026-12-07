using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Tooark.Securities.OpenId.Internal;
using Tooark.Securities.OpenId.Options;

namespace Tooark.Tests.Securities.OpenId.Options;

public class EntraSigningKeyValidatorTests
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
  /// Destinatário dos tokens da API de exemplo.
  /// </summary>
  private const string ClientId = "api-client-id";

  /// <summary>
  /// Endereço do documento de descoberta de <c>common</c>, o que o handler usa com o apelido.
  /// </summary>
  private const string MetadataAddress = "https://login.microsoftonline.com/common/v2.0/.well-known/openid-configuration";

  /// <summary>
  /// Endereço do JWKS publicado no documento de descoberta.
  /// </summary>
  private const string JwksUri = "https://login.microsoftonline.com/common/discovery/v2.0/keys";

  /// <summary>
  /// Emissor das chaves compartilhadas e do documento de descoberta multi-tenant, como o Entra publica.
  /// </summary>
  private const string TemplateIssuer = "https://login.microsoftonline.com/{tenantid}/v2.0";

  /// <summary>
  /// Chave compartilhada entre os tenants, com o emissor com o marcador <c>{tenantid}</c>.
  /// </summary>
  private static readonly RSA SharedKey = RSA.Create(2048);

  /// <summary>
  /// Chave exclusiva das contas pessoais, com o emissor do tenant delas.
  /// </summary>
  private static readonly RSA ConsumersKey = RSA.Create(2048);

  /// <summary>
  /// Chave publicada sem a propriedade <c>issuer</c>.
  /// </summary>
  private static readonly RSA PlainKey = RSA.Create(2048);

  /// <summary>
  /// Certificado da chave das contas pessoais, publicado no <c>x5c</c> como o Entra faz: com ele, o JWKS vira uma
  /// <see cref="X509SecurityKey"/> e uma <see cref="RsaSecurityKey"/>, as duas com o <c>kid</c> do JWK.
  /// </summary>
  private static readonly X509Certificate2 ConsumersCertificate =
    new CertificateRequest("CN=consumers", ConsumersKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
      .CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));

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
  /// Monta o JWKS no formato que o Entra publica: RSA, com <c>kid</c>, o certificado em <c>x5c</c> quando
  /// informado e, quando informado, <c>issuer</c>.
  /// </summary>
  /// <returns>O JWKS em JSON, com as três chaves de teste.</returns>
  private static string JwksJson()
  {
    static Dictionary<string, object> Jwk(RSA rsa, string kid, string? issuer, X509Certificate2? certificate = null)
    {
      var parameters = rsa.ExportParameters(false);
      var jwk = new Dictionary<string, object>
      {
        ["kty"] = "RSA",
        ["use"] = "sig",
        ["kid"] = kid,
        ["n"] = Base64UrlEncoder.Encode(parameters.Modulus),
        ["e"] = Base64UrlEncoder.Encode(parameters.Exponent),
        ["cloud_instance_name"] = "microsoftonline.com"
      };

      if (certificate is not null)
      {
        jwk["x5t"] = Base64UrlEncoder.Encode(certificate.GetCertHash());
        jwk["x5c"] = new[] { Convert.ToBase64String(certificate.RawData) };
      }

      if (issuer is not null)
      {
        jwk["issuer"] = issuer;
      }

      return jwk;
    }

    return JsonSerializer.Serialize(new
    {
      keys = new[]
      {
        Jwk(SharedKey, "shared", TemplateIssuer),
        Jwk(ConsumersKey, "consumers", V2Issuer(ConsumersTenantId), ConsumersCertificate),
        Jwk(PlainKey, "plain", null)
      }
    });
  }

  /// <summary>
  /// Documento de descoberta de <c>common</c>, com o emissor com o marcador.
  /// </summary>
  private static readonly string DiscoveryJson = JsonSerializer.Serialize(new Dictionary<string, object>
  {
    ["issuer"] = TemplateIssuer,
    ["jwks_uri"] = JwksUri,
    ["authorization_endpoint"] = "https://login.microsoftonline.com/common/oauth2/v2.0/authorize",
    ["token_endpoint"] = "https://login.microsoftonline.com/common/oauth2/v2.0/token"
  });

  /// <summary>
  /// Leitor de documentos em memória: devolve o documento de descoberta e o JWKS sem rede.
  /// </summary>
  private sealed class InMemoryDocumentRetriever : IDocumentRetriever
  {
    public Task<string> GetDocumentAsync(string address, CancellationToken cancel) => address switch
    {
      MetadataAddress => Task.FromResult(DiscoveryJson),
      JwksUri => Task.FromResult(JwksJson()),
      _ => throw new InvalidOperationException(address)
    };
  }

  /// <summary>
  /// Gerenciador de configuração como o do handler: lê e interpreta os documentos com o retriever do
  /// Microsoft.IdentityModel, que guarda as propriedades desconhecidas do JWK (como <c>issuer</c>).
  /// </summary>
  /// <returns>Gerenciador de configuração em memória.</returns>
  private static ConfigurationManager<OpenIdConnectConfiguration> CreateConfigurationManager() =>
    new(MetadataAddress, new OpenIdConnectConfigurationRetriever(), new InMemoryDocumentRetriever());

  /// <summary>
  /// Lê a configuração como o handler a recebe.
  /// </summary>
  /// <returns>Configuração com o documento de descoberta e o JWKS.</returns>
  private static Task<OpenIdConnectConfiguration> ReadConfigurationAsync() =>
    CreateConfigurationManager().GetConfigurationAsync(CancellationToken.None);

  /// <summary>
  /// Opções do Entra com qualquer tenant, como uma API SaaS as configura.
  /// </summary>
  /// <param name="configure">Callback do consumidor no handler de API, opcional.</param>
  /// <returns>Opções do preset.</returns>
  private static EntraOptions CreateOptions(Action<JwtBearerOptions>? configure = null) => new()
  {
    TenantId = "common",
    AllowAnyTenant = true,
    ClientId = ClientId,
    ConfigureJwtBearer = configure
  };

  /// <summary>
  /// Parâmetros de validação do handler de API, montados pelo preset e com o gerenciador de configuração que o
  /// <c>JwtBearerHandler</c> repassa ao <see cref="JsonWebTokenHandler"/>.
  /// </summary>
  /// <param name="options">Opções do preset; nulas para as padrão.</param>
  /// <returns>Parâmetros de validação prontos para o handler.</returns>
  private static TokenValidationParameters CreateParameters(EntraOptions? options = null)
  {
    var target = new JwtBearerOptions();
    (options ?? CreateOptions()).ConfigureHandler(target);

    var parameters = target.TokenValidationParameters.Clone();
    parameters.ConfigurationManager = CreateConfigurationManager();

    return parameters;
  }

  /// <summary>
  /// Cria um token assinado com a chave informada, com o emissor e o tenant informados.
  /// </summary>
  /// <param name="key">Chave RSA que assina.</param>
  /// <param name="kid">Identificador da chave no cabeçalho.</param>
  /// <param name="issuer">Emissor do token.</param>
  /// <param name="tenant">Valor da claim <c>tid</c>.</param>
  /// <returns>Token assinado.</returns>
  private static string Sign(RSA key, string kid, string issuer, string tenant) => new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
  {
    Issuer = issuer,
    Audience = ClientId,
    Claims = new Dictionary<string, object> { ["tid"] = tenant },
    SigningCredentials = new SigningCredentials(new RsaSecurityKey(key) { KeyId = kid }, SecurityAlgorithms.RsaSha256)
  });

  /// <summary>
  /// Valida o token como o handler de API: <see cref="JsonWebTokenHandler.ValidateTokenAsync(string, TokenValidationParameters)"/>.
  /// </summary>
  /// <param name="token">Token assinado.</param>
  /// <param name="parameters">Parâmetros de validação; nulos para os do preset.</param>
  /// <returns>Resultado da validação.</returns>
  private static Task<TokenValidationResult> ValidateAsync(string token, TokenValidationParameters? parameters = null) =>
    new JsonWebTokenHandler().ValidateTokenAsync(token, parameters ?? CreateParameters());

  /// <summary>
  /// Cria um token sem assinatura com as claims informadas, para chamar a conferência direto.
  /// </summary>
  /// <param name="issuer">Emissor do token.</param>
  /// <param name="claims">Claims do payload.</param>
  /// <returns>Token pronto para a conferência.</returns>
  private static JsonWebToken CreateToken(string issuer, Dictionary<string, object> claims) =>
    new(new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor { Issuer = issuer, Claims = claims }));

  #endregion

  #region Token Handler

  // Teste para verificar que a chave compartilhada (emissor com o marcador) assina pelo tenant do token
  [Fact]
  public async Task ValidateToken_WithSharedKey_ShouldAcceptTenantIssuer()
  {
    // Arrange
    var parameters = CreateParameters();

    // Act
    var result = await ValidateAsync(Sign(SharedKey, "shared", V2Issuer(TenantId), TenantId), parameters);

    // Assert - a conferência roda com ValidateIssuerSigningKey desligado, o padrão dos handlers
    Assert.False(parameters.ValidateIssuerSigningKey);
    Assert.True(result.IsValid, result.Exception?.Message);
  }

  // Teste para verificar que a chave exclusiva de um tenant assina pelo próprio tenant
  [Fact]
  public async Task ValidateToken_WithTenantKeyOfSameTenant_ShouldAccept()
  {
    // Act - a chave publicada com x5c, como as do Entra
    var result = await ValidateAsync(Sign(ConsumersKey, "consumers", V2Issuer(ConsumersTenantId), ConsumersTenantId));

    // Assert
    Assert.True(result.IsValid, result.Exception?.Message);
    Assert.Equal("consumers", result.SecurityToken.SigningKey.KeyId);
  }

  // Teste para verificar que a chave exclusiva de um tenant não assina por outro, mesmo com emissor e tid coerentes
  [Fact]
  public async Task ValidateToken_WithTenantKeyOfAnotherTenant_ShouldReject()
  {
    // Act - o validador de emissor aceitaria: o emissor confere com o tid; só a chave denuncia
    var result = await ValidateAsync(Sign(ConsumersKey, "consumers", V2Issuer(TenantId), TenantId));

    // Assert
    Assert.False(result.IsValid);
    var exception = Assert.IsType<SecurityTokenInvalidIssuerException>(result.Exception);
    Assert.Equal("OpenId.Entra.SigningKey.Invalid", exception.Message);
    Assert.Equal(V2Issuer(TenantId), exception.InvalidIssuer);
  }

  // Teste para verificar que a chave publicada sem issuer não restringe o tenant
  [Fact]
  public async Task ValidateToken_WithKeyWithoutIssuer_ShouldAccept()
  {
    // Act
    var result = await ValidateAsync(Sign(PlainKey, "plain", V2Issuer(TenantId), TenantId));

    // Assert
    Assert.True(result.IsValid, result.Exception?.Message);
  }

  // Teste para verificar que o token v1 (sts.windows.net) é comparado com o emissor do documento de descoberta
  [Fact]
  public async Task ValidateToken_V1TokenWithSharedKey_ShouldAccept()
  {
    // Act
    var result = await ValidateAsync(Sign(SharedKey, "shared", V1Issuer(TenantId), TenantId));

    // Assert
    Assert.True(result.IsValid, result.Exception?.Message);
  }

  // Teste para verificar que o token v1 também é recusado com a chave exclusiva de outro tenant
  [Fact]
  public async Task ValidateToken_V1TokenWithTenantKeyOfAnotherTenant_ShouldReject()
  {
    // Act
    var result = await ValidateAsync(Sign(ConsumersKey, "consumers", V1Issuer(TenantId), TenantId));

    // Assert
    Assert.False(result.IsValid);
    Assert.Equal("OpenId.Entra.SigningKey.Invalid", Assert.IsType<SecurityTokenInvalidIssuerException>(result.Exception).Message);
  }

  /// <summary>
  /// Parâmetros do handler de API com a lista fechada de tenants, como uma API para poucas organizações os configura.
  /// </summary>
  /// <param name="allowedTenants">Itens de <see cref="EntraOptions.AllowedTenants"/>.</param>
  /// <returns>Parâmetros de validação prontos para o handler.</returns>
  private static TokenValidationParameters CreateAllowedParameters(params string[] allowedTenants) => CreateParameters(new EntraOptions
  {
    TenantId = "common",
    AllowedTenants = allowedTenants,
    ClientId = ClientId
  });

  // Testa se, com AllowedTenants, um tenant da lista é aceito com os emissores v2 e v1 pelo handler de API
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task ValidateToken_AllowedTenants_WithListedTenant_ShouldAccept(bool v2)
  {
    // Arrange
    var issuer = v2 ? V2Issuer(TenantId) : V1Issuer(TenantId);

    // Act
    var result = await ValidateAsync(Sign(SharedKey, "shared", issuer, TenantId), CreateAllowedParameters(TenantId));

    // Assert
    Assert.True(result.IsValid, result.Exception?.Message);
    Assert.Equal(issuer, result.Issuer);
  }

  // Testa se, com AllowedTenants, um tenant fora da lista é recusado como falha de emissor
  [Fact]
  public async Task ValidateToken_AllowedTenants_WithUnlistedTenant_ShouldReject()
  {
    // Act
    var result = await ValidateAsync(
      Sign(SharedKey, "shared", V2Issuer(ConsumersTenantId), ConsumersTenantId),
      CreateAllowedParameters(TenantId));

    // Assert
    Assert.False(result.IsValid);
    Assert.Equal("OpenId.Entra.Tenant.NotAllowed", Assert.IsType<SecurityTokenInvalidIssuerException>(result.Exception).Message);
  }

  // Testa se, com AllowedTenants, a chave exclusiva de outro tenant continua recusada para um tenant da lista
  [Fact]
  public async Task ValidateToken_AllowedTenants_WithTenantKeyOfAnotherTenant_ShouldReject()
  {
    // Act - o tenant está na lista e o emissor confere com o tid; só a chave denuncia
    var result = await ValidateAsync(Sign(ConsumersKey, "consumers", V2Issuer(TenantId), TenantId), CreateAllowedParameters(TenantId));

    // Assert
    Assert.False(result.IsValid);
    Assert.Equal("OpenId.Entra.SigningKey.Invalid", Assert.IsType<SecurityTokenInvalidIssuerException>(result.Exception).Message);
  }

  // Teste para verificar que o handler legado (JwtSecurityTokenHandler) também passa a configuração à conferência
  [Fact]
  public async Task ValidateToken_ThroughJwtSecurityTokenHandler_ShouldRejectTenantKeyOfAnotherTenant()
  {
    // Arrange
    var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };

    // Act
    var accepted = await handler.ValidateTokenAsync(Sign(SharedKey, "shared", V2Issuer(TenantId), TenantId), CreateParameters());
    var rejected = await handler.ValidateTokenAsync(Sign(ConsumersKey, "consumers", V2Issuer(TenantId), TenantId), CreateParameters());

    // Assert
    Assert.True(accepted.IsValid, accepted.Exception?.Message);
    Assert.False(rejected.IsValid);
    Assert.Equal("OpenId.Entra.SigningKey.Invalid", Assert.IsType<SecurityTokenInvalidIssuerException>(rejected.Exception).Message);
  }

  #endregion

  #region Composition

  // Teste para verificar que o IssuerSigningKeyValidator do consumidor, informado no callback, continua rodando
  [Fact]
  public async Task ValidateToken_WithConsumerKeyValidator_ShouldRunBoth()
  {
    // Arrange
    var calls = 0;
    var parameters = CreateParameters(CreateOptions(bearer => bearer.TokenValidationParameters.IssuerSigningKeyValidator = (_, _, _) =>
    {
      calls++;
      return true;
    }));

    // Act
    var accepted = await ValidateAsync(Sign(SharedKey, "shared", V2Issuer(TenantId), TenantId), parameters);
    var rejected = await ValidateAsync(Sign(ConsumersKey, "consumers", V2Issuer(TenantId), TenantId), parameters);

    // Assert - na recusa a conferência falha antes, e o validador do consumidor não é chamado
    Assert.True(accepted.IsValid, accepted.Exception?.Message);
    Assert.False(rejected.IsValid);
    Assert.Equal("OpenId.Entra.SigningKey.Invalid", rejected.Exception?.Message);
    Assert.Equal(1, calls);
  }

  // Teste para verificar que o IssuerSigningKeyValidatorUsingConfiguration do consumidor é guardado e chamado
  [Fact]
  public async Task ValidateToken_WithConsumerKeyValidatorUsingConfiguration_ShouldRunBoth()
  {
    // Arrange
    BaseConfiguration? received = null;
    var parameters = CreateParameters(CreateOptions(bearer => bearer.TokenValidationParameters.IssuerSigningKeyValidatorUsingConfiguration = (_, _, _, configuration) =>
    {
      received = configuration;
      return true;
    }));

    // Act
    var accepted = await ValidateAsync(Sign(SharedKey, "shared", V2Issuer(TenantId), TenantId), parameters);
    var rejected = await ValidateAsync(Sign(ConsumersKey, "consumers", V2Issuer(TenantId), TenantId), parameters);

    // Assert
    Assert.True(accepted.IsValid, accepted.Exception?.Message);
    Assert.IsType<OpenIdConnectConfiguration>(received);
    Assert.False(rejected.IsValid);
    Assert.Equal("OpenId.Entra.SigningKey.Invalid", rejected.Exception?.Message);
  }

  // Teste para verificar que o validador informado antes do preset (outro Configure) também é guardado
  [Fact]
  public async Task ValidateToken_WithKeyValidatorSetBeforePreset_ShouldRunIt()
  {
    // Arrange
    var calls = 0;
    var target = new JwtBearerOptions();
    target.TokenValidationParameters.IssuerSigningKeyValidatorUsingConfiguration = (_, _, _, _) =>
    {
      calls++;
      return true;
    };

    CreateOptions().ConfigureHandler(target);
    var parameters = target.TokenValidationParameters.Clone();
    parameters.ConfigurationManager = CreateConfigurationManager();

    // Act
    var result = await ValidateAsync(Sign(SharedKey, "shared", V2Issuer(TenantId), TenantId), parameters);

    // Assert
    Assert.True(result.IsValid, result.Exception?.Message);
    Assert.Equal(1, calls);
  }

  // Teste para verificar que a recusa do validador do consumidor continua valendo
  [Fact]
  public async Task ValidateToken_WithConsumerKeyValidatorReturningFalse_ShouldReject()
  {
    // Arrange
    var parameters = CreateParameters(CreateOptions(bearer => bearer.TokenValidationParameters.IssuerSigningKeyValidator = (_, _, _) => false));

    // Act
    var result = await ValidateAsync(Sign(SharedKey, "shared", V2Issuer(TenantId), TenantId), parameters);

    // Assert
    Assert.False(result.IsValid);
    Assert.IsType<SecurityTokenInvalidSigningKeyException>(result.Exception);
  }

  // Teste para verificar que, sem validador do consumidor, roda a conferência padrão: nada com
  // ValidateIssuerSigningKey desligado, a validade do certificado da chave com ele ligado
  [Theory]
  [InlineData(false, true)]
  [InlineData(true, false)]
  public void Validator_WithoutConsumerValidator_ShouldApplyDefaultCertificateCheck(bool validateIssuerSigningKey, bool accepted)
  {
    // Arrange - certificado vencido, fora do JWKS: só a conferência padrão olha para ele
    using var rsa = RSA.Create(2048);
    var request = new CertificateRequest("CN=expired", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-10), DateTimeOffset.UtcNow.AddDays(-1));
    var parameters = CreateParameters();
    parameters.ValidateIssuerSigningKey = validateIssuerSigningKey;
    var token = CreateToken(V2Issuer(TenantId), new() { ["tid"] = TenantId });
    var validator = parameters.IssuerSigningKeyValidatorUsingConfiguration!;

    // Act
    var exception = Record.Exception(() => validator(new X509SecurityKey(certificate), token, parameters, new OpenIdConnectConfiguration()));

    // Assert
    if (accepted)
    {
      Assert.Null(exception);
    }
    else
    {
      Assert.IsType<SecurityTokenInvalidSigningKeyException>(exception);
    }
  }

  #endregion

  #region Edge Cases

  // Teste para verificar os casos que passam sem conferência, como na implementação de referência
  [Fact]
  public async Task ValidateSigningKeyIssuer_WithoutWhatToCompare_ShouldPass()
  {
    // Arrange
    var configuration = await ReadConfigurationAsync();
    var token = CreateToken(V2Issuer(TenantId), new() { ["tid"] = TenantId });
    var unknownKey = new RsaSecurityKey(RSA.Create(2048)) { KeyId = "unknown" };
    var consumersKey = new RsaSecurityKey(ConsumersKey) { KeyId = "consumers" };
    var withoutKeySet = new OpenIdConnectConfiguration { Issuer = TemplateIssuer };
    var blankIssuer = new OpenIdConnectConfiguration(DiscoveryJson)
    {
      JsonWebKeySet = new JsonWebKeySet("""{"keys":[{"kty":"RSA","kid":"consumers","n":"AQAB","e":"AQAB","issuer":"  "}]}""")
    };

    // Act & Assert - sem chave, sem configuração, configuração de outro tipo, chave fora do JWKS, sem JWKS, issuer em branco
    EntraSigningKeyValidator.ValidateSigningKeyIssuer(null, token, configuration);
    EntraSigningKeyValidator.ValidateSigningKeyIssuer(consumersKey, token, null);
    EntraSigningKeyValidator.ValidateSigningKeyIssuer(consumersKey, token, new OtherConfiguration());
    EntraSigningKeyValidator.ValidateSigningKeyIssuer(unknownKey, token, configuration);
    EntraSigningKeyValidator.ValidateSigningKeyIssuer(consumersKey, token, withoutKeySet);
    EntraSigningKeyValidator.ValidateSigningKeyIssuer(consumersKey, token, blankIssuer);
  }

  // Teste para verificar que, com chave e configuração, o token nulo é um erro de chamada
  [Fact]
  public async Task ValidateSigningKeyIssuer_WithNullToken_ShouldThrowArgumentNull()
  {
    // Arrange
    var configuration = await ReadConfigurationAsync();

    // Act & Assert
    Assert.Throws<ArgumentNullException>(() => EntraSigningKeyValidator.ValidateSigningKeyIssuer(new RsaSecurityKey(SharedKey) { KeyId = "shared" }, null, configuration));
  }

  // Teste para verificar as recusas pelo tid: ausente, com outra grafia repetida ou em token de tipo desconhecido
  [Theory]
  [InlineData("missing")]
  [InlineData("duplicated")]
  [InlineData("legacy-duplicated")]
  [InlineData("unknown-type")]
  public async Task ValidateSigningKeyIssuer_WithInvalidTenantClaim_ShouldReject(string kind)
  {
    // Arrange
    var configuration = await ReadConfigurationAsync();
    var key = new RsaSecurityKey(SharedKey) { KeyId = "shared" };
    SecurityToken token = kind switch
    {
      "missing" => CreateToken(V2Issuer(TenantId), new()),
      "duplicated" => CreateToken(V2Issuer(TenantId), new() { ["tid"] = TenantId, ["TID"] = ConsumersTenantId }),
      "legacy-duplicated" => new JwtSecurityToken(issuer: V2Issuer(TenantId), claims: [new Claim("tid", TenantId), new Claim("Tid", ConsumersTenantId)]),
      _ => new UnknownToken(V2Issuer(TenantId))
    };

    // Act
    var exception = Assert.Throws<SecurityTokenInvalidIssuerException>(() => EntraSigningKeyValidator.ValidateSigningKeyIssuer(key, token, configuration));

    // Assert
    Assert.Equal("OpenId.Entra.Tenant.Invalid", exception.Message);
  }

  // Teste para verificar a recusa do emissor que não traz o tid do token
  [Fact]
  public async Task ValidateSigningKeyIssuer_WithIssuerWithoutTenant_ShouldReject()
  {
    // Arrange
    var configuration = await ReadConfigurationAsync();
    var token = CreateToken(V2Issuer(ConsumersTenantId), new() { ["tid"] = TenantId });

    // Act
    var exception = Assert.Throws<SecurityTokenInvalidIssuerException>(() =>
      EntraSigningKeyValidator.ValidateSigningKeyIssuer(new RsaSecurityKey(SharedKey) { KeyId = "shared" }, token, configuration));

    // Assert
    Assert.Equal("OpenId.Entra.Issuer.Invalid", exception.Message);
  }

  // Teste para verificar que a conferência lê o issuer da chave a partir do JWKS em JSON, como o handler o recebe
  [Fact]
  public async Task Configuration_FromJson_ShouldKeepKeyIssuerAsText()
  {
    // Act
    var configuration = await ReadConfigurationAsync();
    var shared = configuration.JsonWebKeySet.Keys.Single(key => key.Kid == "shared");

    // Assert - toda chave de assinatura, inclusive a do certificado (x5c), tem o kid de um JWK do JWKS
    Assert.Equal(TemplateIssuer, configuration.Issuer);
    Assert.Equal(TemplateIssuer, Assert.IsType<string>(shared.AdditionalData["issuer"]));
    Assert.Contains(configuration.SigningKeys, key => key.KeyId == "shared");
    Assert.Contains(configuration.SigningKeys, key => key is X509SecurityKey && key.KeyId == "consumers");
    Assert.All(configuration.SigningKeys, key => Assert.Contains(configuration.JsonWebKeySet.Keys, jwk => jwk.Kid == key.KeyId));
  }

  // Teste para verificar a recusa também com a chave do certificado (x5c), a forma das chaves do Entra
  [Fact]
  public async Task ValidateSigningKeyIssuer_WithCertificateKeyOfAnotherTenant_ShouldReject()
  {
    // Arrange
    var configuration = await ReadConfigurationAsync();
    var certificateKey = configuration.SigningKeys.OfType<X509SecurityKey>().Single(key => key.KeyId == "consumers");
    var token = CreateToken(V2Issuer(TenantId), new() { ["tid"] = TenantId });

    // Act
    var exception = Assert.Throws<SecurityTokenInvalidIssuerException>(() => EntraSigningKeyValidator.ValidateSigningKeyIssuer(certificateKey, token, configuration));

    // Assert
    Assert.Equal("OpenId.Entra.SigningKey.Invalid", exception.Message);
  }

  /// <summary>
  /// Configuração que não é de OpenID Connect.
  /// </summary>
  private sealed class OtherConfiguration : BaseConfiguration
  {
  }

  /// <summary>
  /// Token de um tipo que a conferência não conhece.
  /// </summary>
  /// <param name="issuer">Emissor do token.</param>
  private sealed class UnknownToken(string issuer) : SecurityToken
  {
    public override string Id => "id";
    public override string Issuer => issuer;
    public override SecurityKey? SecurityKey => null;
    public override SecurityKey? SigningKey { get; set; }
    public override DateTime ValidFrom => DateTime.MinValue;
    public override DateTime ValidTo => DateTime.MaxValue;
  }

  #endregion

  #region Handlers

  // Teste para verificar que a conferência vai para os dois handlers só com AllowAnyTenant e um apelido
  [Theory]
  [InlineData("common", true, true)]
  [InlineData("organizations", true, true)]
  [InlineData("common", false, false)]
  [InlineData(TenantId, false, false)]
  public void ConfigureHandler_ShouldSetSigningKeyValidatorOnlyWithAllowAnyTenant(string tenant, bool allowAnyTenant, bool expected)
  {
    // Arrange
    var options = new EntraOptions { TenantId = tenant, AllowAnyTenant = allowAnyTenant, ClientId = ClientId, ClientSecret = "secret" };
    var oidc = new OpenIdConnectOptions();
    var jwt = new JwtBearerOptions();

    // Act
    options.ConfigureHandler(oidc);
    options.ConfigureHandler(jwt);

    // Assert
    Assert.Equal(expected, oidc.TokenValidationParameters.IssuerSigningKeyValidatorUsingConfiguration is not null);
    Assert.Equal(expected, jwt.TokenValidationParameters.IssuerSigningKeyValidatorUsingConfiguration is not null);
  }

  // Teste para verificar que o handler interativo recusa o id_token assinado com a chave de outro tenant
  [Fact]
  public async Task ConfigureHandler_OpenIdConnect_ShouldRejectTenantKeyOfAnotherTenant()
  {
    // Arrange - o handler interativo repassa o mesmo gerenciador de configuração ao JsonWebTokenHandler
    var target = new OpenIdConnectOptions();
    new EntraOptions { TenantId = "common", AllowAnyTenant = true, ClientId = ClientId, ClientSecret = "secret" }.ConfigureHandler(target);
    var parameters = target.TokenValidationParameters.Clone();
    parameters.ValidAudience = ClientId;
    parameters.ConfigurationManager = CreateConfigurationManager();

    // Act
    var accepted = await ValidateAsync(Sign(SharedKey, "shared", V2Issuer(TenantId), TenantId), parameters);
    var rejected = await ValidateAsync(Sign(ConsumersKey, "consumers", V2Issuer(TenantId), TenantId), parameters);

    // Assert
    Assert.True(accepted.IsValid, accepted.Exception?.Message);
    Assert.False(rejected.IsValid);
    Assert.Equal("OpenId.Entra.SigningKey.Invalid", rejected.Exception?.Message);
  }

  #endregion
}
