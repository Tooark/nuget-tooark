using System.Globalization;
using System.Text;
using Tooark.Utils;

namespace Tooark.Extensions;

/// <summary>
/// Métodos de extensão para a classe String.
/// </summary>
/// <remarks>
/// Todos os métodos aceitam valor nulo e devolvem uma string vazia quando o valor é nulo ou vazio.
/// </remarks>
public static class StringExtensions
{
  #region Methods

  /// <summary>
  /// Converte uma string para Base64.
  /// </summary>
  /// <param name="value">A string a ser convertida.</param>
  /// <returns>A string convertida para Base64.</returns>
  public static string ToBase64(this string? value)
  {
    // Valor ausente não tem representação em Base64
    if (string.IsNullOrEmpty(value))
    {
      return string.Empty;
    }

    return Convert.ToBase64String(Encoding.UTF8.GetBytes(value));
  }

  /// <summary>
  /// Converte uma string de Base64 para texto.
  /// </summary>
  /// <param name="value">A string em Base64 a ser convertida.</param>
  /// <returns>A string convertida de Base64 para texto, lida como UTF-8.</returns>
  /// <exception cref="FormatException">Se o valor não for um Base64 válido.</exception>
  public static string FromBase64(this string? value)
  {
    // Valor ausente não tem texto a recuperar
    if (string.IsNullOrEmpty(value))
    {
      return string.Empty;
    }

    return Encoding.UTF8.GetString(Convert.FromBase64String(value));
  }

  /// <summary>
  /// Converte uma string para slug.
  /// </summary>
  /// <remarks>
  /// Converte para minúscula, remove os acentos e translitera alguns símbolos (como <c>&amp;</c> para
  /// <c>and</c>). Cada sequência de outros caracteres, incluindo espaços, vira um único hífen, sem hífen no
  /// início nem no fim. Valor só com espaços devolve string vazia.
  /// </remarks>
  /// <param name="value">A string a ser convertida.</param>
  /// <returns>A string convertida para slug.</returns>
  public static string ToSlug(this string? value)
  {
    // Verifica se a string é nula ou vazia
    if (string.IsNullOrWhiteSpace(value))
    {
      return string.Empty;
    }

    var normalizedString = value.Normalize(NormalizationForm.FormD);
    var slugBuilder = new StringBuilder(normalizedString.Length);
    var lastWasHyphen = false;

    // Percorre cada caractere da string normalizada
    foreach (var c in normalizedString)
    {
      // Ignora diacríticos
      if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
      {
        continue;
      }

      var lower = char.ToLowerInvariant(c);

      // Transliteração pontual (após remover diacríticos)
      var transliterated = Transliterate(lower);

      // O texto transliterado tem só letras de a a z, então entra direto no slug
      if (transliterated is not null)
      {
        slugBuilder.Append(transliterated);
        lastWasHyphen = false;
        continue;
      }

      // Letras e números são mantidos
      if ((lower >= 'a' && lower <= 'z') || (lower >= '0' && lower <= '9'))
      {
        slugBuilder.Append(lower);
        lastWasHyphen = false;
        continue;
      }

      // Espaços e caracteres especiais viram hífen, com compactação
      if (slugBuilder.Length > 0 && !lastWasHyphen)
      {
        slugBuilder.Append('-');
        lastWasHyphen = true;
      }
    }

    // Remove hífen no fim
    if (slugBuilder.Length > 0 && slugBuilder[^1] == '-')
    {
      slugBuilder.Length--;
    }

    return slugBuilder.ToString();
  }

  /// <summary>
  /// Normaliza uma string.
  /// </summary>
  /// <remarks>
  /// Usa o <c>Normalize.Value</c> do Tooark.Utils: remove os acentos, translitera alguns símbolos (como
  /// <c>&amp;</c> para <c>AND</c>), descarta todo caractere que não seja letra de A a Z ou dígito, incluindo
  /// espaços e pontuação, e converte para maiúscula.
  /// </remarks>
  /// <param name="value">A string a ser normalizada.</param>
  /// <returns>Uma string normalizada.</returns>
  public static string ToNormalize(this string? value)
  {
    return Normalize.Value(value);
  }

