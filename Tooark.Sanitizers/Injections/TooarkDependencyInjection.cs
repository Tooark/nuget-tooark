using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Tooark.Sanitizers.Interfaces;
using Tooark.Sanitizers.Options;

namespace Tooark.Sanitizers.Injections;

/// <summary>
/// Classe para adicionar os sanitizadores ao container de injeção de dependência.
/// </summary>
public static partial class TooarkDependencyInjection
{
  /// <summary>
  /// Adiciona os sanitizadores de HTML, URL e do <c>@tooark/wysiwyg</c>, com as opções lidas da seção
  /// <c>Sanitizers</c>.
  /// </summary>
  /// <remarks>
  /// <para>
  /// A seção é opcional: sem ela, os sanitizadores usam os padrões seguros. Ela é lida aqui, no registro, com a
  /// configuração estrita: uma chave desconhecida falha já na chamada. As opções são conferidas no início da aplicação
  /// (<c>ValidateOnStart</c>), com as opções finais: a seção, a ação e qualquer
  /// <c>services.Configure&lt;SanitizerOptions&gt;</c> ou <c>PostConfigure</c> da aplicação. Uma configuração que libera
  /// algo inseguro impede o host de subir, e não espera a primeira requisição; sem host, a falha chega na primeira
  /// injeção do sanitizador de HTML ou de URL.
  /// </para>
  /// <para>
  /// Cada chamada soma a sua leitura às opções, na ordem do registro; os sanitizadores entram uma vez só.
  /// </para>
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções.</param>
  /// <returns>A coleção de serviços com os sanitizadores adicionados.</returns>
  /// <exception cref="Tooark.Exceptions.InternalServerErrorException">Quando a seção traz uma chave desconhecida, com a configuração estrita ligada.</exception>
  public static IServiceCollection AddTooarkSanitizers(
    this IServiceCollection services,
    IConfiguration configuration,
    Action<SanitizerOptions>? configure = null
  ) => AddSanitizers(services, configuration, configure);

  /// <summary>
  /// Adiciona os sanitizadores de HTML, URL e do <c>@tooark/wysiwyg</c>, sem ler a configuração da aplicação.
  /// </summary>
  /// <remarks>
  /// Faz o mesmo que a sobrecarga com a configuração: as opções finais são conferidas no início da aplicação.
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções.</param>
  /// <returns>A coleção de serviços com os sanitizadores adicionados.</returns>
  public static IServiceCollection AddTooarkSanitizers(this IServiceCollection services, Action<SanitizerOptions>? configure = null) =>
    AddSanitizers(services, null, configure);

  /// <summary>
  /// Confere a seção e registra as opções, a conferência delas no início da aplicação e os sanitizadores.
  /// </summary>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">A configuração da aplicação, quando houver.</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções.</param>
  /// <returns>A coleção de serviços com os sanitizadores adicionados.</returns>
  private static IServiceCollection AddSanitizers(
    IServiceCollection services,
    IConfiguration? configuration,
    Action<SanitizerOptions>? configure
  )
  {
    // Carrega da configuração e aplica os overrides programáticos por cima
    void Apply(SanitizerOptions options)
    {
      if (configuration is not null)
      {
        StrictConfiguration.Bind(configuration, SanitizerOptions.Section, options);
      }

      configure?.Invoke(options);
    }

    // Confere a seção no registro: uma chave desconhecida falha aqui. Os valores dependem das opções finais, que um
    // Configure à parte ainda completa, e são conferidos no início da aplicação
    Apply(new SanitizerOptions());

    // Registra as opções pelo sistema de options, com a mesma leitura da seção
    services.AddOptions<SanitizerOptions>().Configure(Apply);

    // Confere as opções finais no início da aplicação, e não no primeiro uso do sanitizador
    OptionsOnStart.Validate<SanitizerOptions>(services, options => options.Validate());

    // Os sanitizadores não guardam estado por chamada, então uma instância atende a aplicação
    services.TryAddSingleton<IHtmlSanitizerService, HtmlSanitizerService>();
    services.TryAddSingleton<IUrlSanitizerService, UrlSanitizerService>();
    services.TryAddSingleton<IWysiwygSanitizerService, WysiwygSanitizerService>();

    return services;
  }
}
