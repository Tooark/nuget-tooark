using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using Moq;
using Tooark.Exceptions;
using Tooark.Securities;
using Tooark.Securities.Dtos;
using Tooark.Securities.Options;
using MEOptions = Microsoft.Extensions.Options;

namespace Tooark.Tests.Securities;

public class JwtTokenServiceTests
{
  // Opções de configuração do JWT para testes simétricos
  private static JwtOptions GetSymmetricOptions() => new()
  {
    Algorithm = "HS256",
    Secret = "mysupersecretkey1234567890ABCDEF",
    Issuer = "TestIssuer",
    Audience = "TestAudience",
    ExpirationTime = 10
  };

  // Opções de configuração do JWT para testes assimétricos RS256
  private static JwtOptions GetAsymmetricRSOptions()
  {
    // Gera um par de chaves RSA temporárias para uso nos testes e exporta
    // para PKCS#8 (private) e SubjectPublicKeyInfo (public), codificando em Base64.
    using var rsa = RSA.Create(2048);

    var privateKeyBytes = rsa.ExportPkcs8PrivateKey();
    var publicKeyBytes = rsa.ExportSubjectPublicKeyInfo();

    return new JwtOptions
    {
      Algorithm = "RS256",
      PrivateKey = Convert.ToBase64String(privateKeyBytes),
      PublicKey = Convert.ToBase64String(publicKeyBytes),
      Issuer = "TestIssuer",
      Audience = "TestAudience",
      ExpirationTime = 10
    };
  }

  // Opções de configuração do JWT para testes assimétricos PS256
  private static JwtOptions GetAsymmetricPSOptions()
  {
    // Gera um par de chaves RSA temporárias para uso nos testes e exporta
    // para PKCS#8 (private) e SubjectPublicKeyInfo (public), codificando em Base64.
    using var rsa = RSA.Create(2048);

    var privateKeyBytes = rsa.ExportPkcs8PrivateKey();
    var publicKeyBytes = rsa.ExportSubjectPublicKeyInfo();

    return new JwtOptions
    {
      Algorithm = "PS256",
      PrivateKey = Convert.ToBase64String(privateKeyBytes),
      PublicKey = Convert.ToBase64String(publicKeyBytes),
      Issuer = "TestIssuer",
      Audience = "TestAudience",
      ExpirationTime = 10
    };
  }

  // Opções de configuração do JWT para testes assimétricos ES256
  private static JwtOptions GetAsymmetricESOptions()
  {
    // Gera um par de chaves ECDSA na curva do ES256 (P-256) e exporta para PKCS#8 (private) e
    // SubjectPublicKeyInfo (public), codificando em Base64. Sem a curva, o .NET gera P-521.
    using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    var privateKeyBytes = ecdsa.ExportPkcs8PrivateKey();
    var publicKeyBytes = ecdsa.ExportSubjectPublicKeyInfo();

    return new JwtOptions
    {
      Algorithm = "ES256",
      PrivateKey = Convert.ToBase64String(privateKeyBytes),
      PublicKey = Convert.ToBase64String(publicKeyBytes),
      Issuer = "TestIssuer",
      Audience = "TestAudience",
      ExpirationTime = 10
    };
  }

  // DTO de token JWT para testes
  private static JwtTokenDto GetTokenDto() => new(1, "user", 1);

  // Mock do logger para testes
  private static ILogger<JwtTokenService> GetMockLogger() => Mock.Of<ILogger<JwtTokenService>>();

  // Token JWT pré-gerado para testes de expiração
  private static readonly string JwtTokenExpired = "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJpZCI6IjEiLCJsb2dpbiI6InVzZXIiLCJzZWN1cml0eSI6IjEiLCJuYmYiOjE3NjE5Mjg0MDgsImV4cCI6MTc2MTkyODQ1MywiaWF0IjoxNzYxOTI4NDA4LCJpc3MiOiJUZXN0SXNzdWVyIiwiYXVkIjoiVGVzdEF1ZGllbmNlIn0.M1iGoekiVJ0RnCMgk52Kc8rWjYzkFa5P0xakILzXCsc";

  // Token JWT malformado para testes de erro
  private static readonly string MalformedToken = "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiIxMjM0NTY3ODkwIiwibmFtZSI6IkpvaG4gRG9lIiwiaWF0IjoxNTE2MjM5MDIyfQ.SflKxwRJSMeKKF2QT4fwpMeJf36POk6yJV_adQssw5c";

  // Opções inválidas para cenários de erro
  private class NullOptions : MEOptions.IOptions<JwtOptions>
  {
    public JwtOptions Value => null!;
  }

  // Só o algoritmo configurado é aceito: outro da mesma família, com a mesma chave, é recusado
  [Fact]
  public void Validate_ShouldRejectAnotherAlgorithmOfTheSameKey()
  {
    // Arrange: RS256 e PS256 com o mesmo par RSA; HS256 e HS512 com o mesmo segredo de 64 bytes
    var rs = GetAsymmetricRSOptions();
    var ps = new JwtOptions { Algorithm = "PS256", PrivateKey = rs.PrivateKey, PublicKey = rs.PublicKey, Issuer = rs.Issuer, Audience = rs.Audience, ExpirationTime = 10 };
    var segredo = new string('k', 64);
    var hs256 = new JwtOptions { Algorithm = "HS256", Secret = segredo, Issuer = "TestIssuer", Audience = "TestAudience", ExpirationTime = 10 };
    var hs512 = new JwtOptions { Algorithm = "HS512", Secret = segredo, Issuer = "TestIssuer", Audience = "TestAudience", ExpirationTime = 10 };
    JwtTokenService Servico(JwtOptions opcoes) => new(MEOptions.Options.Create(opcoes), GetMockLogger());

    // Act
    var tokenPs = Servico(ps).Create(GetTokenDto());
    var tokenHs512 = Servico(hs512).Create(GetTokenDto());

    // Assert
    Assert.Equal("Token.InvalidSignature", Servico(rs).Validate(tokenPs).ErrorToken);
    Assert.Equal("Token.InvalidSignature", Servico(hs256).Validate(tokenHs512).ErrorToken);
    Assert.Equal("", Servico(ps).Validate(tokenPs).ErrorToken);
    Assert.Equal("", Servico(hs512).Validate(tokenHs512).ErrorToken);
  }

