using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using Tooark.Exceptions;
using Tooark.Securities.Options;

namespace Tooark.Securities;

/// <summary>
/// Chaves de assinatura e de validação carregadas das opções do JWT.
/// </summary>
/// <remarks>
/// Centraliza a leitura das chaves para que o <see cref="JwtTokenService"/> e o esquema de autenticação
/// <c>AddTooarkJwtBearer</c> apliquem as mesmas regras: algoritmo, tamanho mínimo e curva.
/// </remarks>
internal sealed class JwtSigningKeys
{
  #region Private Static Properties

  /// <summary>
  /// Curvas do JWT (RFC 7518): P-256, P-384 e P-521.
  /// </summary>
  private static readonly ECCurve[] SupportedCurves =
  [
    ECCurve.NamedCurves.nistP256,
    ECCurve.NamedCurves.nistP384,
    ECCurve.NamedCurves.nistP521
  ];

  #endregion

  #region Constructors

  /// <summary>
  /// Construtor das chaves carregadas.
  /// </summary>
  /// <param name="algorithm">Algoritmo de assinatura.</param>
  /// <param name="createKey">Chave de assinatura, quando configurada.</param>
  /// <param name="validationKey">Chave de validação, quando configurada.</param>
  private JwtSigningKeys(string algorithm, SecurityKey? createKey, SecurityKey? validationKey)
  {
    Algorithm = algorithm;
    CreateKey = createKey;
    ValidationKey = validationKey;
  }

  #endregion

  #region Properties

  /// <summary>
  /// Algoritmo de assinatura (ex: HS256, RS256).
  /// </summary>
  public string Algorithm { get; }

  /// <summary>
  /// Chave de segurança para criação de tokens, ou nula quando a chave privada não foi configurada.
  /// </summary>
  public SecurityKey? CreateKey { get; }

  /// <summary>
  /// Chave de segurança para validação de tokens, ou nula quando a chave pública não foi configurada.
  /// </summary>
  public SecurityKey? ValidationKey { get; }

  /// <summary>
  /// Indica se o token pode ser criado.
  /// </summary>
  public bool CanCreate => CreateKey is not null;

  /// <summary>
  /// Indica se o token pode ser validado.
  /// </summary>
  public bool CanValidate => ValidationKey is not null;

  #endregion

  #region Methods

