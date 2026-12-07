using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Tooark.Securities.Internal;
using Tooark.Securities.Options;

namespace Tooark.Securities.Injections;

/// <summary>
/// Classe para adicionar os serviços de injeção de dependência de Securities.
/// </summary>
public static partial class TooarkDependencyInjection
{
  /// <summary>
  /// Adiciona os serviços de Securities ao container de injeção de dependência, permitindo configuração de options.
  /// </summary>
  /// <remarks>
  /// O serviço de hash de senha é registrado sempre, porque tem padrão seguro e não exige seção; a seção
  /// <c>PasswordHash</c> é lida quando existe. Os demais serviços dependem da própria seção existir. Cada seção é
  /// conferida aqui, no registro; as chaves do JWT e da criptografia, no início da aplicação, com as opções finais,
  /// para que a aplicação possa informá-las num <c>services.Configure</c> ou <c>PostConfigure</c> à parte (veja
  /// <c>AddTooarkJwtToken</c> e <c>AddTooarkCryptography</c>).
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <returns>A coleção de serviços com os serviços de Securities adicionados.</returns>
  /// <exception cref="Tooark.Exceptions.InternalServerErrorException">Quando as opções de uma seção existente são inválidas.</exception>
  public static IServiceCollection AddTooarkSecurities(this IServiceCollection services, IConfiguration configuration)
  {
    // Verifica se a seção de configuração do JWT existe antes de registrar os serviços relacionados
    if (configuration.GetSection(JwtOptions.Section).Exists())
    {
      AddTooarkJwtToken(services, configuration);
    }

    // Verifica se a seção de configuração de Criptografia existe antes de registrar os serviços relacionados
    if (configuration.GetSection(CryptographyOptions.Section).Exists())
    {
      AddTooarkCryptography(services, configuration);
    }

    // Verifica se a seção do Data Protection existe; uma chamada explícita a AddTooarkDataProtection tem prioridade
    if (configuration.GetSection(KeyRingOptions.Section).Exists() && !IsDataProtectionRegistered(services))
    {
      AddTooarkDataProtection(services, configuration);
    }

    // O hash de senha não exige configuração: registra sempre, lendo a seção quando ela existe
    AddTooarkPasswordHash(services, configuration);

    return services;
  }

  /// <summary>
  /// Registra as opções lidas de uma seção e acrescenta a ação do chamador.
  /// </summary>
  /// <remarks>
  /// A leitura da seção é registrada uma única vez por seção e configuração: o binder acrescenta itens em arrays,
  /// e ler a mesma seção duas vezes nas mesmas opções repetiria os valores. As ações de cada chamada rodam depois,
  /// na ordem das chamadas. A troca da configuração em tempo de execução continua chegando ao
  /// <see cref="IOptionsMonitor{TOptions}"/>, como no <c>services.Configure&lt;T&gt;(section)</c>.
  /// </remarks>
  /// <typeparam name="TOptions">Tipo das opções.</typeparam>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <param name="section">Caminho da seção.</param>
  /// <param name="configure">Ação opcional de configuração programática.</param>
  private static void AddSectionOptions<TOptions>(
    IServiceCollection services,
    IConfiguration configuration,
    string section,
    Action<TOptions>? configure
  ) where TOptions : class
  {
    // A mesma seção da mesma configuração já registrada por outro método deste pacote
    var registered = services.Any(descriptor =>
      descriptor.ServiceType == typeof(IConfigureOptions<TOptions>)
      && !descriptor.IsKeyedService
      && descriptor.ImplementationInstance is SectionConfigureOptions<TOptions> existing
      && ReferenceEquals(existing.Configuration, configuration)
      && string.Equals(existing.Section, section, StringComparison.Ordinal));

    if (!registered)
    {
      services.AddOptions();
      services.AddSingleton<IConfigureOptions<TOptions>>(new SectionConfigureOptions<TOptions>(configuration, section));
      services.AddSingleton<IOptionsChangeTokenSource<TOptions>>(
        new ConfigurationChangeTokenSource<TOptions>(Microsoft.Extensions.Options.Options.DefaultName, configuration.GetSection(section)));
    }

    if (configure is not null)
    {
      services.Configure(configure);
    }
  }
}
