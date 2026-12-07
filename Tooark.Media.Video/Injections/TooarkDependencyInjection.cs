using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Tooark.Media.Video.Interfaces;
using Tooark.Media.Video.Internal;
using Tooark.Media.Video.Options;

namespace Tooark.Media.Video.Injections;

/// <summary>
/// Classe para adicionar o processamento de vídeos do Tooark ao container de injeção de dependência.
/// </summary>
public static partial class TooarkDependencyInjection
{
  /// <summary>
  /// Adiciona o <see cref="IVideoProcessor"/>, com as opções lidas da seção <c>Media:Video</c>.
  /// </summary>
  /// <remarks>
  /// <para>
  /// As opções são lidas com a configuração estrita e validadas aqui, no registro, para que uma configuração inválida
  /// falhe no startup e não no primeiro processamento. A <c>Action</c> é aplicada por cima da seção. Só o primeiro
  /// registro troca as opções do serviço.
  /// </para>
  /// <para>
  /// O registro não executa o FFmpeg. Com o <see cref="MediaVideoOptions.CheckOnStartup"/> ligado (o padrão), registra
  /// um serviço hospedado que chama o <see cref="IVideoProcessor.EnsureAvailableAsync"/> quando o host sobe: sem o
  /// FFmpeg completo, a aplicação não sobe. Sem host genérico, ou com a opção desligada, a conferência fica para o
  /// primeiro uso.
  /// </para>
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções.</param>
  /// <returns>A coleção de serviços com o processamento de vídeos adicionado.</returns>
  /// <exception cref="ArgumentNullException">Quando a coleção de serviços ou a configuração é nula.</exception>
  /// <exception cref="Tooark.Exceptions.InternalServerErrorException">Quando as opções são inválidas.</exception>
  public static IServiceCollection AddTooarkMediaVideo(
    this IServiceCollection services,
    IConfiguration configuration,
    Action<MediaVideoOptions>? configure = null
  )
  {
    ArgumentNullException.ThrowIfNull(services);
    ArgumentNullException.ThrowIfNull(configuration);

    return AddMediaVideo(services, configuration, configure);
  }

  /// <summary>
  /// Adiciona o <see cref="IVideoProcessor"/>, sem ler a configuração da aplicação.
  /// </summary>
  /// <remarks>
  /// Faz o mesmo que a sobrecarga com a configuração, com as opções padrão e a <c>Action</c> por cima delas.
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções.</param>
  /// <returns>A coleção de serviços com o processamento de vídeos adicionado.</returns>
  /// <exception cref="ArgumentNullException">Quando a coleção de serviços é nula.</exception>
  /// <exception cref="Tooark.Exceptions.InternalServerErrorException">Quando as opções são inválidas.</exception>
  public static IServiceCollection AddTooarkMediaVideo(this IServiceCollection services, Action<MediaVideoOptions>? configure = null)
  {
    ArgumentNullException.ThrowIfNull(services);

    return AddMediaVideo(services, null, configure);
  }

  /// <summary>
  /// Valida as opções e registra o serviço.
  /// </summary>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">A configuração da aplicação, quando houver.</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções.</param>
  /// <returns>A coleção de serviços com o processamento de vídeos adicionado.</returns>
  private static IServiceCollection AddMediaVideo(IServiceCollection services, IConfiguration? configuration, Action<MediaVideoOptions>? configure)
  {
    // Carrega da configuração e aplica os overrides programáticos por cima
    void Apply(MediaVideoOptions options)
    {
      if (configuration is not null)
      {
        StrictConfiguration.Bind(configuration, MediaVideoOptions.Section, options);
      }

      configure?.Invoke(options);
    }

    // Valida no startup, e não no primeiro processamento
    var options = new MediaVideoOptions();
    Apply(options);
    options.Validate();

    // Um segundo registro não troca as opções do serviço
    if (services.Any(descriptor => descriptor.ServiceType == typeof(IVideoProcessor)))
    {
      return services;
    }

    services.AddOptions<MediaVideoOptions>().Configure(Apply);
    services.TryAddSingleton<IVideoProcessor, VideoProcessor>();

    // A conferência no startup, com a decisão do primeiro registro, como as opções
    if (options.CheckOnStartup)
    {
      services.AddHostedService<VideoStartupCheck>();
    }

    return services;
  }
}
