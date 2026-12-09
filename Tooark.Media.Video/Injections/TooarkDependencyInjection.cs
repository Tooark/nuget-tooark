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
  /// A seção é lida aqui, no registro, com a configuração estrita: uma chave desconhecida falha já na chamada. A
  /// <c>Action</c> é aplicada por cima da seção. Os valores são conferidos no início da aplicação
  /// (<c>ValidateOnStart</c>), com as opções finais: a seção, a ação e qualquer
  /// <c>services.Configure&lt;MediaVideoOptions&gt;</c> ou <c>PostConfigure</c> da aplicação. Um valor inválido impede
  /// o host de subir, e não espera o primeiro processamento; sem host, a falha chega na primeira injeção do serviço. Só
  /// o primeiro registro troca as opções do serviço: uma segunda chamada confere a própria seção e não troca nada.
  /// </para>
  /// <para>
  /// O registro não executa o FFmpeg. Ele registra um serviço hospedado que, com o
  /// <see cref="MediaVideoOptions.CheckOnStartup"/> ligado nas opções finais (o padrão), chama o
  /// <see cref="IVideoProcessor.EnsureAvailableAsync"/> quando o host sobe: sem o FFmpeg completo, a aplicação não sobe.
  /// Sem host genérico, ou com a opção desligada, a conferência fica para o primeiro uso.
  /// </para>
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções.</param>
  /// <returns>A coleção de serviços com o processamento de vídeos adicionado.</returns>
  /// <exception cref="ArgumentNullException">Quando a coleção de serviços ou a configuração é nula.</exception>
  /// <exception cref="Tooark.Exceptions.InternalServerErrorException">Quando a seção traz uma chave desconhecida, com a configuração estrita ligada.</exception>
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
  public static IServiceCollection AddTooarkMediaVideo(this IServiceCollection services, Action<MediaVideoOptions>? configure = null)
  {
    ArgumentNullException.ThrowIfNull(services);

    return AddMediaVideo(services, null, configure);
  }

  /// <summary>
  /// Confere a seção e registra as opções, a conferência delas, o serviço e a conferência do FFmpeg no startup.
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

    // Confere a seção no registro: uma chave desconhecida falha aqui. Os valores dependem das opções finais, que um
    // Configure à parte ainda completa, e são conferidos no início da aplicação
    Apply(new MediaVideoOptions());

    // Um segundo registro não troca as opções do serviço
    if (services.Any(descriptor => descriptor.ServiceType == typeof(IVideoProcessor)))
    {
      return services;
    }

    services.AddOptions<MediaVideoOptions>().Configure(Apply);

    // Confere as opções finais no início da aplicação, sem executar o FFmpeg
    OptionsOnStart.Validate<MediaVideoOptions>(services, options => options.Validate());

    services.TryAddSingleton<IVideoProcessor, VideoProcessor>();

    // A conferência do FFmpeg no startup lê o CheckOnStartup das opções finais: um Configure à parte também a liga ou
    // desliga
    services.AddHostedService<VideoStartupCheck>();

    return services;
  }
}
