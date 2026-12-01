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
  /// Curva de cada algoritmo ECDSA do JWT (RFC 7518, seção 3.4): ES256 com P-256, ES384 com P-384 e ES512 com P-521.
  /// </summary>
  private static readonly Dictionary<string, (ECCurve Curve, string Name)> CurveByAlgorithm = new(StringComparer.Ordinal)
  {
    ["ES256"] = (ECCurve.NamedCurves.nistP256, "P-256"),
    ["ES384"] = (ECCurve.NamedCurves.nistP384, "P-384"),
    ["ES512"] = (ECCurve.NamedCurves.nistP521, "P-521")
  };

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
        // Cada algoritmo ECDSA tem uma curva só: validadores estritos recusam um ES256 assinado com P-384
        var expected = CurveByAlgorithm[algorithm];

        // Verifica se deve criar a chave de criação
        if (privateKeyBytes != null)
        {
          // Carrega chave privada
          var privateEcdsa = ECDsa.Create();
          privateEcdsa.ImportPkcs8PrivateKey(privateKeyBytes, out _);

          // Valida a curva da chave ECDsa: a do algoritmo, e nenhuma outra
          if (!HasCurve(privateEcdsa, expected.Curve))
          {
            throw new InternalServerErrorException($"Options.Jwt.PrivateKey.InvalidCurve;{CurveName(privateEcdsa)};{algorithm};{expected.Name}");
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

          // Valida a curva da chave ECDsa: a do algoritmo, e nenhuma outra
          if (!HasCurve(publicEcdsa, expected.Curve))
          {
            throw new InternalServerErrorException($"Options.Jwt.PublicKey.InvalidCurve;{CurveName(publicEcdsa)};{algorithm};{expected.Name}");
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
      throw new InternalServerErrorException($"Options.Jwt.AlgorithmNotSupported;{algorithm}");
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
  /// Indica se a chave ECDsa usa a curva informada.
  /// </summary>
  /// <remarks>
  /// A comparação é a mesma do Microsoft.IdentityModel: pelo valor do OID ou pelo nome amigável. Uma curva fora das do
  /// JWT, como a secp256k1, nunca confere: o Microsoft.IdentityModel não assina nem confere com ela.
  /// </remarks>
  /// <param name="ecdsa">Chave ECDsa carregada.</param>
  /// <param name="curve">Curva exigida pelo algoritmo.</param>
  /// <returns>True quando a chave usa a curva.</returns>
  private static bool HasCurve(ECDsa ecdsa, ECCurve curve)
  {
    var oid = ecdsa.ExportParameters(false).Curve.Oid;

    return oid is not null
      && (string.Equals(oid.Value, curve.Oid.Value, StringComparison.Ordinal)
        || string.Equals(oid.FriendlyName, curve.Oid.FriendlyName, StringComparison.Ordinal));
  }

  /// <summary>
  /// Obtém o nome da curva da chave para a mensagem de erro: P-256, P-384 ou P-521, ou o nome do .NET para outra.
  /// </summary>
  /// <param name="ecdsa">Chave ECDsa carregada.</param>
  /// <returns>Nome da curva.</returns>
  private static string CurveName(ECDsa ecdsa)
  {
    var oid = ecdsa.ExportParameters(false).Curve.Oid;

    foreach (var (curve, name) in CurveByAlgorithm.Values)
    {
      if (string.Equals(oid?.Value, curve.Oid.Value, StringComparison.Ordinal))
      {
        return name;
      }
    }

    return oid?.FriendlyName ?? oid?.Value ?? "desconhecida";
  }

  #endregion
}
