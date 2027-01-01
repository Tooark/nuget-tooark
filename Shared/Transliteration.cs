namespace Tooark.Shared;

/// <summary>
/// Tabela de transliteração dos caracteres que a decomposição Unicode (FormD) não reduz a uma letra de a a z: símbolos
/// (<c>&amp;</c>, <c>@</c>, moedas), ligaduras (<c>æ</c>, <c>œ</c>, <c>ß</c>) e letras com barra (<c>ø</c>, <c>đ</c>,
/// <c>ł</c>). Traz também as letras latinas acentuadas.
/// </summary>
/// <remarks>
/// <para>
/// A decomposição depende do ICU. Em modo invariante, o das imagens Alpine e chiseled, o .NET devolve o texto como veio, e
/// a letra acentuada chega aqui inteira: sem ela na tabela, <c>João</c> viraria <c>JOO</c>. Com o ICU, a letra já chega
/// sem o acento, e essa parte da tabela não é consultada.
/// </para>
/// <para>
/// Usada pelo <c>Normalize.Value</c> do Tooark.Utils, em maiúscula, e pelo <c>ToSlug</c> do Tooark.Extensions, em
/// minúscula: os dois transliteram o mesmo caractere da mesma forma.
/// </para>
/// <para>
/// Este arquivo é compilado dentro de cada pacote que o usa (item <c>Compile</c> com <c>Link</c> no .csproj), como tipo
/// interno, como o <c>StrictConfiguration</c>: a tabela fica em um lugar só, sem API pública nova.
/// </para>
/// </remarks>
internal static class Transliteration
{
  #region Methods

