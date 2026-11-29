using Microsoft.IdentityModel.Tokens;
using Tooark.Exceptions;

namespace Tooark.Securities.Options;

/// <summary>
/// Opções dos tokens JWT emitidos e validados pelo <see cref="JwtTokenService"/> e aceitos pelo esquema
/// <c>AddTooarkJwtBearer</c>, lidas da seção <c>Jwt</c>.
/// </summary>
/// <remarks>
/// <para>
/// O serviço e o esquema <c>Bearer</c> montam a validação com as mesmas regras: um token aceito por um é aceito
/// pelo outro. A validação não dá tolerância de relógio: o token deixa de valer no instante do <c>exp</c>.
/// </para>
/// <para>
/// As chaves são carregadas e conferidas em momentos diferentes conforme o registro: o <c>AddTooarkJwtBearer</c>
/// confere no registro, e a aplicação não sobe com uma chave inválida; o <c>AddTooarkJwtToken</c> deixa a
/// conferência para a criação do <see cref="JwtTokenService"/>, na primeira vez em que ele é injetado.
/// </para>
/// </remarks>
public class JwtOptions
{
  #region Section

  /// <summary>
  /// Seção de configuração do JWT.
  /// </summary>
  public const string Section = "Jwt";

  #endregion

  #region Private Properties

  /// <summary>
  /// Algoritmo de assinatura do token JWT. Padrão: ES256.
  /// </summary>
  private string _algorithm = SecurityAlgorithms.EcdsaSha256;

  /// <summary>
  /// Chave privada usada para assinar o token JWT.
  /// </summary>
  private string _privateKey = null!;

  /// <summary>
  /// Chave pública usada para verificar a assinatura do token JWT.
  /// </summary>
  private string _publicKey = null!;

  #endregion

  #region Properties

  /// <summary>
  /// Algoritmo de assinatura dos tokens. Padrão: <c>ES256</c>.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Valores aceitos, sem diferenciar maiúsculas de minúsculas e sem os espaços das pontas (<c>" rs256 "</c> vale
  /// <c>RS256</c>):
  /// </para>
  /// <list type="bullet">
  ///   <item><description><c>HS256</c>, <c>HS384</c> e <c>HS512</c>: HMAC com <see cref="Secret"/>. A mesma chave assina e confere, então quem valida também consegue emitir.</description></item>
  ///   <item><description><c>RS256</c>, <c>RS384</c> e <c>RS512</c> (RSA PKCS#1 v1.5) e <c>PS256</c>, <c>PS384</c> e <c>PS512</c> (RSA-PSS): <see cref="PrivateKey"/> assina e <see cref="PublicKey"/> confere, com chaves RSA de ao menos 2048 bits.</description></item>
  ///   <item><description><c>ES256</c>, <c>ES384</c> e <c>ES512</c>: ECDSA com <see cref="PrivateKey"/> e <see cref="PublicKey"/> nas curvas P-256, P-384 e P-521.</description></item>
  /// </list>
  /// <para>
  /// A validação aceita só a chave configurada: trocar o algoritmo ou a chave invalida os tokens já emitidos. Sem o
  /// valor na configuração, vale <c>ES256</c>. Um valor fora da lista, ou em branco (vazio ou só com espaços, como
  /// <c>"Algorithm": ""</c>), lança <see cref="InternalServerErrorException"/>
  /// (<c>Options.Jwt.AlgorithmNotSupported;{valor}</c>) ao ler a configuração.
  /// </para>
  /// </remarks>
  /// <exception cref="InternalServerErrorException">Quando o valor não corresponde a um algoritmo suportado.</exception>
  public string Algorithm
  {
    get => _algorithm;
    set => _algorithm = value?.Trim().ToUpperInvariant() switch
    {
      "HS256" => SecurityAlgorithms.HmacSha256,
      "HS384" => SecurityAlgorithms.HmacSha384,
      "HS512" => SecurityAlgorithms.HmacSha512,
      "RS256" => SecurityAlgorithms.RsaSha256,
      "RS384" => SecurityAlgorithms.RsaSha384,
      "RS512" => SecurityAlgorithms.RsaSha512,
      "PS256" => SecurityAlgorithms.RsaSsaPssSha256,
      "PS384" => SecurityAlgorithms.RsaSsaPssSha384,
      "PS512" => SecurityAlgorithms.RsaSsaPssSha512,
      "ES256" => SecurityAlgorithms.EcdsaSha256,
      "ES384" => SecurityAlgorithms.EcdsaSha384,
      "ES512" => SecurityAlgorithms.EcdsaSha512,
      _ => throw new InternalServerErrorException($"Options.Jwt.AlgorithmNotSupported;{value}")
    };
  }

