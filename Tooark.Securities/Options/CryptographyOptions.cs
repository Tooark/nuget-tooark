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
/// <see cref="SecretBase64"/> ou, sem ela, <see cref="Secret"/>.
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
  /// Valores aceitos, sem diferenciar maiúsculas de minúsculas:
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
  /// Ausente ou nulo vale <c>GCM</c>. Qualquer outro valor também vale <c>GCM</c>, sem erro, inclusive um nome
  /// digitado errado ou com espaços nas pontas (<c>"CBC "</c>): confira o valor quando os dados foram gravados com
  /// outro modo. O valor lido é sempre o nome canônico, que o setter aceita de volta: <c>GCM</c> (também quando
  /// nunca foi atribuído), <c>CBC</c> ou <c>CBCUnsafe</c>. Copiar as opções de uma instância para outra preserva o
  /// modo.
  /// </para>
  /// </remarks>
  public string Algorithm
  {
    get => _algorithm;
    set => _algorithm = value?.ToUpperInvariant() switch
    {
      "CBC" => "CBC",
      "GCM" => "GCM",
      "CBCUNSAFE" => "CBCUnsafe",
      _ => "GCM"
    } ?? "GCM";
  }

  /// <summary>
  /// Texto do qual a chave AES-256 do serviço de chave única é derivada, por SHA-256. Padrão: nenhum. Obsoleto: use
  /// <see cref="SecretBase64"/>.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Vale só quando <see cref="SecretBase64"/> não é informado: com os dois, <see cref="SecretBase64"/> tem
  /// prioridade e este é ignorado. Sem nenhum dos dois e sem <see cref="Keys"/>, a criação do serviço lança
  /// <c>Options.Cryptography.SecretNotConfigured</c>. Trocar o texto torna ilegível tudo o que foi cifrado com a
  /// chave anterior. Com <see cref="Keys"/>, faz o papel de chave legada descrito em <see cref="SecretBase64"/>.
  /// </para>
  /// <para>
  /// A chave derivada de um texto é mais fraca do que uma chave aleatória. Troque por <see cref="SecretBase64"/> com o
  /// valor <c>Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(secret)))</c>: é a mesma chave que este
  /// texto deriva, então os valores já cifrados continuam abrindo, sem recifrar nada. Será removido na v5.
  /// </para>
  /// </remarks>
  [Obsolete("Use SecretBase64 with Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(secret))), the same key. Will be removed in v5.")]
  public string? Secret { get; set; } = null;

  /// <summary>
  /// Chave AES-256, em Base64, do serviço de chave única. Padrão: nenhum (sem <see cref="Keys"/>, é obrigatório
  /// informar esta chave ou <see cref="Secret"/>).
  /// </summary>
  /// <remarks>
  /// <para>
  /// Precisa representar exatamente 32 bytes, usados diretamente como chave, sem derivação. Gere uma chave
  /// aleatória com <c>Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))</c> ou
  /// <c>openssl rand -base64 32</c>. Trocar a chave torna ilegível tudo o que foi cifrado com a anterior: para
  /// trocar sem perder os valores, use <see cref="Keys"/>. Com <see cref="Secret"/> também informado, esta chave
  /// tem prioridade.
  /// </para>
  /// <para>
  /// É conferida quando o serviço é criado, na primeira vez em que o <c>ICryptographyService</c> é injetado, e não
  /// no registro: fora do Base64, lança <c>Options.Cryptography.SecretBase64Invalid</c>; com outro tamanho,
  /// <c>Options.Cryptography.SecretBase64InvalidSize</c>. Sem ela e sem <see cref="Secret"/>, lança
  /// <c>Options.Cryptography.SecretNotConfigured</c>.
  /// </para>
  /// <para>
  /// Com <see cref="Keys"/>, passa a ser a chave legada, com <see cref="Secret"/> no lugar dela quando não é
  /// informada: só abre os valores gravados sem o prefixo <c>tk1.</c>, e pode ser removida quando não restar nenhum
  /// deles. Sem nenhuma das duas, um valor legado falha com <c>Cryptography.LegacyKeyNotConfigured</c>.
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
  /// Precisa ser um dos identificadores de <see cref="Keys"/>, com a mesma grafia (maiúsculas e minúsculas
  /// contam). Conferido no registro: ausente, lança <c>Options.Cryptography.CurrentKeyId.NotConfigured</c>; fora
  /// de <see cref="Keys"/>, <c>Options.Cryptography.CurrentKeyId.NotFound;{id}</c>. Sem <see cref="Keys"/>, não é
  /// usado.
  /// </para>
  /// </remarks>
  public string? CurrentKeyId { get; set; } = null;

  /// <summary>
  /// Chaves AES-256 por identificador, para trocar a chave sem recifrar tudo de uma vez. Padrão: vazio (serviço de
  /// chave única com <see cref="SecretBase64"/> ou <see cref="Secret"/>).
  /// </summary>
  /// <remarks>
  /// <para>
  /// Cada entrada mapeia um identificador (letras, dígitos, hífen e sublinhado, sem ponto) para uma chave AES-256
  /// em Base64, de exatamente 32 bytes. Preenchido, o registro passa a ser o do
  /// <see cref="Interfaces.IKeyedCryptographyService"/>, que atende também quem injeta o
  /// <see cref="Interfaces.ICryptographyService"/>: os valores novos saem no formato
  /// <c>tk1.&lt;id&gt;.&lt;payload&gt;</c>, com a chave de <see cref="CurrentKeyId"/>, e cada valor abre com a
  /// chave do próprio prefixo. O prefixo aumenta o tamanho do valor gravado: dimensione a coluna.
  /// </para>
  /// <para>
  /// As chaves e os identificadores são conferidos no registro, e a aplicação não sobe com um deles inválido
  /// (<c>Options.Cryptography.KeyId.Invalid;{id}</c> ou <c>Options.Cryptography.Keys.Invalid;{id}</c>). Remover
  /// uma chave torna ilegíveis os valores cifrados com ela: o <c>Decrypt</c> lança
  /// <c>Cryptography.KeyNotFound;{id}</c>.
  /// </para>
  /// </remarks>
  public Dictionary<string, string> Keys { get; set; } = [];

  #endregion
}
