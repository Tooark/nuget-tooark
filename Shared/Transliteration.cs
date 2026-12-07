namespace Tooark.Shared;

/// <summary>
/// Tabela de transliteração dos caracteres que a decomposição Unicode (FormD) não reduz a uma letra de a a z: símbolos
/// (<c>&amp;</c>, <c>@</c>, moedas), ligaduras (<c>æ</c>, <c>œ</c>, <c>ß</c>) e letras com barra (<c>ø</c>, <c>đ</c>,
/// <c>ł</c>).
/// </summary>
/// <remarks>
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
    _ => null,
  };

  #endregion
}