  /// <summary>
  /// Chave compartilhada dos algoritmos HMAC (<c>HS256</c>, <c>HS384</c> e <c>HS512</c>). Padrão: nenhum
  /// (obrigatória com eles).
  /// </summary>
  /// <remarks>
  /// <para>
  /// O texto é usado como chave pelos bytes em UTF-8, sem decodificar Base64, e precisa de ao menos 32 bytes com
  /// <c>HS256</c>, 48 com <c>HS384</c> e 64 com <c>HS512</c> (um caractere fora do ASCII ocupa mais de um byte).
  /// Use um texto aleatório, como a saída de <c>openssl rand -base64 64</c>.
  /// </para>
  /// <para>
  /// Ausente, lança <c>Options.Jwt.SecretNotConfigured</c>; curta demais, <c>Options.Jwt.SecretTooShort;{bytes}</c>.
  /// Trocar o valor invalida os tokens já emitidos. Com os algoritmos RSA e ECDSA, não é usada.
  /// </para>
  /// </remarks>
  public string? Secret { get; set; } = null;

  /// <summary>
  /// Chave privada que assina os tokens nos algoritmos RSA (<c>RS*</c>, <c>PS*</c>) e ECDSA (<c>ES*</c>). Padrão:
  /// nenhum.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Formato PKCS#8 em Base64, com ou sem as linhas <c>-----BEGIN PRIVATE KEY-----</c> e
  /// <c>-----END PRIVATE KEY-----</c>; as quebras de linha são removidas. Outros formatos PEM, como
  /// <c>BEGIN RSA PRIVATE KEY</c>, <c>BEGIN EC PRIVATE KEY</c> ou <c>BEGIN ENCRYPTED PRIVATE KEY</c>, não são
  /// aceitos: converta com <c>openssl pkcs8 -topk8 -nocrypt</c>.
  /// </para>
  /// <para>
  /// Sem ela, o serviço só valida: o <c>Create</c> lança <c>Options.Jwt.KeyNotConfigured;PrivateKey</c>. Um texto
  /// fora do Base64, como um PEM em outro formato (as linhas <c>BEGIN</c> dele não são removidas), lança
  /// <c>Options.Jwt.PrivateKey.InvalidFormat</c>; uma chave RSA com menos de 2048 bits,
  /// <c>Options.Jwt.PrivateKey.InvalidSize</c>; uma curva fora de P-256, P-384 e P-521 (como a secp256k1) ou
  /// menor que a do algoritmo, <c>Options.Jwt.PrivateKey.InvalidCurve</c>; uma chave que não abre no tipo do
  /// algoritmo, <c>Options.Jwt.InvalidKey</c>. Com os algoritmos HMAC, não é usada.
  /// </para>
  /// </remarks>
  public string? PrivateKey
  {
    get => _privateKey;
    set => _privateKey = value?
      .Replace("-----BEGIN PRIVATE KEY-----", "")
      .Replace("-----END PRIVATE KEY-----", "")
      .Replace("\n", "")
      .Replace("\r", "")
      .Trim() ?? "";
  }

