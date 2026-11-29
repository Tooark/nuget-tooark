using Tooark.Exceptions;

namespace Tooark.Caching.Internal;

/// <summary>
/// Regras das chaves e das tags e o prefixo de cada escopo.
/// </summary>
/// <remarks>
/// A chave que vai para o motor é o prefixo do escopo seguido da chave da aplicação: <c>g:{chave}</c> no escopo
/// compartilhado e <c>t:{tenant}:{chave}</c> no do tenant, com o tenant em 32 dígitos hexadecimais. As tags seguem a
/// mesma regra. Os dois prefixos não se confundem, então uma chave da aplicação nunca alcança a entrada de outro
/// escopo, qualquer que seja o texto dela.
/// </remarks>
internal static class CacheKeys
{
  /// <summary>
  /// Prefixo das entradas compartilhadas por todos os tenants.
  /// </summary>
  internal const string SharedPrefix = "g:";

  /// <summary>
  /// Monta o prefixo das entradas de um tenant.
  /// </summary>
  /// <param name="tenantId">O tenant, nem nulo nem vazio.</param>
  /// <returns>O prefixo.</returns>
  internal static string TenantPrefix(Guid tenantId) => string.Concat("t:", tenantId.ToString("N"), ":");

  /// <summary>
  /// Confere a chave da aplicação.
  /// </summary>
  /// <param name="key">A chave.</param>
  /// <exception cref="InternalServerErrorException">Quando a chave é nula ou em branco.</exception>
  internal static void EnsureKey(string key)
  {
    if (string.IsNullOrWhiteSpace(key))
    {
      throw new InternalServerErrorException("Cache.KeyRequired");
    }
  }

  /// <summary>
  /// Confere uma tag.
  /// </summary>
  /// <param name="tag">A tag.</param>
  /// <exception cref="InternalServerErrorException">Quando a tag é nula ou em branco.</exception>
  internal static void EnsureTag(string tag)
  {
    if (string.IsNullOrWhiteSpace(tag))
    {
      throw new InternalServerErrorException("Cache.TagRequired");
    }
  }

  /// <summary>
  /// Confere as opções de uma entrada.
  /// </summary>
  /// <param name="options">As opções.</param>
  /// <exception cref="InternalServerErrorException">Quando um tempo não é positivo ou uma tag está em branco.</exception>
  internal static void EnsureEntry(CacheEntryOptions options)
  {
    if (options.Duration is { } duration && duration <= TimeSpan.Zero)
    {
      throw new InternalServerErrorException("Cache.Entry.DurationInvalid");
    }

    if (options.NegativeDuration is { } negative && negative <= TimeSpan.Zero)
    {
      throw new InternalServerErrorException("Cache.Entry.NegativeDurationInvalid");
    }

    if (options.Tags is not null)
    {
      foreach (var tag in options.Tags)
      {
        EnsureTag(tag);
      }
    }
  }

  /// <summary>
  /// Acrescenta o prefixo do escopo às tags da entrada.
  /// </summary>
  /// <param name="tags">As tags da aplicação, já conferidas.</param>
  /// <param name="prefix">O prefixo do escopo.</param>
  /// <returns>As tags com o prefixo, ou nulo quando não há tags.</returns>
  internal static string[]? ScopeTags(IReadOnlyCollection<string>? tags, string prefix)
  {
    if (tags is null || tags.Count == 0)
    {
      return null;
    }

    var scoped = new string[tags.Count];
    var index = 0;

    foreach (var tag in tags)
    {
      scoped[index++] = prefix + tag;
    }

    return scoped;
  }
}
