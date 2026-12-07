using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Tooark.Caching.Interfaces;
using Tooark.Caching.Internal;
using Tooark.Caching.Options;

namespace Tooark.Caching.Injections;

/// <summary>
/// Classe para adicionar o cache do Tooark ao container de injeção de dependência.
/// </summary>
public static partial class TooarkDependencyInjection
{
  /// <summary>
  /// Adiciona o <see cref="ICacheService"/> e o <see cref="ICacheBloomFilter"/>, com as opções lidas da seção
  /// <c>Cache</c>.
  /// </summary>
  /// <remarks>
  /// <para>
  /// A seção é obrigatória por causa de <c>Cache:DefaultDurationSeconds</c>, que não tem padrão. As opções são lidas
  /// com a configuração estrita e validadas aqui, no registro, para que uma configuração inválida falhe no startup e
  /// não na primeira leitura do cache. A <c>Action</c> é aplicada por cima da seção. Só o primeiro registro vale.
  /// </para>
  /// <para>
  /// O <see cref="ICacheService"/> entra com escopo, porque lê o tenant corrente; o motor e o filtro de Bloom, como
  /// singletons. O isolamento por tenant liga sozinho quando há um <c>ITenantProvider</c> registrado, antes ou depois
  /// deste registro. Para o nível distribuído, chame depois o <c>AddTooarkCacheDistributed</c>, do
  /// <c>Tooark.Caching.Distributed</c>.
  /// </para>
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções.</param>
  /// <returns>A coleção de serviços com o cache adicionado.</returns>
  /// <exception cref="ArgumentNullException">Quando a coleção de serviços ou a configuração é nula.</exception>
  /// <exception cref="Tooark.Exceptions.InternalServerErrorException">Quando as opções são inválidas.</exception>
  public static IServiceCollection AddTooarkCache(
    this IServiceCollection services,
    IConfiguration configuration,
    Action<CacheOptions>? configure = null
  )
  {
    ArgumentNullException.ThrowIfNull(services);
    ArgumentNullException.ThrowIfNull(configuration);

    return AddCache(services, configuration, configure);
  }

  /// <summary>
  /// Adiciona o <see cref="ICacheService"/> e o <see cref="ICacheBloomFilter"/>, sem ler a configuração da aplicação.
  /// </summary>
  /// <remarks>
  /// Faz o mesmo que a sobrecarga com a configuração; a <c>Action</c> precisa informar
  /// <see cref="CacheOptions.DefaultDurationSeconds"/>.
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configure">Ação para configurar as opções.</param>
  /// <returns>A coleção de serviços com o cache adicionado.</returns>
  /// <exception cref="ArgumentNullException">Quando a coleção de serviços ou a ação é nula.</exception>
  /// <exception cref="Tooark.Exceptions.InternalServerErrorException">Quando as opções são inválidas.</exception>
  public static IServiceCollection AddTooarkCache(this IServiceCollection services, Action<CacheOptions> configure)
  {
    ArgumentNullException.ThrowIfNull(services);
    ArgumentNullException.ThrowIfNull(configure);

    return AddCache(services, null, configure);
  }

  /// <summary>
  /// Valida as opções e registra os serviços.
  /// </summary>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">A configuração da aplicação, quando houver.</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções.</param>
  /// <returns>A coleção de serviços com o cache adicionado.</returns>
  private static IServiceCollection AddCache(IServiceCollection services, IConfiguration? configuration, Action<CacheOptions>? configure)
  {
    // Carrega da configuração, sem a subseção do nível distribuído, e aplica os overrides programáticos por cima
    void Apply(CacheOptions options)
    {
      if (configuration is not null)
      {
        StrictConfiguration.Bind(new CacheConfigurationView(configuration), CacheOptions.Section, options);
      }

      configure?.Invoke(options);
    }

    // Valida no startup, e não na primeira leitura
    var options = new CacheOptions();
    Apply(options);
    options.Validate();

    // Um segundo registro não troca as opções nem cria outro motor
    if (services.Any(descriptor => descriptor.ServiceType == typeof(ICacheService)))
    {
      return services;
    }

    services.AddOptions<CacheOptions>().Configure(Apply);

    services.TryAddSingleton<CacheEngine>();

    // O filtro só ocupa memória quando é usado pela primeira vez
    services.TryAddSingleton<ICacheBloomFilter>(provider =>
    {
      var bloom = provider.GetRequiredService<IOptions<CacheOptions>>().Value.Bloom;

      return bloom.Enabled ? new BloomFilter(bloom.ExpectedItems, bloom.FalsePositiveRate) : DisabledBloomFilter.Instance;
    });

    services.TryAddScoped<ICacheService, CacheService>();

    return services;
  }
}