  /// <summary>
  /// Chave pública que confere a assinatura nos algoritmos RSA (<c>RS*</c>, <c>PS*</c>) e ECDSA (<c>ES*</c>).
  /// Padrão: nenhum.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Formato SubjectPublicKeyInfo em Base64, com ou sem as linhas <c>-----BEGIN PUBLIC KEY-----</c> e
  /// <c>-----END PUBLIC KEY-----</c>; as quebras de linha são removidas. O formato <c>BEGIN RSA PUBLIC KEY</c> não
  /// é aceito. Um serviço que só valida tokens, sem emitir, configura só esta chave.
  /// </para>
  /// <para>
  /// Sem ela, o <c>Validate</c> e o <c>ValidateAsync</c> lançam <c>Options.Jwt.KeyNotConfigured;PublicKey</c>, e o
  /// <c>AddTooarkJwtBearer</c> não registra. O formato e os limites de tamanho e de curva são os de
  /// <see cref="PrivateKey"/> (<c>Options.Jwt.PublicKey.InvalidFormat</c>, <c>Options.Jwt.PublicKey.InvalidSize</c>
  /// e <c>Options.Jwt.PublicKey.InvalidCurve</c>). Sem nenhuma das duas chaves, lança
  /// <c>Options.Jwt.KeysNotConfigured</c>. O Tooark não confere se as duas formam um par: um par trocado só aparece
  /// na validação, como assinatura inválida.
  /// </para>
  /// </remarks>
  public string? PublicKey
  {
    get => _publicKey;
    set => _publicKey = value?
      .Replace("-----BEGIN PUBLIC KEY-----", "")
      .Replace("-----END PUBLIC KEY-----", "")
      .Replace("\n", "")
      .Replace("\r", "")
      .Trim()
      ?? "";
  }

  /// <summary>
  /// Emissor gravado na claim <c>iss</c> dos tokens emitidos e aceito na validação. Padrão: nenhum.
  /// </summary>
  /// <remarks>
  /// Com <see cref="Issuer"/> ou <see cref="Issuers"/> informado, a validação exige que o <c>iss</c> do token seja
  /// igual a um deles, e recusa o token sem <c>iss</c>. Sem nenhum dos dois, o emissor não é conferido: um token
  /// assinado com a chave configurada é aceito com qualquer <c>iss</c>, ou sem ele, e os tokens emitidos saem sem
  /// <c>iss</c>.
  /// </remarks>
  public string? Issuer { get; set; } = null;

  /// <summary>
  /// Destinatário gravado na claim <c>aud</c> dos tokens emitidos e aceito na validação. Padrão: nenhum.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Com <see cref="Audience"/> ou <see cref="Audiences"/> informado, a validação exige um <c>aud</c> igual a um
  /// deles, e recusa o token sem <c>aud</c> (<c>Token.Invalid</c>). Sem nenhum dos dois, o destinatário não é
  /// conferido, e os tokens emitidos saem sem <c>aud</c>.
  /// </para>
  /// <para>
  /// O parâmetro <c>audience</c> do <c>Create</c> substitui este valor no token emitido; o do <c>Validate</c> e do
  /// <c>ValidateAsync</c> substitui <see cref="Audience"/> e <see cref="Audiences"/>, e só ele é aceito naquela
  /// chamada. O <c>AddTooarkJwtBearer</c> usa sempre os valores das opções.
  /// </para>
  /// </remarks>
  public string? Audience { get; set; } = null;

  /// <summary>
  /// Outros emissores aceitos na validação, além de <see cref="Issuer"/>. Padrão: nenhum.
  /// </summary>
  /// <remarks>
  /// Não vão para os tokens emitidos, que levam só <see cref="Issuer"/>. Servem para aceitar tokens de mais de um
  /// emissor que assina com a mesma chave, como na troca do nome do emissor:
  /// <c>["api-legada", "api-nova"]</c>. Informar a lista liga a conferência do <c>iss</c>, como
  /// <see cref="Issuer"/>.
  /// </remarks>
  public string[]? Issuers { get; set; } = null;