  /// <summary>
  /// Carrega as chaves das opções, falhando no startup quando a configuração é inválida.
  /// </summary>
  /// <param name="options">Opções de configuração do JWT.</param>
  /// <param name="logger">Logger para registrar a falha de carga de chave, opcional.</param>
  /// <returns>As chaves carregadas.</returns>
  /// <exception cref="InternalServerErrorException">Quando a chave secreta não está configurada para algoritmos simétricos.</exception>
  /// <exception cref="InternalServerErrorException">Quando as chaves pública/privada não estão configuradas para algoritmos assimétricos.</exception>
  /// <exception cref="InternalServerErrorException">Quando a chave pública ou a privada não é um Base64 válido.</exception>
  /// <exception cref="InternalServerErrorException">Quando a chave RSA tem tamanho inválido.</exception>
  /// <exception cref="InternalServerErrorException">Quando a chave ECDsa tem curva inválida.</exception>
  /// <exception cref="InternalServerErrorException">Quando a chave é inválida ou o algoritmo não é suportado.</exception>
  public static JwtSigningKeys Load(JwtOptions options, ILogger? logger = null)
  {
    // Suporte a algoritmo e chave simétrica ou assimétrica
    var algorithm = options.Algorithm;

    // Verifica se o algoritmo é simétrico ou assimétrico
    if (algorithm.StartsWith("HS")) // HMAC (simétrico)
    {
      var secret = options.Secret ?? throw new InternalServerErrorException("Options.Jwt.SecretNotConfigured");
      var keyBytes = Encoding.UTF8.GetBytes(secret);

      // RFC 7518: a chave HMAC deve ter ao menos o tamanho da saída do hash (HS256: 32, HS384: 48, HS512: 64 bytes)
      var minKeyBytes = algorithm switch
      {
        "HS384" => 48,
        "HS512" => 64,
        _ => 32
      };

      // Valida o tamanho mínimo no startup (secrets curtos tornam a chave HMAC forçável e falhariam em runtime com erro obscuro)
      if (keyBytes.Length < minKeyBytes)
      {
        throw new InternalServerErrorException($"Options.Jwt.SecretTooShort;{minKeyBytes}");
      }

      var symmetricKey = new SymmetricSecurityKey(keyBytes);

      return new JwtSigningKeys(algorithm, symmetricKey, symmetricKey);
    }

    // Verifica se a chave privada existe para permitir criação de token
    var createToken = !string.IsNullOrWhiteSpace(options.PrivateKey);

    // Valida se a chave pública existe para permitir validação de token
    var validateToken = !string.IsNullOrWhiteSpace(options.PublicKey);

    // Verifica se ao menos uma chave está configurada (fail-fast para todas as famílias assimétricas: RSA, PSS e ECDsa)
    if (!createToken && !validateToken)
    {
      throw new InternalServerErrorException("Options.Jwt.KeysNotConfigured");
    }

    // Decodifica as chaves configuradas: um texto fora do Base64 (um PEM PKCS#1, por exemplo) falha com o nome da chave
    var privateKeyBytes = createToken ? DecodeKey(options.PrivateKey!, "Options.Jwt.PrivateKey.InvalidFormat") : null;
    var publicKeyBytes = validateToken ? DecodeKey(options.PublicKey!, "Options.Jwt.PublicKey.InvalidFormat") : null;

    SecurityKey? createKey = null;
    SecurityKey? validationKey = null;

    // Configura chaves de assinatura e validação de chave assimétrica
    if (algorithm.StartsWith("RS") || algorithm.StartsWith("PS")) // RSA ou PSS (assimétrico)
    {
      try
      {
        // Verifica se deve criar a chave de criação
        if (privateKeyBytes != null)
        {
          // Carrega chave privada
          var privateRsa = RSA.Create();
          privateRsa.ImportPkcs8PrivateKey(privateKeyBytes, out _);

          // Valida tamanho mínimo da chave RSA
          if (privateRsa.KeySize < 2048)
          {
            throw new InternalServerErrorException("Options.Jwt.PrivateKey.InvalidSize");
          }

          // Configura chave de criação
          createKey = new RsaSecurityKey(privateRsa);
        }

        // Verifica se deve criar a chave de validação
        if (publicKeyBytes != null)
        {
          // Carrega chave pública
          var publicRsa = RSA.Create();
          publicRsa.ImportSubjectPublicKeyInfo(publicKeyBytes, out _);

          // Valida tamanho mínimo da chave RSA
          if (publicRsa.KeySize < 2048)
          {
            throw new InternalServerErrorException("Options.Jwt.PublicKey.InvalidSize");
          }

          // Configura chave de validação
          validationKey = new RsaSecurityKey(publicRsa);
        }
      }
      catch (Exception ex) when (ex is CryptographicException or NotSupportedException)
      {
        logger?.LogError("Error loading RSA key into JWT.\n{exception}", ex);

        throw new InternalServerErrorException("Options.Jwt.InvalidKey");
      }
    }
    else if (algorithm.StartsWith("ES")) // ECDsa (assimétrico)
    {
      try
      {
        // Resolve o tamanho da chave ECDsa conforme o algoritmo (ES256/ES384/ES512)
        var keySize = int.TryParse(algorithm.Split("ES")[1], out int ks) ? ks : 0;

        // Verifica se deve criar a chave de criação
        if (privateKeyBytes != null)
        {
          // Carrega chave privada
          var privateEcdsa = ECDsa.Create();
          privateEcdsa.ImportPkcs8PrivateKey(privateKeyBytes, out _);

          // Valida a curva da chave ECDsa: uma das curvas do JWT, de ao menos o tamanho do algoritmo
          if (!IsSupportedCurve(privateEcdsa) || privateEcdsa.KeySize < keySize)
          {
            throw new InternalServerErrorException("Options.Jwt.PrivateKey.InvalidCurve");
          }

          // Configura chave de criação
          createKey = new ECDsaSecurityKey(privateEcdsa);
        }

        // Verifica se deve criar a chave de validação
        if (publicKeyBytes != null)
        {
          // Carrega chave pública
          var publicEcdsa = ECDsa.Create();
          publicEcdsa.ImportSubjectPublicKeyInfo(publicKeyBytes, out _);

          // Valida a curva da chave ECDsa: uma das curvas do JWT, de ao menos o tamanho do algoritmo
          if (!IsSupportedCurve(publicEcdsa) || publicEcdsa.KeySize < keySize)
          {
            throw new InternalServerErrorException("Options.Jwt.PublicKey.InvalidCurve");
          }

          // Configura chave de validação
          validationKey = new ECDsaSecurityKey(publicEcdsa);
        }
      }
      catch (Exception ex) when (ex is CryptographicException or NotSupportedException)
      {
        logger?.LogError("Error loading ECDsa key into JWT.\n{exception}", ex);

        throw new InternalServerErrorException("Options.Jwt.InvalidKey");
      }
    }
    else
    {
      throw new InternalServerErrorException("Options.Jwt.AlgorithmNotSupported");
    }

    return new JwtSigningKeys(algorithm, createKey, validationKey);
  }

  #endregion

  #region Private Methods

  /// <summary>
  /// Decodifica do Base64 uma chave assimétrica configurada.
  /// </summary>
  /// <param name="value">Chave em Base64, já sem as linhas do PEM.</param>
  /// <param name="message">Chave da mensagem lançada quando o texto não é um Base64 válido.</param>
  /// <returns>Os bytes da chave.</returns>
  /// <exception cref="InternalServerErrorException">Quando o texto não é um Base64 válido.</exception>
  private static byte[] DecodeKey(string value, string message)
  {
    try
    {
      return Convert.FromBase64String(value);
    }
    catch (FormatException)
    {
      // As opções só removem as linhas do PKCS#8 e do SPKI: as de outro PEM (BEGIN RSA PRIVATE KEY) ficam no texto
      throw new InternalServerErrorException(message);
    }
  }

  /// <summary>
  /// Verifica se a chave ECDsa usa uma das curvas do JWT: P-256, P-384 ou P-521 (RFC 7518).
  /// </summary>
  /// <remarks>
  /// São as únicas que o Microsoft.IdentityModel assina e confere. Com outra curva do mesmo tamanho, como a
  /// secp256k1, a chave abre e passa no tamanho mínimo, mas a emissão lança <see cref="ArgumentException"/> e a
  /// validação recusa todo token.
  /// </remarks>
  /// <param name="ecdsa">Chave ECDsa carregada.</param>
  /// <returns>True quando a curva é P-256, P-384 ou P-521.</returns>
  private static bool IsSupportedCurve(ECDsa ecdsa)
  {
    var oid = ecdsa.ExportParameters(false).Curve.Oid;

    // A mesma comparação do Microsoft.IdentityModel: pelo valor do OID ou pelo nome amigável
    return oid is not null && SupportedCurves.Any(curve =>
      string.Equals(oid.Value, curve.Oid.Value, StringComparison.Ordinal)
      || string.Equals(oid.FriendlyName, curve.Oid.FriendlyName, StringComparison.Ordinal));
  }

  #endregion
}
