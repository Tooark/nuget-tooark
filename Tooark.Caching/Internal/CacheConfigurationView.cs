using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Primitives;
using Tooark.Caching.Options;

namespace Tooark.Caching.Internal;

/// <summary>
/// Visão da configuração da aplicação em que a seção <c>Cache</c> não mostra a subseção <c>Cache:Distributed</c>.
/// </summary>
/// <remarks>
/// A configuração estrita recusa qualquer filho da seção que não seja uma propriedade das opções. A subseção
/// <c>Distributed</c> pertence ao <c>Tooark.Caching.Distributed</c>, que a confere contra as próprias opções: sem esta
/// visão, a leitura da seção <c>Cache</c> recusaria a configuração do nível distribuído. Só esse filho é escondido;
/// uma chave desconhecida em qualquer outro lugar da seção continua falhando.
/// </remarks>
/// <param name="configuration">A configuração da aplicação (raiz).</param>
internal sealed class CacheConfigurationView(IConfiguration configuration) : IConfiguration
{
  /// <inheritdoc/>
  public string? this[string key]
  {
    get => configuration[key];
    set => configuration[key] = value;
  }

  /// <inheritdoc/>
  public IEnumerable<IConfigurationSection> GetChildren() => configuration.GetChildren();

  /// <inheritdoc/>
  public IChangeToken GetReloadToken() => configuration.GetReloadToken();

  /// <inheritdoc/>
  public IConfigurationSection GetSection(string key)
  {
    var section = configuration.GetSection(key);

    return string.Equals(key, CacheOptions.Section, StringComparison.OrdinalIgnoreCase) ? new CacheSection(section) : section;
  }

  /// <summary>
  /// A seção <c>Cache</c> sem o filho <c>Distributed</c>.
  /// </summary>
  /// <param name="section">A seção original.</param>
  private sealed class CacheSection(IConfigurationSection section) : IConfigurationSection
  {
    /// <inheritdoc/>
    public string? this[string key]
    {
      get => section[key];
      set => section[key] = value;
    }

    /// <inheritdoc/>
    public string Key => section.Key;

    /// <inheritdoc/>
    public string Path => section.Path;

    /// <inheritdoc/>
    public string? Value
    {
      get => section.Value;
      set => section.Value = value;
    }

    /// <inheritdoc/>
    public IEnumerable<IConfigurationSection> GetChildren() =>
      section.GetChildren().Where(child => !string.Equals(child.Key, CacheOptions.DistributedSection, StringComparison.OrdinalIgnoreCase));

    /// <inheritdoc/>
    public IChangeToken GetReloadToken() => section.GetReloadToken();

    /// <inheritdoc/>
    public IConfigurationSection GetSection(string key) => section.GetSection(key);
  }
}
