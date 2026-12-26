namespace Tooark.Shared;

/// <summary>
/// Letras latinas acentuadas, e a letra de cada uma sem o acento.
/// </summary>
/// <remarks>
/// <para>
/// A decomposição Unicode (FormD) separa a letra do acento, mas depende do ICU. Em modo invariante, o das imagens
/// Alpine e chiseled, o .NET devolve o texto como veio, e a letra chega aqui com o acento: sem esta tabela,
/// <c>João</c> viraria <c>JOO</c>. Com o ICU, a letra já chega sem ele, e nada muda.
/// </para>
/// <para>
/// Este arquivo é compilado dentro do Tooark.Utils e do Tooark.Extensions (item <c>Compile</c> com <c>Link</c> no
/// .csproj), como tipo interno, para o <c>Normalize.Value</c> e o <c>ToSlug</c> tirarem os mesmos acentos.
/// </para>
/// </remarks>
internal static class LatinLetters
{
  /// <summary>
  /// Tira o acento de uma letra latina.
  /// </summary>
  /// <param name="lower">A letra, em minúscula.</param>
  /// <returns>A letra sem o acento, ou o próprio caractere quando ele não é uma letra latina acentuada.</returns>
  internal static char WithoutAccent(char lower) => lower switch
  {
    'à' or 'á' or 'â' or 'ã' or 'ä' or 'å' or 'ā' or 'ă' or 'ą' or 'ǎ' or 'ǟ' or 'ǡ' or 'ǻ' or 'ȁ' or 'ȃ' or 'ȧ'
      or 'ḁ' or 'ạ' or 'ả' or 'ấ' or 'ầ' or 'ẩ' or 'ẫ' or 'ậ' or 'ắ' or 'ằ' or 'ẳ' or 'ẵ' or 'ặ' => 'a',
    'ǣ' or 'ǽ' => 'æ',
    'ḃ' or 'ḅ' or 'ḇ' => 'b',
    'ç' or 'ć' or 'ĉ' or 'ċ' or 'č' or 'ḉ' => 'c',
    'ď' or 'ḋ' or 'ḍ' or 'ḏ' or 'ḑ' or 'ḓ' => 'd',
    'è' or 'é' or 'ê' or 'ë' or 'ē' or 'ĕ' or 'ė' or 'ę' or 'ě' or 'ȅ' or 'ȇ' or 'ȩ' or 'ḕ' or 'ḗ' or 'ḙ' or 'ḛ'
      or 'ḝ' or 'ẹ' or 'ẻ' or 'ẽ' or 'ế' or 'ề' or 'ể' or 'ễ' or 'ệ' => 'e',
    'ḟ' => 'f',
    'ĝ' or 'ğ' or 'ġ' or 'ģ' or 'ǧ' or 'ǵ' or 'ḡ' => 'g',
    'ĥ' or 'ȟ' or 'ḣ' or 'ḥ' or 'ḧ' or 'ḩ' or 'ḫ' or 'ẖ' => 'h',
    'ì' or 'í' or 'î' or 'ï' or 'ĩ' or 'ī' or 'ĭ' or 'į' or 'İ' or 'ǐ' or 'ȉ' or 'ȋ' or 'ḭ' or 'ḯ' or 'ỉ' or 'ị' => 'i',
    'ĵ' or 'ǰ' => 'j',
    'ķ' or 'ǩ' or 'ḱ' or 'ḳ' or 'ḵ' => 'k',
    'ĺ' or 'ļ' or 'ľ' or 'ḷ' or 'ḹ' or 'ḻ' or 'ḽ' => 'l',
    'ḿ' or 'ṁ' or 'ṃ' => 'm',
    'ñ' or 'ń' or 'ņ' or 'ň' or 'ǹ' or 'ṅ' or 'ṇ' or 'ṉ' or 'ṋ' => 'n',
    'ò' or 'ó' or 'ô' or 'õ' or 'ö' or 'ō' or 'ŏ' or 'ő' or 'ơ' or 'ǒ' or 'ǫ' or 'ǭ' or 'ǿ' or 'ȍ' or 'ȏ' or 'ȫ'
      or 'ȭ' or 'ȯ' or 'ȱ' or 'ṍ' or 'ṏ' or 'ṑ' or 'ṓ' or 'ọ' or 'ỏ' or 'ố' or 'ồ' or 'ổ' or 'ỗ' or 'ộ' or 'ớ'
      or 'ờ' or 'ở' or 'ỡ' or 'ợ' => 'o',
    'ṕ' or 'ṗ' => 'p',
    'ŕ' or 'ŗ' or 'ř' or 'ȑ' or 'ȓ' or 'ṙ' or 'ṛ' or 'ṝ' or 'ṟ' => 'r',
    'ś' or 'ŝ' or 'ş' or 'š' or 'ș' or 'ṡ' or 'ṣ' or 'ṥ' or 'ṧ' or 'ṩ' => 's',
    'ţ' or 'ť' or 'ț' or 'ṫ' or 'ṭ' or 'ṯ' or 'ṱ' or 'ẗ' => 't',
    'ù' or 'ú' or 'û' or 'ü' or 'ũ' or 'ū' or 'ŭ' or 'ů' or 'ű' or 'ų' or 'ư' or 'ǔ' or 'ǖ' or 'ǘ' or 'ǚ' or 'ǜ'
      or 'ȕ' or 'ȗ' or 'ṳ' or 'ṵ' or 'ṷ' or 'ṹ' or 'ṻ' or 'ụ' or 'ủ' or 'ứ' or 'ừ' or 'ử' or 'ữ' or 'ự' => 'u',
    'ṽ' or 'ṿ' => 'v',
    'ŵ' or 'ẁ' or 'ẃ' or 'ẅ' or 'ẇ' or 'ẉ' or 'ẘ' => 'w',
    'ẋ' or 'ẍ' => 'x',
    'ý' or 'ÿ' or 'ŷ' or 'ȳ' or 'ẏ' or 'ẙ' or 'ỳ' or 'ỵ' or 'ỷ' or 'ỹ' => 'y',
    'ź' or 'ż' or 'ž' or 'ẑ' or 'ẓ' or 'ẕ' => 'z',
    _ => lower,
  };
}
