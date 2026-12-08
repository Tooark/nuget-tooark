using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Tooark.Exceptions;
using Tooark.Securities.Interfaces;
using Tooark.Securities.Options;

namespace Tooark.Securities.Injections;

/// <summary>
/// Classe para adicionar o serviço de hash de senha ao container de injeção de dependência.
/// </summary>
public static partial class TooarkDependencyInjection
{
  /// <summary>
  /// Adiciona o serviço de hash de senha (PBKDF2-HMAC-SHA256) ao container de injeção de dependência.
  /// </summary>
  /// <remarks>
  /// <para>
  /// A seção <c>PasswordHash</c> é opcional: sem ela, e sem <paramref name="configure"/>, valem os padrões
  /// (600.000 iterações, salt de 16 bytes, hash de 32 bytes). A seção é lida aqui, no registro, com a configuração
  /// estrita: uma chave desconhecida falha já na chamada. Os mínimos são conferidos no início da aplicação
  /// (<c>ValidateOnStart</c>), com as opções finais: a seção, a ação e qualquer
  /// <c>services.Configure&lt;PasswordHashOptions&gt;</c> ou <c>PostConfigure</c> da aplicação. Um valor abaixo do
  /// mínimo seguro impede o host de subir, e não espera o primeiro login; sem host, a falha chega na primeira injeção
  /// do serviço.
  /// </para>
  /// <para>
  /// Cada chamada soma a sua leitura às opções, na ordem do registro; o serviço entra uma vez só.
  /// </para>
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration), opcional.</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções.</param>
  /// <returns>A coleção de serviços com o serviço de hash de senha adicionado.</returns>
  /// <exception cref="InternalServerErrorException">Quando a seção traz uma chave desconhecida, com a configuração estrita ligada.</exception>
  public static IServiceCollection AddTooarkPasswordHash(
    this IServiceCollection services,
    IConfiguration? configuration = null,
    Action<PasswordHashOptions>? configure = null
  )
  {
    // Carrega da configuração e aplica os overrides programáticos por cima
    void Apply(PasswordHashOptions options)
    {
      if (configuration is not null)
      {
        StrictConfiguration.Bind(configuration, PasswordHashOptions.Section, options);
      }

      configure?.Invoke(options);
    }

    // Confere a seção no registro: uma chave desconhecida falha aqui. Os mínimos dependem das opções finais, que um
    // Configure à parte ainda completa, e são conferidos no início da aplicação
    Apply(new PasswordHashOptions());

    // Registra as opções, a conferência delas no início da aplicação e o serviço
    services.Configure<PasswordHashOptions>(Apply);
    OptionsOnStart.Validate<PasswordHashOptions>(services, options => options.Validate());
    services.TryAddSingleton<IPasswordHashService, PasswordHashService>();

    return services;
  }
}