  // Teste de criação e validação de token JWT simétrico
  [Fact]
  public void Create_And_Validate_Token_Symmetric_Should_Succeed()
  {
    // Arrange
    var options = MEOptions.Options.Create(GetSymmetricOptions());
    var service = new JwtTokenService(options, GetMockLogger());
    var dto = GetTokenDto();

    // Act
    var token = service.Create(dto);
    var result = service.Validate(token);

    // Assert
    Assert.NotNull(token);
    Assert.NotNull(result);
    Assert.Equal("", result.ErrorToken);
    Assert.Equal("1", result.Id);
    Assert.Equal("user", result.Login);
    Assert.Equal("1", result.Security);
  }

  // Teste de criação e validação de token JWT assimétrico RS
  [Fact]
  public void Create_And_Validate_Token_Asymmetric_RS_Should_Succeed()
  {
    // Arrange
    var options = MEOptions.Options.Create(GetAsymmetricRSOptions());
    var service = new JwtTokenService(options, GetMockLogger());
    var dto = GetTokenDto();

    // Act
    var token = service.Create(dto);
    var result = service.Validate(token);

    // Assert
    Assert.NotNull(token);
    Assert.NotNull(result);
    Assert.Equal("", result.ErrorToken);
    Assert.Equal("1", result.Id);
    Assert.Equal("user", result.Login);
    Assert.Equal("1", result.Security);
  }

  // Teste de criação e validação de token JWT assimétrico PS
  [Fact]
  public void Create_And_Validate_Token_Asymmetric_PS_Should_Succeed()
  {
    // Arrange
    var options = MEOptions.Options.Create(GetAsymmetricPSOptions());
    var service = new JwtTokenService(options, GetMockLogger());
    var dto = GetTokenDto();

    // Act
    var token = service.Create(dto);
    var result = service.Validate(token);

    // Assert
    Assert.NotNull(token);
    Assert.NotNull(result);
    Assert.Equal("", result.ErrorToken);
    Assert.Equal("1", result.Id);
    Assert.Equal("user", result.Login);
    Assert.Equal("1", result.Security);
  }

  // Teste de criação e validação de token JWT assimétrico ES
  [Fact]
  public void Create_And_Validate_Token_Asymmetric_ES_Should_Succeed()
  {
    // Arrange
    var options = MEOptions.Options.Create(GetAsymmetricESOptions());
    var service = new JwtTokenService(options, GetMockLogger());
    var dto = GetTokenDto();

    // Act
    var token = service.Create(dto);
    var result = service.Validate(token);

    // Assert
    Assert.NotNull(token);
    Assert.NotNull(result);
    Assert.Equal("", result.ErrorToken);
    Assert.Equal("1", result.Id);
    Assert.Equal("user", result.Login);
    Assert.Equal("1", result.Security);
  }

  // Teste de validação de token JWT com dados inválidos
  [Fact]
  public void Validate_Invalid_Token_Should_Return_Error()
  {
    // Arrange
    var options = MEOptions.Options.Create(GetSymmetricOptions());
    var service = new JwtTokenService(options, GetMockLogger());
    var invalidToken = "invalid.token.value";

    // Act
    var result = service.Validate(invalidToken);

    // Assert
    Assert.NotNull(result);
    Assert.NotNull(result.ErrorToken);
  }

  // Teste de validação de token JWT com token expirado
  [Fact]
  public void Validate_Expired_Token_Should_Return_ExpiredError()
  {
    // Arrange
    var options = MEOptions.Options.Create(GetSymmetricOptions());
    var service = new JwtTokenService(options, GetMockLogger());
    var token = JwtTokenExpired;

    // Act
    var result = service.Validate(token);

    // Assert
    Assert.NotNull(result);
    Assert.Equal("Token.Expired", result.ErrorToken);
  }

  // Teste de validação com audience incorreta (token inválido, não erro interno)
  [Fact]
  public void Validate_WithWrongAudience_ShouldReturnTokenInvalid()
  {
    // Arrange
    var options = MEOptions.Options.Create(GetSymmetricOptions());
    var service = new JwtTokenService(options, GetMockLogger());
    var token = service.Create(GetTokenDto());

    // Act - valida exigindo um audience diferente do usado na criação
    var result = service.Validate(token, "OutroAudience");

    // Assert - antes caía no catch genérico e reportava InternalServerError
    Assert.Equal("Token.Invalid", result.ErrorToken);
  }

  // Teste de validação de token assinado corretamente mas sem as claims esperadas
  [Fact]
  public void Validate_TokenWithoutExpectedClaims_ShouldReturnEmptyFields()
  {
    // Arrange - token válido (mesma chave/issuer/audience) porém sem as claims id/login/security
    var symmetricOptions = GetSymmetricOptions();
    var handler = new JwtSecurityTokenHandler();
    var keyBytes = Encoding.UTF8.GetBytes(symmetricOptions.Secret!);
    var descriptor = new SecurityTokenDescriptor
    {
      Expires = DateTime.UtcNow.AddMinutes(10),
      SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(keyBytes), symmetricOptions.Algorithm),
      Issuer = symmetricOptions.Issuer,
      Audience = symmetricOptions.Audience
    };
    var token = handler.WriteToken(handler.CreateToken(descriptor));

    var options = MEOptions.Options.Create(symmetricOptions);
    var service = new JwtTokenService(options, GetMockLogger());

    // Act
    var result = service.Validate(token);

