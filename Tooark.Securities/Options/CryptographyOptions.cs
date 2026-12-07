using Tooark.Exceptions;

namespace Tooark.Securities.Options;

/// <summary>
/// Opções da criptografia AES-256 do <see cref="Interfaces.ICryptographyService"/> e do
/// <see cref="Interfaces.IKeyedCryptographyService"/>, lidas da seção <c>Cryptography</c>.
/// </summary>
/// <remarks>
/// <para>
/// O <c>AddTooarkCryptography</c> (e o <c>AddTooarkSecurities</c>, quando a seção existe) lê a seção no registro e
/// escolhe o serviço: com <see cref="Keys"/> preenchido, o <see cref="KeyedCryptographyService"/> atende as duas
/// interfaces; sem <see cref="Keys"/>, o <see cref="CryptographyService"/> de chave única usa
/// <see cref="SecretBase64"/>.
/// </para>
/// <para>
/// Para dados gravados por tempo indeterminado, como colunas criptografadas no banco: a chave fica sob controle da
/// aplicação e não gira sozinha.
/// </para>
/// </remarks>
public class CryptographyOptions
{
  #region Section

  /// <summary>
  /// Seção de configuração das opções de criptografia.
  /// </summary>
  public const string Section = "Cryptography";

  #endregion

  #region Private Properties

  /// <summary>
  /// Algoritmo de criptografia a ser utilizado, no nome canônico (<c>GCM</c>, <c>CBC</c> ou <c>CBCUnsafe</c>).
  /// </summary>
  private string _algorithm = "GCM";

  #endregion

  #region Properties

  /// <summary>
  /// Modo do AES-256 usado para cifrar e decifrar. Padrão: <c>GCM</c>.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Valores aceitos, sem diferenciar maiúsculas de minúsculas e sem os espaços das pontas:
  /// </para>
  /// <list type="bullet">
  ///   <item><description><c>GCM</c>: AES-256-GCM, com nonce aleatório e tag de autenticação em cada valor. Um valor alterado no banco não abre: o <c>Decrypt</c> lança <c>Cryptography.InvalidCipherText</c> em vez de devolver um texto adulterado.</description></item>
  ///   <item><description><c>CBC</c>: AES-256-CBC com IV aleatório em cada valor, sem autenticação: a alteração de um valor não é detectada como tal.</description></item>
  ///   <item><description><c>CBCUnsafe</c>: AES-256-CBC com IV zerado, só para ler dados legados gravados assim. O <c>Encrypt</c> lança <c>Options.Cryptography.AlgorithmDecryptOnly;CBCUnsafe</c>.</description></item>
  /// </list>
  /// <para>
  /// O <c>Decrypt</c> usa só o modo configurado: trocar o modo torna ilegíveis os valores gravados com o anterior,
  /// e a troca pede recifrar tudo. Com <see cref="Keys"/>, o modo vale para todas as chaves, inclusive a legada.
  /// </para>
  /// <para>
  /// Ausente, vazio ou só com espaços vale <c>GCM</c>. Qualquer outro valor lança
  /// <see cref="InternalServerErrorException"/> (<c>Options.Cryptography.AlgorithmNotSupported;{valor}</c>) no
  /// registro, e a aplicação não sobe. O valor lido é sempre o nome canônico, que o setter aceita de volta:
  /// <c>GCM</c> (também quando nunca foi atribuído), <c>CBC</c> ou <c>CBCUnsafe</c>. Copiar as opções de uma
  /// instância para outra preserva o modo.
  /// </para>
  /// </remarks>
  /// <exception cref="InternalServerErrorException">Quando o valor não corresponde a um algoritmo suportado.</exception>
  public string Algorithm
  {
    get => _algorithm;
    set => _algorithm = value?.Trim().ToUpperInvariant() switch
    {
      null or "" => "GCM",
      "CBC" => "CBC",
      "GCM" => "GCM",
      "CBCUNSAFE" => "CBCUnsafe",
      _ => throw new InternalServerErrorException($"Options.Cryptography.AlgorithmNotSupported;{value}")
    };
  }