  /// <summary>
  /// Translitera um caractere já em minúscula.
  /// </summary>
  /// <remarks>
  /// As letras maiúsculas com barra (<c>Ø</c>, <c>Đ</c>, <c>Ð</c>, <c>Ł</c>) entram pela minúscula correspondente.
  /// </remarks>
  /// <param name="lower">O caractere, já em minúscula.</param>
  /// <returns>
  /// O texto transliterado, em minúscula e só com letras de a a z, ou nulo quando o caractere não está na tabela.
  /// </returns>
  public static string? ToLower(char lower) => lower switch
  {
    '&' => "and", // E comercial
    '@' => "at", // Arroba
    '$' => "dollar", // Cifrão
    '€' => "euro", // Euro
    '£' => "pound", // Libra esterlina
    '¥' => "yen", // Iene
    '©' => "c", // Símbolo de copyright
    '®' => "r", // Símbolo de marca registrada
    '™' => "tm", // Símbolo de marca comercial
    'º' => "o", // Masculino ordinal
    'ª' => "a", // Feminino ordinal
    'ß' => "ss", // Eszett alemão
    'æ' => "ae", // Ligadura ae
    'œ' => "oe", // Ligadura oe
    'ø' => "o", // O com barra
    'đ' or 'ð' => "d", // D com barra e eth islandês
    'ł' => "l", // L com barra
    'þ' => "th", // Thorn islandês

    // As letras latinas que o Unicode decompõe em uma letra de a a z, ou da tabela acima, e um acento
    'à' or 'á' or 'â' or 'ã' or 'ä' or 'å' or 'ā' or 'ă' or 'ą' or 'ǎ' or 'ǟ' or 'ǡ' or 'ǻ' or 'ȁ' or 'ȃ' or 'ȧ'
      or 'ḁ' or 'ạ' or 'ả' or 'ấ' or 'ầ' or 'ẩ' or 'ẫ' or 'ậ' or 'ắ' or 'ằ' or 'ẳ' or 'ẵ' or 'ặ' => "a",
    'ǣ' or 'ǽ' => "ae",
    'ḃ' or 'ḅ' or 'ḇ' => "b",
    'ç' or 'ć' or 'ĉ' or 'ċ' or 'č' or 'ḉ' => "c",
    'ď' or 'ḋ' or 'ḍ' or 'ḏ' or 'ḑ' or 'ḓ' => "d",
    'è' or 'é' or 'ê' or 'ë' or 'ē' or 'ĕ' or 'ė' or 'ę' or 'ě' or 'ȅ' or 'ȇ' or 'ȩ' or 'ḕ' or 'ḗ' or 'ḙ' or 'ḛ'
      or 'ḝ' or 'ẹ' or 'ẻ' or 'ẽ' or 'ế' or 'ề' or 'ể' or 'ễ' or 'ệ' => "e",
    'ḟ' => "f",
    'ĝ' or 'ğ' or 'ġ' or 'ģ' or 'ǧ' or 'ǵ' or 'ḡ' => "g",
    'ĥ' or 'ȟ' or 'ḣ' or 'ḥ' or 'ḧ' or 'ḩ' or 'ḫ' or 'ẖ' => "h",
    'ì' or 'í' or 'î' or 'ï' or 'ĩ' or 'ī' or 'ĭ' or 'į' or 'İ' or 'ǐ' or 'ȉ' or 'ȋ' or 'ḭ' or 'ḯ' or 'ỉ' or 'ị' => "i",
    'ĵ' or 'ǰ' => "j",
    'ķ' or 'ǩ' or 'ḱ' or 'ḳ' or 'ḵ' => "k",
    'ĺ' or 'ļ' or 'ľ' or 'ḷ' or 'ḹ' or 'ḻ' or 'ḽ' => "l",
    'ḿ' or 'ṁ' or 'ṃ' => "m",
    'ñ' or 'ń' or 'ņ' or 'ň' or 'ǹ' or 'ṅ' or 'ṇ' or 'ṉ' or 'ṋ' => "n",
    'ò' or 'ó' or 'ô' or 'õ' or 'ö' or 'ō' or 'ŏ' or 'ő' or 'ơ' or 'ǒ' or 'ǫ' or 'ǭ' or 'ǿ' or 'ȍ' or 'ȏ' or 'ȫ'
      or 'ȭ' or 'ȯ' or 'ȱ' or 'ṍ' or 'ṏ' or 'ṑ' or 'ṓ' or 'ọ' or 'ỏ' or 'ố' or 'ồ' or 'ổ' or 'ỗ' or 'ộ' or 'ớ'
      or 'ờ' or 'ở' or 'ỡ' or 'ợ' => "o",
    'ṕ' or 'ṗ' => "p",
    'ŕ' or 'ŗ' or 'ř' or 'ȑ' or 'ȓ' or 'ṙ' or 'ṛ' or 'ṝ' or 'ṟ' => "r",
    'ś' or 'ŝ' or 'ş' or 'š' or 'ș' or 'ṡ' or 'ṣ' or 'ṥ' or 'ṧ' or 'ṩ' => "s",
    'ţ' or 'ť' or 'ț' or 'ṫ' or 'ṭ' or 'ṯ' or 'ṱ' or 'ẗ' => "t",
    'ù' or 'ú' or 'û' or 'ü' or 'ũ' or 'ū' or 'ŭ' or 'ů' or 'ű' or 'ų' or 'ư' or 'ǔ' or 'ǖ' or 'ǘ' or 'ǚ' or 'ǜ'
      or 'ȕ' or 'ȗ' or 'ṳ' or 'ṵ' or 'ṷ' or 'ṹ' or 'ṻ' or 'ụ' or 'ủ' or 'ứ' or 'ừ' or 'ử' or 'ữ' or 'ự' => "u",
    'ṽ' or 'ṿ' => "v",
    'ŵ' or 'ẁ' or 'ẃ' or 'ẅ' or 'ẇ' or 'ẉ' or 'ẘ' => "w",
    'ẋ' or 'ẍ' => "x",
    'ý' or 'ÿ' or 'ŷ' or 'ȳ' or 'ẏ' or 'ẙ' or 'ỳ' or 'ỵ' or 'ỷ' or 'ỹ' => "y",
    'ź' or 'ż' or 'ž' or 'ẑ' or 'ẓ' or 'ẕ' => "z",
    _ => null,
  };

  #endregion
}
