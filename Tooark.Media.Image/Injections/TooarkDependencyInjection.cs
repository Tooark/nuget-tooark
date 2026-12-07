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
  /// As opções são lidas com a configuração estrita e validadas aqui, no registro, para que uma configuração inválida
  /// falhe no startup e não no primeiro processamento. A <c>Action</c> é aplicada por cima da seção. Só o primeiro
  /// registro troca as opções do serviço.
  /// </para>
  /// <para>
  /// O registro também prepara o ImageMagick do processo: aplica a política de segurança do pacote, confere que ela está
  /// valendo e aplica os limites de memória e de tempo. A política vale para todo uso do Magick.NET no processo, e o
  /// ImageMagick só a lê na primeira operação: registre o pacote antes de qualquer outro uso do Magick.NET, ou o
  /// registro falha com <c>Media.Image.PolicyNotApplied</c>.
  /// </para>
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções.</param>
  /// <returns>A coleção de serviços com o processamento de imagens adicionado.</returns>
  /// <exception cref="ArgumentNullException">Quando a coleção de serviços ou a configuração é nula.</exception>
  /// <exception cref="Tooark.Exceptions.InternalServerErrorException">Quando as opções são inválidas, o Magick.NET não carrega ou a política não está valendo.</exception>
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
  /// <exception cref="Tooark.Exceptions.InternalServerErrorException">Quando as opções são inválidas, o Magick.NET não carrega ou a política não está valendo.</exception>
  public static IServiceCollection AddTooarkMediaImage(this IServiceCollection services, Action<MediaImageOptions>? configure = null)
  {
    ArgumentNullException.ThrowIfNull(services);

    return AddMediaImage(services, null, configure);
  }

  /// <summary>
  /// Valida as opções, prepara o ImageMagick e registra o serviço.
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

    // Valida no startup, e não no primeiro processamento
    var options = new MediaImageOptions();
    Apply(options);
    options.Validate();

    // A política precisa valer antes de qualquer imagem do processo
    MagickEnvironment.Apply(options);

    // Um segundo registro não troca as opções do serviço
    if (services.Any(descriptor => descriptor.ServiceType == typeof(IImageProcessor)))
    {
      return services;
    }

    services.AddOptions<MediaImageOptions>().Configure(Apply);
    services.TryAddSingleton<IImageProcessor, ImageProcessor>();

    return services;
  }
}