  /// <summary>
  /// Chave AES-256, em Base64, do serviço de chave única. Padrão: nenhum (obrigatória sem <see cref="Keys"/>).
  /// </summary>
  /// <remarks>
  /// <para>
  /// Precisa representar exatamente 32 bytes, usados diretamente como chave, sem derivação. Gere uma chave
  /// aleatória com <c>Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))</c> ou
  /// <c>openssl rand -base64 32</c>. Trocar a chave torna ilegível tudo o que foi cifrado com a anterior: para
  /// trocar sem perder os valores, use <see cref="Keys"/>.
  /// </para>
  /// <para>
  /// É conferida no início da aplicação, com as opções finais (um <c>Configure</c> à parte também vale), ou, sem
  /// host, na primeira injeção do <c>ICryptographyService</c>: ausente, lança
  /// <c>Options.Cryptography.SecretNotConfigured</c>; fora do Base64,
  /// <c>Options.Cryptography.SecretBase64Invalid</c>; com outro tamanho,
  /// <c>Options.Cryptography.SecretBase64InvalidSize</c>.
  /// </para>
  /// <para>
  /// Com <see cref="Keys"/>, passa a ser a chave legada: só abre os valores gravados sem o prefixo <c>tk1.</c>, e
  /// pode ser removida quando não restar nenhum deles. Sem ela, um valor legado falha com
  /// <c>Cryptography.LegacyKeyNotConfigured</c>.
  /// </para>
  /// <para>
  /// Na linha 4.x existia também o <c>Secret</c> em texto, removido na v5. A chave que ele derivava é o SHA-256
  /// do texto: <c>Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(secret)))</c> informado aqui abre
  /// os mesmos valores, sem recifrar nada.
  /// </para>
  /// </remarks>
  public string? SecretBase64 { get; set; } = null;

  /// <summary>
  /// Identificador, em <see cref="Keys"/>, da chave que cifra os valores novos. Padrão: nenhum (obrigatório com
  /// <see cref="Keys"/>).
  /// </summary>
  /// <remarks>
  /// <para>
  /// A rotação é trocar este valor: os valores novos saem com a chave indicada, e os antigos continuam abrindo com a
  /// chave que os cifrou. É também a chave de destino do <c>ReEncrypt</c> e a referência do <c>IsCurrent</c>.
  /// </para>
  /// <para>
  /// Precisa ser um dos identificadores de <see cref="Keys"/>, com a mesma grafia (maiúsculas e minúsculas contam).
  /// Conferido no início da aplicação: ausente, lança <c>Options.Cryptography.CurrentKeyId.NotConfigured</c>; fora de
  /// <see cref="Keys"/>, <c>Options.Cryptography.CurrentKeyId.NotFound;{id}</c>. Sem <see cref="Keys"/>, não é usado.
  /// </para>
  /// </remarks>
  public string? CurrentKeyId { get; set; } = null;

  /// <summary>
  /// Chaves AES-256 por identificador, para trocar a chave sem recifrar tudo de uma vez. Padrão: vazio (serviço de
  /// chave única com <see cref="SecretBase64"/>).
  /// </summary>
  /// <remarks>
  /// <para>
  /// Cada entrada mapeia um identificador (letras, dígitos, hífen e sublinhado, sem ponto) para uma chave AES-256 em
  /// Base64, de exatamente 32 bytes. Preenchido na seção ou na ação do <c>AddTooarkCryptography</c>, onde o modo é
  /// decidido, o registro passa a ser o do <see cref="Interfaces.IKeyedCryptographyService"/>, que atende também quem
  /// injeta o <see cref="Interfaces.ICryptographyService"/>: os valores novos saem no formato
  /// <c>tk1.&lt;id&gt;.&lt;payload&gt;</c>, com a chave de <see cref="CurrentKeyId"/>, e cada valor abre com a chave
  /// do próprio prefixo. O prefixo aumenta o tamanho do valor gravado: dimensione a coluna.
  /// </para>
  /// <para>
  /// As chaves e os identificadores são conferidos no início da aplicação, e a aplicação não sobe com um deles
  /// inválido (<c>Options.Cryptography.KeyId.Invalid;{id}</c> ou <c>Options.Cryptography.Keys.Invalid;{id}</c>).
  /// Remover uma chave torna ilegíveis os valores cifrados com ela: o <c>Decrypt</c> lança
  /// <c>Cryptography.KeyNotFound;{id}</c>. Preenchido só num <c>Configure</c> à parte, com o serviço de chave única
  /// registrado, a aplicação não sobe (<c>Options.Cryptography.RegistrationOnly;Keys</c>), em vez de seguir sem
  /// rotação.
  /// </para>
  /// </remarks>
  public Dictionary<string, string> Keys { get; set; } = [];

  #endregion
}