  /// <summary>
  /// Converte uma string de Snake Case para Pascal Case.
  /// </summary>
  /// <param name="value">A string em Snake Case.</param>
  /// <returns>A string convertida para Pascal Case.</returns>
  public static string FromSnakeToPascalCase(this string? value)
  {
    // Verifica se a string é nula ou vazia
    if (string.IsNullOrEmpty(value))
    {
      return string.Empty;
    }

    // Converte a string para Pascal Case
    return string
      .Join("", value
      .Split('_')
      .Where(word => !string.IsNullOrEmpty(word))
      .Select(word => word.Length > 0 ? (char.ToUpperInvariant(word[0]) + word[1..].ToLowerInvariant()) : ""));
  }

  /// <summary>
  /// Converte uma string de Snake Case para Camel Case.
  /// </summary>
  /// <param name="value">A string em Snake Case.</param>
  /// <returns>A string convertida para Camel Case.</returns>
  public static string FromSnakeToCamelCase(this string? value)
  {
    // Verifica se a string é nula ou vazia
    if (string.IsNullOrEmpty(value))
    {
      return string.Empty;
    }

    // Converte a string para Pascal Case
    var pascalCase = FromSnakeToPascalCase(value);

    // Converte a string para Camel Case, mantendo a primeira letra minúscula
    return pascalCase.Length > 0 ? (char.ToLowerInvariant(pascalCase[0]) + pascalCase[1..]) : "";
  }

  /// <summary>
  /// Converte uma string de Snake Case para Kebab Case.
  /// </summary>
  /// <param name="value">A string em Snake Case.</param>
  /// <returns>A string convertida para Kebab Case.</returns>
  public static string FromSnakeToKebabCase(this string? value)
  {
    // Verifica se a string é nula ou vazia
    if (string.IsNullOrEmpty(value))
    {
      return string.Empty;
    }

    // Converte a string para Kebab Case
    return string
            .Join('-', value.Split('_')
            .Where(word => !string.IsNullOrEmpty(word))
            .Select(word => word.ToLowerInvariant()));
  }

  /// <summary>
  /// Converte uma string de Pascal Case para Snake Case.
  /// </summary>
  /// <param name="value">A string em Pascal Case.</param>
  /// <returns>A string convertida para Snake Case.</returns>
  public static string FromPascalToSnakeCase(this string? value)
  {
    // Verifica se a string é nula ou vazia
    if (string.IsNullOrEmpty(value))
    {
      return string.Empty;
    }

    // Converte a string para Snake Case
    return string
            .Concat(value
            .Select((x, i) =>
              i > 0 && char.IsUpper(x) ?
                "_" + char.ToLowerInvariant(x) :
                x.ToString()))
            .ToLowerInvariant();
  }

  /// <summary>
  /// Converte uma string de Camel Case para Snake Case.
  /// </summary>
  /// <param name="value">A string em Camel Case.</param>
  /// <returns>A string convertida para Snake Case.</returns>
  public static string FromCamelToSnakeCase(this string? value)
  {
    // Verifica se a string é nula ou vazia
    if (string.IsNullOrEmpty(value))
    {
      return string.Empty;
    }

    // Converte a string para Snake Case
    return FromPascalToSnakeCase(value);
  }

  /// <summary>
  /// Converte uma string de Kebab Case para Snake Case.
  /// </summary>
  /// <param name="value">A string em Kebab Case.</param>
  /// <returns>A string convertida para Snake Case.</returns>
  public static string FromKebabToSnakeCase(this string? value)
  {
    // Verifica se a string é nula ou vazia
    if (string.IsNullOrEmpty(value))
    {
      return string.Empty;
    }

    // Converte a string para Kebab Case
    return string
            .Join('_', value.Split('-')
            .Where(word => !string.IsNullOrEmpty(word))
            .Select(word => word.ToLowerInvariant()));
  }

  #endregion

  #region Private Methods

  /// <summary>
  /// Translitera os símbolos e as letras que não se decompõem ao remover os acentos.
  /// </summary>
  /// <remarks>
  /// É a mesma tabela do <c>Normalize.Value</c> do Tooark.Utils, em minúscula.
  /// </remarks>
  /// <param name="lower">O caractere, já em minúscula.</param>
  /// <returns>O texto transliterado, só com letras de a a z, ou nulo quando o caractere não está na tabela.</returns>
  private static string? Transliterate(char lower) => lower switch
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
    'ø' => "o", // O com barra, e o maiúsculo 'Ø'
    'đ' or 'ð' => "d", // D com barra e eth islandês, e os maiúsculos 'Đ' e 'Ð'
    'ł' => "l", // L com barra, e o maiúsculo 'Ł'
    'þ' => "th", // Thorn islandês
    _ => null,
  };

  #endregion
}
