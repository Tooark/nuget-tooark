using System.Globalization;
using System.Text;

namespace Tooark.Utils;

/// <summary>
/// Classe estática que fornece métodos para normalização de strings.
/// </summary>
public static class Normalize
{
  /// <summary>
  /// Normaliza um valor removendo espaços, convertendo para maiúscula e substituindo caracteres especiais.
  /// </summary>
  /// <param name="value">O valor a ser normalizado. Valor nulo resulta em string vazia.</param>
  /// <returns>Uma string contendo o valor normalizado.</returns>
  public static string Value(string? value)
  {
    // Verifica se o valor é nulo
    if (value == null)
    {
      return "";
    }

    // Normaliza a string para decompor caracteres acentuados. Sem o ICU, nada se decompõe, e a tabela cobre as letras latinas
    var normalized = value.Normalize(NormalizationForm.FormD);

    // StringBuilder para construir o valor normalizado
    var normalizedValue = new StringBuilder();

    // Percorre cada caractere do valor
    foreach (char c in normalized)
    {
      // Ignora diacríticos
      if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
      {
        continue;
      }

      var lower = char.ToLowerInvariant(c);

      // Translitera os casos especiais que não se decompõem bem, com a mesma tabela do ToSlug do Tooark.Extensions
      var transliterated = Transliteration.ToLower(lower);

      if (transliterated is not null)
      {
        foreach (var letter in transliterated)
        {
          normalizedValue.Append(char.ToUpperInvariant(letter));
        }

        continue;
      }

      // Converte o caractere para maiúscula
      var upper = char.ToUpperInvariant(lower);

      // Mantém só números e letras de A a Z
      if ((upper >= '0' && upper <= '9') || (upper >= 'A' && upper <= 'Z'))
      {
        normalizedValue.Append(upper);
      }
    }

    // Retorna o valor normalizado
    return normalizedValue.ToString();
  }
}