    // Assert - antes lançava internamente e reportava InternalServerError; agora retorna campos vazios
    Assert.Equal("", result.ErrorToken);
    Assert.Equal("", result.Id);
    Assert.Equal("", result.Login);
    Assert.Equal("", result.Security);
  }

  // Teste de criação e validação sem logger fornecido (fallback interno para NullLogger)
  [Fact]
  public void Create_And_Validate_WithoutLogger_ShouldWork()
  {
    // Arrange
    var options = MEOptions.Options.Create(GetSymmetricOptions());
    var service = new JwtTokenService(options);

    // Act
    var token = service.Create(GetTokenDto());
    var result = service.Validate(token);

    // Assert
    Assert.Equal("", result.ErrorToken);
    Assert.Equal("1", result.Id);
  }

  // Teste de construtor sem Algorithm configurado (usa o padrão ES256 e falha com erro claro, sem NullReferenceException)
  [Fact]
  public void Constructor_WithoutAlgorithm_ShouldFailFastWithClearError()
  {
    // Arrange - apenas Secret configurado, sem Algorithm (padrão ES256, assimétrico sem chaves)
    var jwtOptions = new JwtOptions
    {
      Secret = "mysupersecretkey1234567890ABCDEF"
    };
    var options = MEOptions.Options.Create(jwtOptions);

    // Act & Assert - antes: NullReferenceException; agora fail-fast no startup com erro de configuração
    var ex = Assert.Throws<InternalServerErrorException>(() => new JwtTokenService(options, GetMockLogger()));
    Assert.Contains("Options.Jwt.KeysNotConfigured", ex.GetErrorMessages());
  }

  // Teste de construtor ECDsa sem nenhuma chave configurada (fail-fast igual ao RSA)
  [Fact]
  public void Constructor_AsymmetricES_WithoutKeys_ShouldThrowInternalServerErrorException()
  {
    // Arrange
    var jwtOptions = new JwtOptions
    {
      Algorithm = "ES256"
    };
    var options = MEOptions.Options.Create(jwtOptions);

    // Act & Assert - antes o construtor completava e a falha só aparecia no primeiro uso
    var ex = Assert.Throws<InternalServerErrorException>(() => new JwtTokenService(options, GetMockLogger()));
    Assert.Contains("Options.Jwt.KeysNotConfigured", ex.GetErrorMessages());
  }

  // Teste de secret simétrico abaixo do mínimo da RFC 7518 (falha no startup, sem erro obscuro em runtime)
  [Theory]
  [InlineData("HS256", 31)]
  [InlineData("HS384", 47)]
  [InlineData("HS512", 63)]
  public void Constructor_SymmetricWithShortSecret_ShouldThrowInternalServerErrorException(string algorithm, int secretLength)
  {
    // Arrange - secret um byte abaixo do mínimo exigido para o algoritmo
    var jwtOptions = new JwtOptions
    {
      Algorithm = algorithm,
      Secret = new string('x', secretLength)
    };
    var options = MEOptions.Options.Create(jwtOptions);

    // Act & Assert
    var ex = Assert.Throws<InternalServerErrorException>(() => new JwtTokenService(options, GetMockLogger()));
    Assert.Contains(ex.GetErrorMessages(), message => message.StartsWith("Options.Jwt.SecretTooShort"));
  }

  // Teste de secret simétrico no tamanho mínimo exato da RFC 7518
  [Theory]
  [InlineData("HS256", 32)]
  [InlineData("HS384", 48)]
  [InlineData("HS512", 64)]
  public void Constructor_SymmetricWithMinimumSecret_ShouldCreateInstance(string algorithm, int secretLength)
  {
    // Arrange
    var jwtOptions = new JwtOptions
    {
      Algorithm = algorithm,
      Secret = new string('x', secretLength)
    };
    var options = MEOptions.Options.Create(jwtOptions);

    // Act
    var service = new JwtTokenService(options, GetMockLogger());

    // Assert
    Assert.NotNull(service);
  }

  // Teste de construtor com opções nulas
  [Fact]
  public void Constructor_WithNullOptions_ShouldThrowInternalServerErrorException()
  {
    // Arrange
    var options = new NullOptions();

    // Act & Assert
    var ex = Assert.Throws<InternalServerErrorException>(() => new JwtTokenService(options, GetMockLogger()));
    Assert.Contains("Options.NotConfigured", ex.GetErrorMessages());
  }

  // Teste de construtor simétrico sem secret configurado
  [Fact]
  public void Constructor_SymmetricAlgorithmWithoutSecret_ShouldThrowInternalServerErrorException()
  {
    // Arrange
    var jwtOptions = new JwtOptions
    {
      Algorithm = "HS256",
      Secret = null
    };

    var options = MEOptions.Options.Create(jwtOptions);

    // Act & Assert
    var ex = Assert.Throws<InternalServerErrorException>(() => new JwtTokenService(options, GetMockLogger()));
    Assert.Contains("Options.Jwt.SecretNotConfigured", ex.GetErrorMessages());
  }

  // Teste de construtor assimétrico sem chave pública
  [Fact]
  public void Constructor_AsymmetricWithoutPublicKey_ShouldThrowInternalServerErrorException()
  {
    // Arrange
    var jwtOptions = new JwtOptions
    {
      Algorithm = "RS256",
      PublicKey = null,
      PrivateKey = null
    };

    var options = MEOptions.Options.Create(jwtOptions);

    // Act & Assert
    var ex = Assert.Throws<InternalServerErrorException>(() => new JwtTokenService(options, GetMockLogger()));
    Assert.Contains("Options.Jwt.KeysNotConfigured", ex.GetErrorMessages());
  }

  // Teste de construtor assimétrico RSA com chave menor que 2048 bits
  [Fact]
  public void Constructor_AsymmetricRS_WithSmallKey_ShouldThrowInternalServerErrorException()
  {
    // Arrange
    using var rsa = RSA.Create(1024);

    var privateKeyBytes = rsa.ExportPkcs8PrivateKey();
    var publicKeyBytes = rsa.ExportSubjectPublicKeyInfo();

    var jwtOptions = new JwtOptions
    {
      Algorithm = "RS256",
      PrivateKey = Convert.ToBase64String(privateKeyBytes),
      PublicKey = Convert.ToBase64String(publicKeyBytes)
    };

    var options = MEOptions.Options.Create(jwtOptions);

    // Act & Assert
    var ex = Assert.Throws<InternalServerErrorException>(() => new JwtTokenService(options, GetMockLogger()));
    Assert.Contains("Options.Jwt.PrivateKey.InvalidSize", ex.GetErrorMessages());
  }

  // Teste de construtor ECDsa com curva/tamanho incorreto
  [Fact]
  public void Constructor_AsymmetricES_WithWrongCurve_ShouldThrowInternalServerErrorException()
  {
    // Arrange
    using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    var privateKeyBytes = ecdsa.ExportPkcs8PrivateKey();
    var publicKeyBytes = ecdsa.ExportSubjectPublicKeyInfo();

    var jwtOptions = new JwtOptions
    {
      Algorithm = "ES384",
      PrivateKey = Convert.ToBase64String(privateKeyBytes),
      PublicKey = Convert.ToBase64String(publicKeyBytes)
    };

    var options = MEOptions.Options.Create(jwtOptions);

    // Act & Assert
    var ex = Assert.Throws<InternalServerErrorException>(() => new JwtTokenService(options, GetMockLogger()));
    Assert.Contains("Options.Jwt.PrivateKey.InvalidCurve;P-256;ES384;P-384", ex.GetErrorMessages());
  }

  // Teste de curva maior que a do algoritmo: o ES256 só aceita P-256 (RFC 7518), e validadores estritos recusariam
  [Theory]
  [InlineData("ES256", "nistP384", "P-384", "P-256")]
  [InlineData("ES256", "nistP521", "P-521", "P-256")]
  [InlineData("ES384", "nistP521", "P-521", "P-384")]
  [InlineData("ES512", "nistP384", "P-384", "P-521")]
  public void Constructor_AsymmetricES_WithLargerOrOtherCurve_ShouldThrowWithExpectedCurve(string algorithm, string curveName, string keyCurve, string expected)
  {
    // Arrange
    using var ecdsa = ECDsa.Create(ECCurve.CreateFromFriendlyName(curveName));
    var options = MEOptions.Options.Create(new JwtOptions
    {
      Algorithm = algorithm,
      PrivateKey = Convert.ToBase64String(ecdsa.ExportPkcs8PrivateKey()),
      PublicKey = Convert.ToBase64String(ecdsa.ExportSubjectPublicKeyInfo())
    });

    // Act & Assert
    var ex = Assert.Throws<InternalServerErrorException>(() => new JwtTokenService(options, GetMockLogger()));
    Assert.Contains($"Options.Jwt.PrivateKey.InvalidCurve;{keyCurve};{algorithm};{expected}", ex.GetErrorMessages());
  }

  // Teste de cada algoritmo ECDSA com a sua curva: emite e valida
  [Theory]
  [InlineData("ES256", "nistP256")]
  [InlineData("ES384", "nistP384")]
  [InlineData("ES512", "nistP521")]
  public void Constructor_AsymmetricES_WithMatchingCurve_ShouldCreateAndValidate(string algorithm, string curveName)
  {
    // Arrange
    using var ecdsa = ECDsa.Create(ECCurve.CreateFromFriendlyName(curveName));
    var options = MEOptions.Options.Create(new JwtOptions
    {
      Algorithm = algorithm,
      PrivateKey = Convert.ToBase64String(ecdsa.ExportPkcs8PrivateKey()),
      PublicKey = Convert.ToBase64String(ecdsa.ExportSubjectPublicKeyInfo())
    });

    // Act
    var exception = Record.Exception(() => new JwtTokenService(options, GetMockLogger()));

    // Assert
    Assert.Null(exception);
  }

  // Teste de construtor RSA com chaves inválidas
  [Fact]
  public void Constructor_AsymmetricRS_WithInvalidKeys_ShouldThrowInternalServerErrorException()
  {
    // Arrange
    var invalidBase64 = Convert.ToBase64String(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

    var jwtOptions = new JwtOptions
    {
      Algorithm = "RS256",
      PrivateKey = invalidBase64,
      PublicKey = invalidBase64
    };

    var options = MEOptions.Options.Create(jwtOptions);

    // Act & Assert
    var ex = Assert.Throws<InternalServerErrorException>(() => new JwtTokenService(options, GetMockLogger()));
    Assert.Contains("Options.Jwt.InvalidKey", ex.GetErrorMessages());
  }

  // Teste de criação de token com chave pública apenas (sem chave privada)
  [Fact]
  public void Create_AsymmetricPublicKeyOnly_ShouldThrowInternalServerErrorException()
  {
    // Arrange
    using var rsa = RSA.Create(2048);

    var publicKeyBytes = rsa.ExportSubjectPublicKeyInfo();

    var jwtOptions = new JwtOptions
    {
      Algorithm = "RS256",
      PublicKey = Convert.ToBase64String(publicKeyBytes),
      PrivateKey = null
    };

    var options = MEOptions.Options.Create(jwtOptions);
    var service = new JwtTokenService(options, GetMockLogger());

    // Act & Assert
    var ex = Assert.Throws<InternalServerErrorException>(() => service.Create(GetTokenDto()));
    Assert.Contains("Options.Jwt.KeyNotConfigured;PrivateKey", ex.GetErrorMessages());
  }

  // Teste de validação com assinatura inválida
  [Fact]
  public void Validate_WithWrongSignature_ShouldReturnInvalidSignatureError()
  {
    // Arrange
    var optionsSigning = MEOptions.Options.Create(new JwtOptions
    {
      Algorithm = "HS256",
      Secret = "mysupersecretkey1234567890ABCDEF",
      Issuer = "TestIssuer",
      Audience = "TestAudience",
      ExpirationTime = 10
    });

    var signingService = new JwtTokenService(optionsSigning, GetMockLogger());
    var token = signingService.Create(GetTokenDto());
    var optionsValidation = MEOptions.Options.Create(new JwtOptions
    {
      Algorithm = "HS256",
      Secret = "anothersecretkey1234567890ABCDEF",
      Issuer = "TestIssuer",
      Audience = "TestAudience",
      ExpirationTime = 10
    });

    var validationService = new JwtTokenService(optionsValidation, GetMockLogger());

    // Act
    var result = validationService.Validate(token);

    // Assert
    Assert.Equal("Token.InvalidSignature", result.ErrorToken);
  }

  // Teste de construtor RSA com chave pública menor que 2048 bits
  [Fact]
  public void Constructor_AsymmetricRS_WithSmallPublicKey_ShouldThrowInternalServerErrorException()
  {
    // Arrange
    using var rsaValid = RSA.Create(2048);
    using var rsaSmall = RSA.Create(1024);

    var privateKeyBytes = rsaValid.ExportPkcs8PrivateKey();
    var publicKeyBytes = rsaSmall.ExportSubjectPublicKeyInfo();

    var jwtOptions = new JwtOptions
    {
      Algorithm = "RS256",
      PrivateKey = Convert.ToBase64String(privateKeyBytes),
      PublicKey = Convert.ToBase64String(publicKeyBytes)
    };

    var options = MEOptions.Options.Create(jwtOptions);

    // Act & Assert
    var ex = Assert.Throws<InternalServerErrorException>(() => new JwtTokenService(options, GetMockLogger()));
    Assert.Contains("Options.Jwt.PublicKey.InvalidSize", ex.GetErrorMessages());
  }

  // Teste de construtor ECDsa com curva incorreta apenas na chave pública
  [Fact]
  public void Constructor_AsymmetricES_WithWrongPublicKeyCurve_ShouldThrowInternalServerErrorException()
  {
    // Arrange
    using var ecdsaValid = ECDsa.Create(ECCurve.NamedCurves.nistP384);
    using var ecdsaWrong = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    var privateKeyBytes = ecdsaValid.ExportPkcs8PrivateKey();
    var publicKeyBytes = ecdsaWrong.ExportSubjectPublicKeyInfo();

    var jwtOptions = new JwtOptions
    {
      Algorithm = "ES384",
      PrivateKey = Convert.ToBase64String(privateKeyBytes),
      PublicKey = Convert.ToBase64String(publicKeyBytes)
    };

    var options = MEOptions.Options.Create(jwtOptions);

    // Act & Assert
    var ex = Assert.Throws<InternalServerErrorException>(() => new JwtTokenService(options, GetMockLogger()));
    Assert.Contains("Options.Jwt.PublicKey.InvalidCurve;P-256;ES384;P-384", ex.GetErrorMessages());
  }

  // Teste de construtor ECDsa com chaves inválidas
  [Fact]
  public void Constructor_AsymmetricES_WithInvalidKeys_ShouldThrowInternalServerErrorException()
  {
    // Arrange
    var invalidBase64 = Convert.ToBase64String(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

    var jwtOptions = new JwtOptions
    {
      Algorithm = "ES256",
      PrivateKey = invalidBase64,
      PublicKey = invalidBase64
    };

    var options = MEOptions.Options.Create(jwtOptions);

    // Act & Assert
    var ex = Assert.Throws<InternalServerErrorException>(() => new JwtTokenService(options, GetMockLogger()));
    Assert.Contains("Options.Jwt.InvalidKey", ex.GetErrorMessages());
  }

  // Teste de chave privada fora do Base64 (PEM em outro formato): falha com o nome da chave, sem FormatException
  [Theory]
  [InlineData("RS256", "pkcs1")]
  [InlineData("ES256", "sec1")]
  [InlineData("RS256", "encrypted")]
  public void Constructor_WithPrivateKeyNotInBase64_ShouldThrowInternalServerErrorException(string algorithm, string format)
  {
    // Arrange - as opções só removem as linhas do PKCS#8: as de outro PEM ficam no texto
    using var rsa = RSA.Create(2048);
    using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    var privateKey = format switch
    {
      "pkcs1" => rsa.ExportRSAPrivateKeyPem(),
      "sec1" => ecdsa.ExportECPrivateKeyPem(),
      _ => rsa.ExportEncryptedPkcs8PrivateKeyPem("senha", new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 1000))
    };

    var options = MEOptions.Options.Create(new JwtOptions
    {
      Algorithm = algorithm,
      PrivateKey = privateKey,
      PublicKey = algorithm == "RS256"
        ? Convert.ToBase64String(rsa.ExportSubjectPublicKeyInfo())
        : Convert.ToBase64String(ecdsa.ExportSubjectPublicKeyInfo())
    });

    // Act & Assert
    var ex = Assert.Throws<InternalServerErrorException>(() => new JwtTokenService(options, GetMockLogger()));
    Assert.Equal("Options.Jwt.PrivateKey.InvalidFormat", ex.Message);
  }

  // Teste de chave pública fora do Base64 (PEM PKCS#1): falha com o nome da chave, sem FormatException
  [Fact]
  public void Constructor_WithPublicKeyNotInBase64_ShouldThrowInternalServerErrorException()
  {
    // Arrange - só a chave pública, no formato BEGIN RSA PUBLIC KEY, que as opções não removem
    using var rsa = RSA.Create(2048);

    var options = MEOptions.Options.Create(new JwtOptions
    {
      Algorithm = "RS256",
      PublicKey = rsa.ExportRSAPublicKeyPem()
    });

    // Act & Assert
    var ex = Assert.Throws<InternalServerErrorException>(() => new JwtTokenService(options, GetMockLogger()));
    Assert.Equal("Options.Jwt.PublicKey.InvalidFormat", ex.Message);
  }

  // Teste de chave ECDsa numa curva fora do JWT (secp256k1): abre e tem o tamanho do ES256, mas o
  // Microsoft.IdentityModel não assina com ela; falha no startup em vez de lançar ArgumentException no Create
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void Constructor_AsymmetricES_WithCurveOutsideJwt_ShouldThrowInternalServerErrorException(bool withPrivateKey)
  {
    // Arrange
    using var ecdsa = ECDsa.Create(ECCurve.CreateFromValue("1.3.132.0.10"));

    var options = MEOptions.Options.Create(new JwtOptions
    {
      Algorithm = "ES256",
      PrivateKey = withPrivateKey ? Convert.ToBase64String(ecdsa.ExportPkcs8PrivateKey()) : null,
      PublicKey = Convert.ToBase64String(ecdsa.ExportSubjectPublicKeyInfo())
    });

    // Act & Assert
    var ex = Assert.Throws<InternalServerErrorException>(() => new JwtTokenService(options, GetMockLogger()));
    Assert.StartsWith(withPrivateKey ? "Options.Jwt.PrivateKey.InvalidCurve;" : "Options.Jwt.PublicKey.InvalidCurve;", ex.Message);
    Assert.EndsWith(";ES256;P-256", ex.Message);
  }

  // Teste de validade zero ou negativa com chave que assina: todo token nasceria expirado, então falha no startup
  [Theory]
  [InlineData("HS256", 0)]
  [InlineData("HS256", -5)]
  [InlineData("ES256", 0)]
  public void Constructor_WithExpirationTimeNotPositive_ShouldThrowInternalServerErrorException(string algorithm, int expirationTime)
  {
    // Arrange
    var jwtOptions = algorithm == "HS256" ? GetSymmetricOptions() : GetAsymmetricESOptions();
    jwtOptions.ExpirationTime = expirationTime;

    // Act & Assert
    var ex = Assert.Throws<InternalServerErrorException>(() => new JwtTokenService(MEOptions.Options.Create(jwtOptions), GetMockLogger()));
    Assert.Equal($"Options.Jwt.ExpirationTimeInvalid;{expirationTime}", ex.Message);
  }

  // Teste de validade zero no serviço que só valida: ele não emite, então o valor não é conferido
  [Fact]
  public void Constructor_PublicKeyOnly_WithExpirationTimeZero_ShouldCreateInstance()
  {
    // Arrange
    using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    var options = MEOptions.Options.Create(new JwtOptions
    {
      Algorithm = "ES256",
      PublicKey = Convert.ToBase64String(ecdsa.ExportSubjectPublicKeyInfo()),
      ExpirationTime = 0
    });

    // Act
    var service = new JwtTokenService(options, GetMockLogger());

    // Assert
    Assert.NotNull(service);
  }

  // Teste de validação com apenas chave privada configurada
  [Fact]
  public void Validate_WithPrivateKeyOnly_ShouldThrowInternalServerErrorException()
  {
    // Arrange
    using var rsa = RSA.Create(2048);
    var privateKeyBytes = rsa.ExportPkcs8PrivateKey();

    var jwtOptions = new JwtOptions
    {
      Algorithm = "RS256",
      PrivateKey = Convert.ToBase64String(privateKeyBytes)
    };

    var options = MEOptions.Options.Create(jwtOptions);
    var service = new JwtTokenService(options, GetMockLogger());

    // Act & Assert
    var ex = Assert.Throws<InternalServerErrorException>(() => service.Validate("any.token.here"));
    Assert.Contains("Options.Jwt.KeyNotConfigured;PublicKey", ex.GetErrorMessages());
  }

  // Teste de validação que retorna Token.InvalidSignature
  [Fact]
  public void Validate_WithMalformedToken_ShouldReturnTokenInvalidSignature()
  {
    // Arrange
    var options = MEOptions.Options.Create(GetSymmetricOptions());
    var service = new JwtTokenService(options, GetMockLogger());
    var malformedToken = MalformedToken;

    // Act
    var result = service.Validate(malformedToken);

    // Assert
    Assert.NotNull(result.ErrorToken);
    Assert.Equal("Token.InvalidSignature", result.ErrorToken);
  }

  // Testa se a assinatura inválida, que é entrada do chamador, é registrada como aviso, com a exceção no parâmetro
  // próprio do log e um texto constante, sem nenhum erro
  [Fact]
  public void Validate_WithInvalidSignature_ShouldLogWarningWithException()
  {
    // Arrange
    var capturing = new Tooark.Tests.AspNetCore.CapturingLoggerProvider();
    using var factory = LoggerFactory.Create(builder => builder.AddProvider(capturing));
    var service = new JwtTokenService(MEOptions.Options.Create(GetSymmetricOptions()), factory.CreateLogger<JwtTokenService>());

    // Act
    var result = service.Validate(MalformedToken);

    // Assert
    var entry = Assert.Single(capturing.Entries);
    Assert.Equal("Token.InvalidSignature", result.ErrorToken);
    Assert.Equal(LogLevel.Warning, entry.Level);
    Assert.Equal(typeof(JwtTokenService).FullName, entry.Category);
    Assert.IsAssignableFrom<SecurityTokenInvalidSignatureException>(entry.Exception);
    Assert.Equal("Invalid JWT signature detected.", entry.Message);
  }

  // Testa se as opções que a própria aplicação liga com Configure(section), com um algoritmo recusado, chegam ao
  // construtor com a chave de mensagem, e não com a TargetInvocationException do binder
  [Fact]
  public void Constructor_WithOptionsBoundByTheApplication_ShouldSurfaceTheAlgorithmError()
  {
    // Arrange
    var configuration = new ConfigurationBuilder()
      .AddInMemoryCollection(new Dictionary<string, string?> { { $"{JwtOptions.Section}:Algorithm", "RS999" } })
      .Build();
    var services = new ServiceCollection();
    services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.Section));
    using var provider = services.BuildServiceProvider();
    var options = provider.GetRequiredService<MEOptions.IOptions<JwtOptions>>();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => new JwtTokenService(options));

    // Assert
    Assert.Equal("Options.Jwt.AlgorithmNotSupported;RS999", exception.Message);
  }

  // Testa se a chave que não abre no tipo do algoritmo leva a causa criptográfica na exceção, sem depender de log
  [Theory]
  [InlineData("RS256")]
  [InlineData("ES256")]
  public void Constructor_WithKeyThatDoesNotOpen_ShouldKeepTheCryptographicCause(string algorithm)
  {
    // Arrange
    var invalidKey = Convert.ToBase64String(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
    var options = MEOptions.Options.Create(new JwtOptions { Algorithm = algorithm, PrivateKey = invalidKey, PublicKey = invalidKey });

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => new JwtTokenService(options));

    // Assert
    Assert.Equal("Options.Jwt.InvalidKey", exception.Message);
    Assert.IsAssignableFrom<CryptographicException>(exception.InnerException);
  }

  // Teste de validação com token que causa ArgumentException
  [Fact]
  public void Validate_WithEmptyToken_ShouldReturnTokenInvalid()
  {
    // Arrange
    var options = MEOptions.Options.Create(GetSymmetricOptions());
    var service = new JwtTokenService(options, GetMockLogger());

    // Act
    var result = service.Validate("");

    // Assert
    Assert.Equal("Token.Invalid", result.ErrorToken);
  }

  // Teste de criação de token com audience customizado
  [Fact]
  public void Create_WithCustomAudience_ShouldSucceed()
  {
    // Arrange
    var options = MEOptions.Options.Create(GetSymmetricOptions());
    var service = new JwtTokenService(options, GetMockLogger());
    var dto = GetTokenDto();

    // Act
    var token = service.Create(dto, audience: "CustomAudience");
    var result = service.Validate(token, audience: "CustomAudience");

    // Assert
    Assert.NotNull(token);
    Assert.Equal("", result.ErrorToken);
  }

  // Teste de criação de token com claims extras
  [Fact]
  public void Create_WithExtraClaims_ShouldSucceed()
  {
    // Arrange
    var options = MEOptions.Options.Create(GetSymmetricOptions());
    var service = new JwtTokenService(options, GetMockLogger());
    var dto = GetTokenDto();
    var extraClaims = new[] { new System.Security.Claims.Claim("custom", "value") };

    // Act
    var token = service.Create(dto, extraClaims: extraClaims);
    var result = service.Validate(token);

    // Assert
    Assert.NotNull(token);
    Assert.Equal("", result.ErrorToken);
    Assert.Equal("value", result.GetClaim("custom"));
  }

  // Teste de ida e volta das claims extras: o que entra no Create sai no ValidateAsync
  [Fact]
  public async Task ValidateAsync_WithExtraClaims_ShouldReturnExtraClaims()
  {
    // Arrange
    var options = MEOptions.Options.Create(GetAsymmetricESOptions());
    var service = new JwtTokenService(options, GetMockLogger());
    var tenant = Guid.NewGuid();
    var extraClaims = new[]
    {
      new System.Security.Claims.Claim("tenant", tenant.ToString()),
      new System.Security.Claims.Claim("role", "admin"),
      new System.Security.Claims.Claim("role", "user"),
      new System.Security.Claims.Claim("level", "3", System.Security.Claims.ClaimValueTypes.Integer32)
    };
    var token = service.Create(GetTokenDto(), extraClaims: extraClaims);

    // Act
    var result = await service.ValidateAsync(token);

    // Assert
    Assert.Equal("", result.ErrorToken);
    Assert.Equal("1", result.Id);
    Assert.Equal(tenant, result.GetClaim<Guid>("tenant"));
    Assert.Equal(["admin", "user"], result.GetClaims("role"));
    Assert.Equal(3, result.GetClaim<int>("level"));
    Assert.True(result.HasClaim("exp"));
  }

  // Teste: claim extra com o nome de uma claim do usuário não substitui o valor do JwtTokenDto
  [Fact]
  public async Task ValidateAsync_WithExtraClaimNamedId_ShouldKeepTokenDtoId()
  {
    // Arrange: o conjunto legado é ligado porque o cenário é a claim extra com o nome legado "id"
    var jwtOptions = GetSymmetricOptions();
    jwtOptions.EmitLegacyClaims = true;
    var options = MEOptions.Options.Create(jwtOptions);
    var service = new JwtTokenService(options, GetMockLogger());
    var extraClaims = new[] { new System.Security.Claims.Claim("id", "999") };
    var token = service.Create(GetTokenDto(), extraClaims: extraClaims);

    // Act
    var result = await service.ValidateAsync(token);

    // Assert - a claim repetida vira array no payload e o DTO lê o primeiro valor
    Assert.Equal("", result.ErrorToken);
    Assert.Equal("1", result.Id);
    Assert.Equal(["1", "999"], result.GetClaims("id"));
  }

  // Teste de criação e validação sem Issuer e Audience configurados
  [Fact]
  public void Create_And_Validate_WithoutIssuerAndAudience_ShouldSucceed()
  {
    // Arrange
    var jwtOptions = new JwtOptions
    {
      Algorithm = "HS256",
      Secret = "mysupersecretkey1234567890ABCDEF",
      ExpirationTime = 10
    };
    var options = MEOptions.Options.Create(jwtOptions);
    var service = new JwtTokenService(options, GetMockLogger());
    var dto = GetTokenDto();

    // Act
    var token = service.Create(dto);
    var result = service.Validate(token);

    // Assert
    Assert.NotNull(token);
    Assert.Equal("", result.ErrorToken);
  }

  // Teste de validação com Issuers array configurado
  [Fact]
  public void Validate_WithIssuersArray_ShouldSucceed()
  {
    // Arrange
    var jwtOptions = new JwtOptions
    {
      Algorithm = "HS256",
      Secret = "mysupersecretkey1234567890ABCDEF",
      Issuer = "TestIssuer",
      Issuers = ["TestIssuer", "AnotherIssuer"],
      Audience = "TestAudience",
      ExpirationTime = 10
    };
    var options = MEOptions.Options.Create(jwtOptions);
    var service = new JwtTokenService(options, GetMockLogger());
    var dto = GetTokenDto();

    // Act
    var token = service.Create(dto);
    var result = service.Validate(token);

    // Assert
    Assert.NotNull(token);
    Assert.Equal("", result.ErrorToken);
  }

  // Teste de validação com Audiences array configurado
  [Fact]
  public void Validate_WithAudiencesArray_ShouldSucceed()
  {
    // Arrange
    var jwtOptions = new JwtOptions
    {
      Algorithm = "HS256",
      Secret = "mysupersecretkey1234567890ABCDEF",
      Issuer = "TestIssuer",
      Audience = "TestAudience",
      Audiences = ["TestAudience", "AnotherAudience"],
      ExpirationTime = 10
    };
    var options = MEOptions.Options.Create(jwtOptions);
    var service = new JwtTokenService(options, GetMockLogger());
    var dto = GetTokenDto();

    // Act
    var token = service.Create(dto);
    var result = service.Validate(token);

    // Assert
    Assert.NotNull(token);
    Assert.Equal("", result.ErrorToken);
  }

  // Teste de validação ECDsa com apenas chave pública (somente validação)
  [Fact]
  public void Validate_AsymmetricES_WithPublicKeyOnly_ShouldSucceed()
  {
    // Arrange
    using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    var privateKeyBytes = ecdsa.ExportPkcs8PrivateKey();
    var publicKeyBytes = ecdsa.ExportSubjectPublicKeyInfo();

    var createOptions = MEOptions.Options.Create(new JwtOptions
    {
      Algorithm = "ES256",
      PrivateKey = Convert.ToBase64String(privateKeyBytes),
      PublicKey = Convert.ToBase64String(publicKeyBytes),
      Issuer = "TestIssuer",
      Audience = "TestAudience",
      ExpirationTime = 10
    });

    var createService = new JwtTokenService(createOptions, GetMockLogger());
    var token = createService.Create(GetTokenDto());

    var validateOptions = MEOptions.Options.Create(new JwtOptions
    {
      Algorithm = "ES256",
      PublicKey = Convert.ToBase64String(publicKeyBytes),
      PrivateKey = null,
      Issuer = "TestIssuer",
      Audience = "TestAudience",
      ExpirationTime = 10
    });

    var validateService = new JwtTokenService(validateOptions, GetMockLogger());

    // Act
    var result = validateService.Validate(token);

    // Assert
    Assert.Equal("", result.ErrorToken);
  }

  // Teste de validação assíncrona de token JWT válido
  [Fact]
  public async Task ValidateAsync_ValidToken_Should_Succeed()
  {
    // Arrange
    var options = MEOptions.Options.Create(GetSymmetricOptions());
    var service = new JwtTokenService(options, GetMockLogger());
    var token = service.Create(GetTokenDto());

    // Act
    var result = await service.ValidateAsync(token);

    // Assert
    Assert.Equal("", result.ErrorToken);
    Assert.Equal("1", result.Id);
    Assert.Equal("user", result.Login);
    Assert.Equal("1", result.Security);
  }

  // Teste de validação assíncrona com token expirado
  [Fact]
  public async Task ValidateAsync_ExpiredToken_Should_Return_ExpiredError()
  {
    // Arrange
    var options = MEOptions.Options.Create(GetSymmetricOptions());
    var service = new JwtTokenService(options, GetMockLogger());

    // Act
    var result = await service.ValidateAsync(JwtTokenExpired);

    // Assert
    Assert.Equal("Token.Expired", result.ErrorToken);
  }

  // Teste de validação assíncrona com token de assinatura inválida
  [Fact]
  public async Task ValidateAsync_MalformedToken_Should_Return_TokenInvalidSignature()
  {
    // Arrange
    var options = MEOptions.Options.Create(GetSymmetricOptions());
    var service = new JwtTokenService(options, GetMockLogger());

    // Act
    var result = await service.ValidateAsync(MalformedToken);

    // Assert
    Assert.Equal("Token.InvalidSignature", result.ErrorToken);
  }

  // Teste de validação assíncrona com audience incorreta
  [Fact]
  public async Task ValidateAsync_WithWrongAudience_Should_Return_TokenInvalid()
  {
    // Arrange
    var options = MEOptions.Options.Create(GetSymmetricOptions());
    var service = new JwtTokenService(options, GetMockLogger());
    var token = service.Create(GetTokenDto());

    // Act
    var result = await service.ValidateAsync(token, "OutroAudience");

    // Assert
    Assert.Equal("Token.Invalid", result.ErrorToken);
  }

  // Teste de validação assíncrona sem chave pública configurada
  [Fact]
  public async Task ValidateAsync_WithoutPublicKey_Should_Throw_InternalServerErrorException()
  {
    // Arrange
    using var rsa = RSA.Create(2048);

    var jwtOptions = new JwtOptions
    {
      Algorithm = "RS256",
      PrivateKey = Convert.ToBase64String(rsa.ExportPkcs8PrivateKey())
    };

    var options = MEOptions.Options.Create(jwtOptions);
    var service = new JwtTokenService(options, GetMockLogger());

    // Act & Assert
    var ex = await Assert.ThrowsAsync<InternalServerErrorException>(() => service.ValidateAsync("any.token.here"));
    Assert.Contains("Options.Jwt.KeyNotConfigured;PublicKey", ex.GetErrorMessages());
  }

  // Teste de paridade entre a validação síncrona e a assíncrona
  [Fact]
  public async Task Validate_And_ValidateAsync_Should_Return_SameResult()
  {
    // Arrange
    var options = MEOptions.Options.Create(GetAsymmetricESOptions());
    var service = new JwtTokenService(options, GetMockLogger());
    var token = service.Create(GetTokenDto());

    // Act
    var syncResult = service.Validate(token);
    var asyncResult = await service.ValidateAsync(token);

    // Assert
    Assert.Equal(syncResult.ErrorToken, asyncResult.ErrorToken);
    Assert.Equal(syncResult.Id, asyncResult.Id);
    Assert.Equal(syncResult.Login, asyncResult.Login);
    Assert.Equal(syncResult.Security, asyncResult.Security);
  }
}
