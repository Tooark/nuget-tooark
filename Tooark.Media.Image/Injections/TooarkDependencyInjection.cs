using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Tooark.Media.Image.Interfaces;
using Tooark.Media.Image.Internal;
using Tooark.Media.Image.Options;

namespace Tooark.Media.Image.Injections;

/// <summary>
/// Classe para adicionar o processamento de imagens do Tooark ao container de injeção de dependência.
/// </summary>
public static partial class TooarkDependencyInjection
{
  /// <summary>
  /// Adiciona o <see cref="IImageProcessor"/>, com as opções lidas da seção <c>Media:Image</c>.
  /// </summary>
  /// <remarks>
  /// <para>
  /// A seção é lida aqui, no registro, com a configuração estrita: uma chave desconhecida falha já na chamada. A
  /// <c>Action</c> é aplicada por cima da seção. Os valores são conferidos no início da aplicação
  /// (<c>ValidateOnStart</c>), com as opções finais: a seção, a ação e qualquer
  /// <c>services.Configure&lt;MediaImageOptions&gt;</c> ou <c>PostConfigure</c> da aplicação. Um valor inválido impede
  /// o host de subir, e não espera o primeiro processamento; sem host, a falha chega na primeira injeção do serviço. Só
  /// o primeiro registro troca as opções do serviço: uma segunda chamada confere a própria seção e não troca nada.
  /// </para>
  /// <para>
  /// O registro também prepara o ImageMagick do processo: aplica a política de segurança do pacote e confere que ela
  /// está valendo. A política vale para todo uso do Magick.NET no processo, e o ImageMagick só a lê na primeira
  /// operação: registre o pacote antes de qualquer outro uso do Magick.NET, ou o registro falha com
  /// <c>Media.Image.PolicyNotApplied</c>. Os limites de memória e de tempo saem das opções finais e são aplicados no
  /// início da aplicação, junto com a conferência, e de novo na criação do serviço.
  /// </para>
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções.</param>
  /// <returns>A coleção de serviços com o processamento de imagens adicionado.</returns>
  /// <exception cref="ArgumentNullException">Quando a coleção de serviços ou a configuração é nula.</exception>
  /// <exception cref="Tooark.Exceptions.InternalServerErrorException">Quando a seção traz uma chave desconhecida, o Magick.NET não carrega ou a política não está valendo.</exception>
  public static IServiceCollection AddTooarkMediaImage(
    this IServiceCollection services,
    IConfiguration configuration,
    Action<MediaImageOptions>? configure = null
  )
  {
    ArgumentNullException.ThrowIfNull(services);
    ArgumentNullException.ThrowIfNull(configuration);

    return AddMediaImage(services, configuration, configure);
  }

  /// <summary>
  /// Adiciona o <see cref="IImageProcessor"/>, sem ler a configuração da aplicação.
  /// </summary>
  /// <remarks>
  /// Faz o mesmo que a sobrecarga com a configuração, com as opções padrão e a <c>Action</c> por cima delas.
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções.</param>
  /// <returns>A coleção de serviços com o processamento de imagens adicionado.</returns>
  /// <exception cref="ArgumentNullException">Quando a coleção de serviços é nula.</exception>
  /// <exception cref="Tooark.Exceptions.InternalServerErrorException">Quando o Magick.NET não carrega ou a política não está valendo.</exception>
  public static IServiceCollection AddTooarkMediaImage(this IServiceCollection services, Action<MediaImageOptions>? configure = null)
  {
    ArgumentNullException.ThrowIfNull(services);

    return AddMediaImage(services, null, configure);
  }

  /// <summary>
  /// Confere a seção, prepara a política do ImageMagick e registra as opções, a conferência delas e o serviço.
  /// </summary>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">A configuração da aplicação, quando houver.</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções.</param>
  /// <returns>A coleção de serviços com o processamento de imagens adicionado.</returns>
  private static IServiceCollection AddMediaImage(IServiceCollection services, IConfiguration? configuration, Action<MediaImageOptions>? configure)
  {
    // Carrega da configuração e aplica os overrides programáticos por cima
    void Apply(MediaImageOptions options)
    {
      if (configuration is not null)
      {
        StrictConfiguration.Bind(configuration, MediaImageOptions.Section, options);
      }

      configure?.Invoke(options);
    }

    // Confere a seção no registro: uma chave desconhecida falha aqui. Os valores dependem das opções finais, que um
    // Configure à parte ainda completa, e são conferidos no início da aplicação
    Apply(new MediaImageOptions());

    // A política precisa valer antes de qualquer imagem do processo; os limites vêm das opções finais
    MagickEnvironment.ApplyPolicy();

    // Um segundo registro não troca as opções do serviço
    if (services.Any(descriptor => descriptor.ServiceType == typeof(IImageProcessor)))
    {
      return services;
    }

    services.AddOptions<MediaImageOptions>().Configure(Apply);

    // Confere as opções finais no início da aplicação e aplica os limites delas ao ImageMagick, antes da primeira imagem
    OptionsOnStart.Validate<MediaImageOptions>(services, options =>
    {
      options.Validate();
      MagickEnvironment.Apply(options);
    });

    services.TryAddSingleton<IImageProcessor, ImageProcessor>();

    return services;
  }
}