  /// <summary>
  /// Outros destinatários aceitos na validação, além de <see cref="Audience"/>. Padrão: nenhum.
  /// </summary>
  /// <remarks>
  /// Não vão para os tokens emitidos, que levam só <see cref="Audience"/> ou o <c>audience</c> do <c>Create</c>.
  /// Servem para uma API que aceita tokens emitidos para mais de um cliente: <c>["app-web", "app-mobile"]</c>.
  /// Informar a lista liga a conferência do <c>aud</c>, como <see cref="Audience"/>.
  /// </remarks>
  public string[]? Audiences { get; set; } = null;

  /// <summary>
  /// Validade, em minutos, dos tokens emitidos. Padrão: 5.
  /// </summary>
  /// <remarks>
  /// <para>
  /// O <c>Create</c> grava <c>iat</c> e <c>nbf</c> com o instante da emissão e <c>exp</c> com a emissão mais este
  /// valor. A validação lê o <c>exp</c> do token, sem tolerância de relógio, no serviço e no
  /// <c>AddTooarkJwtBearer</c>: o token é recusado (<c>Token.Expired</c>) a partir do instante do <c>exp</c>, e uma
  /// diferença de relógio entre quem emite e quem valida encurta ou alonga a validade na mesma medida.
  /// </para>
  /// <para>
  /// Mudar o valor vale para os tokens emitidos depois; os já emitidos mantêm o próprio <c>exp</c>. Precisa ser
  /// maior que zero, porque com zero ou negativo todo token emitido já nasceria expirado: com uma chave que assina
  /// (<see cref="Secret"/> ou <see cref="PrivateKey"/>), a criação do <see cref="JwtTokenService"/> lança
  /// <c>Options.Jwt.ExpirationTimeInvalid;{valor}</c>. O serviço que só valida (só <see cref="PublicKey"/>) e o
  /// <c>AddTooarkJwtBearer</c> não emitem tokens e não conferem o valor.
  /// </para>
  /// </remarks>
  public int ExpirationTime { get; set; } = 5;

  /// <summary>
  /// Emite as claims com os nomes legados do Tooark: <c>id</c> e <c>login</c>. Padrão: <c>true</c>.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Com true, o <c>Create</c> grava o <c>Id</c> do <c>JwtTokenDto</c> em <c>id</c> e o <c>Login</c> em
  /// <c>login</c>. Desligue quando nenhum consumidor ler mais esses nomes, com <see cref="EmitStandardClaims"/>
  /// ligado. Na v5 o padrão passa a <c>false</c> e as claims padrão passam a ser as emitidas: defina os dois
  /// sinalizadores de forma explícita para que a troca de versão não mude os tokens.
  /// </para>
  /// <para>
  /// Vale só para a emissão: o <c>UserTokenDto</c> lê <c>id</c> ou <c>sub</c> e <c>login</c> ou
  /// <c>preferred_username</c>, e a validação não confere esses nomes. Ao menos um dos dois sinalizadores precisa
  /// estar ligado: com os dois desligados, a criação do <see cref="JwtTokenService"/> lança
  /// <c>Options.Jwt.ClaimsNotConfigured</c>.
  /// </para>
  /// </remarks>
  public bool EmitLegacyClaims { get; set; } = true;

  /// <summary>
  /// Emite as claims com os nomes padrão do JWT e do OpenID Connect: <c>sub</c> e <c>preferred_username</c>.
  /// Padrão: <c>false</c>.
  /// </summary>
  /// <remarks>
  /// Com true, o <c>Create</c> grava o <c>Id</c> em <c>sub</c> e o <c>Login</c> em <c>preferred_username</c>. Com
  /// os dois sinalizadores ligados o token carrega os dois conjuntos, o caminho de migração: os consumidores novos
  /// leem <c>sub</c> enquanto os antigos ainda leem <c>id</c>. A claim <c>security</c> não tem equivalente padrão
  /// e é emitida sempre. Na v5 o padrão passa a <c>true</c>.
  /// </remarks>
  public bool EmitStandardClaims { get; set; } = false;

  #endregion
}
