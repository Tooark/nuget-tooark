using System.Diagnostics.CodeAnalysis;
using Tooark.Exceptions;

namespace Tooark.Shared;

/// <summary>
/// Conferências comuns das opções dos pacotes Tooark: a faixa de um número, um nome contra a lista dos suportados e um
/// endereço HTTP.
/// </summary>
/// <remarks>
/// <para>
/// Toda falha sai como <see cref="InternalServerErrorException"/>, com a chave de mensagem que o pacote informa: as
/// opções são conferidas no registro, e um valor inválido é erro de configuração da aplicação, que deve aparecer no
/// startup.
/// </para>
/// <para>
/// Este arquivo é compilado dentro de cada pacote que o usa (item <c>Compile</c> com <c>Link</c> no .csproj), como tipo
/// interno, como o <c>StrictConfiguration</c>: a regra fica em um lugar só, sem API pública nova.
/// </para>
/// </remarks>
internal static class OptionsGuard
{
  #region Methods

  /// <summary>
  /// Confere a faixa de uma opção numérica.
  /// </summary>
  /// <param name="prefix">Prefixo da chave de mensagem do pacote, como <c>Options.Media.Image</c>.</param>
  /// <param name="key">Nome da opção, que vai na mensagem.</param>
  /// <param name="value">Valor informado.</param>
  /// <param name="minimum">Menor valor aceito.</param>
  /// <param name="maximum">Maior valor aceito.</param>
  /// <exception cref="InternalServerErrorException">
  /// Quando o valor está fora da faixa, com <c>{prefixo}.ValueInvalid;{chave};{mínimo};{máximo}</c>.
  /// </exception>
  internal static void Range(string prefix, string key, long value, long minimum, long maximum) =>
    Range($"{prefix}.ValueInvalid;{key}", value, minimum, maximum);

  /// <summary>
  /// Confere a faixa de uma opção numérica que tem chave de mensagem própria.
  /// </summary>
  /// <remarks>
  /// Serve aos pacotes que já documentam uma chave por opção, como <c>Options.Cache.DefaultDurationInvalid</c>: a
  /// mensagem continua a mesma, com a faixa nos parâmetros.
  /// </remarks>
  /// <param name="invalidKey">Chave de mensagem do valor fora da faixa, sem os parâmetros.</param>
  /// <param name="value">Valor informado.</param>
  /// <param name="minimum">Menor valor aceito.</param>
  /// <param name="maximum">Maior valor aceito.</param>
  /// <exception cref="InternalServerErrorException">
  /// Quando o valor está fora da faixa, com <c>{chave};{mínimo};{máximo}</c>.
  /// </exception>
  internal static void Range(string invalidKey, long value, long minimum, long maximum)
  {
    if (value < minimum || value > maximum)
    {
      throw new InternalServerErrorException($"{invalidKey};{minimum};{maximum}");
    }
  }

  /// <summary>
  /// Resolve um nome contra a lista dos suportados, sem diferenciar maiúsculas e sem os espaços das pontas.
  /// </summary>
  /// <param name="name">O nome informado.</param>
  /// <param name="supported">Os nomes suportados, na forma canônica.</param>
  /// <param name="notSupportedKey">Chave de mensagem do nome fora da lista, sem o parâmetro.</param>
  /// <returns>O nome na forma canônica, como está em <paramref name="supported"/>.</returns>
  /// <exception cref="InternalServerErrorException">
  /// Quando o nome não está na lista, com <c>{chave};{nome}</c> e o nome sem os espaços das pontas.
  /// </exception>
  internal static string Resolve(string? name, IReadOnlyList<string> supported, string notSupportedKey)
  {
    var trimmed = name?.Trim() ?? string.Empty;

    foreach (var item in supported)
    {
      if (string.Equals(item, trimmed, StringComparison.OrdinalIgnoreCase))
      {
        return item;
      }
    }

    throw new InternalServerErrorException($"{notSupportedKey};{trimmed}");
  }

  /// <summary>
  /// Resolve uma lista de nomes contra a lista dos suportados, como <see cref="Resolve(string?, IReadOnlyList{string}, string)"/>.
  /// </summary>
  /// <param name="names">Os nomes informados.</param>
  /// <param name="supported">Os nomes suportados, na forma canônica.</param>
  /// <param name="requiredKey">Mensagem completa da lista vazia.</param>
  /// <param name="notSupportedKey">Chave de mensagem do nome fora da lista, sem o parâmetro.</param>
  /// <returns>Os nomes na forma canônica, na ordem informada e sem repetição.</returns>
  /// <exception cref="InternalServerErrorException">
  /// Quando a lista está vazia, com <paramref name="requiredKey"/>, ou quando um nome não está na lista.
  /// </exception>
  internal static IReadOnlyList<string> Resolve(
    IReadOnlyCollection<string?> names,
    IReadOnlyList<string> supported,
    string requiredKey,
    string notSupportedKey
  )
  {
    if (names.Count == 0)
    {
      throw new InternalServerErrorException(requiredKey);
    }

    var resolved = new List<string>(names.Count);

    foreach (var name in names)
    {
      var item = Resolve(name, supported, notSupportedKey);

      if (!resolved.Contains(item, StringComparer.Ordinal))
      {
        resolved.Add(item);
      }
    }

    return resolved;
  }

  /// <summary>
  /// Confere um endereço HTTP opcional: vazio, ou uma URL absoluta com o esquema <c>https</c> (e <c>http</c>, quando
  /// permitido).
  /// </summary>
  /// <param name="value">O endereço informado.</param>
  /// <param name="invalidKey">Chave de mensagem do endereço inválido, sem o parâmetro.</param>
  /// <param name="requireHttps">Recusa o esquema <c>http</c>.</param>
  /// <returns>O endereço, ou nulo quando ele não é informado ou está em branco.</returns>
  /// <exception cref="InternalServerErrorException">
  /// Quando o endereço não é uma URL absoluta ou tem outro esquema, com <c>{chave};{endereço}</c>.
  /// </exception>
  internal static Uri? HttpUrl(string? value, string invalidKey, bool requireHttps = false)
  {
    if (string.IsNullOrWhiteSpace(value))
    {
      return null;
    }

    if (!IsHttpUrl(value, requireHttps, out var url))
    {
      throw new InternalServerErrorException($"{invalidKey};{value}");
    }

    return url;
  }

  /// <summary>
  /// Indica se o texto é uma URL absoluta com o esquema <c>https</c> (e <c>http</c>, quando permitido).
  /// </summary>
  /// <remarks>
  /// É a regra de <see cref="HttpUrl"/>, sem exceção: serve a quem monta a própria mensagem, ou junta outras regras à
  /// do esquema. Nulo e em branco não são URL.
  /// </remarks>
  /// <param name="value">O texto informado.</param>
  /// <param name="requireHttps">Recusa o esquema <c>http</c>.</param>
  /// <param name="url">A URL, quando o texto é válido.</param>
  /// <returns>Verdadeiro quando o texto é uma URL absoluta com esquema aceito.</returns>
  internal static bool IsHttpUrl(string? value, bool requireHttps, [NotNullWhen(true)] out Uri? url)
  {
    if (!Uri.TryCreate(value, UriKind.Absolute, out url)
      || !(url.Scheme == Uri.UriSchemeHttps || (!requireHttps && url.Scheme == Uri.UriSchemeHttp)))
    {
      url = null;

      return false;
    }

    return true;
  }

  #endregion
}
