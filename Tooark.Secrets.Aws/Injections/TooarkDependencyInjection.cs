using Amazon.SecretsManager;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Tooark.Secrets.Aws.Internal;
using Tooark.Secrets.Aws.Options;
using Tooark.Secrets.Interfaces;
using Tooark.Secrets.Options;

namespace Tooark.Secrets.Aws.Injections;

/// <summary>
/// Classe para adicionar os segredos da AWS ao container de injeção de dependência.
/// </summary>
public static partial class TooarkDependencyInjection
{
  /// <summary>
  /// Adiciona o <see cref="ISecretService"/> sobre o AWS Secrets Manager, com as opções lidas da seção
  /// <c>Secrets</c>.
  /// </summary>
  /// <remarks>
  /// O cliente é montado a partir das opções e registrado como <see cref="IAmazonSecretsManager"/>. Se a aplicação já
  /// registrou um, o dela é usado. Para carregar segredos e parâmetros na configuração, use o
  /// <c>AddTooarkSecretsAws</c> do <c>IConfigurationBuilder</c>.
  /// Só o primeiro registro vale: uma segunda chamada confere as próprias opções e o perfil e não troca as opções nem o
  /// cliente.
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções.</param>
  /// <returns>A coleção de serviços com o serviço de segredos adicionado.</returns>
  /// <exception cref="ArgumentNullException">Quando a coleção de serviços ou a configuração é nula.</exception>
  /// <exception cref="Tooark.Exceptions.InternalServerErrorException">
  /// Quando as opções são inválidas, ou quando o perfil de <c>Profile</c> não existe ou não forma uma credencial.
  /// </exception>
  public static IServiceCollection AddTooarkSecretsAws(
    this IServiceCollection services,
    IConfiguration configuration,
    Action<AwsSecretsOptions>? configure = null
  )
  {
    ArgumentNullException.ThrowIfNull(services);
    ArgumentNullException.ThrowIfNull(configuration);

    // Carrega da configuração e aplica os overrides programáticos por cima
    void Apply(AwsSecretsOptions options)
    {
      StrictConfiguration.Bind(configuration, SecretsOptions.Section, options);
      configure?.Invoke(options);
    }

    // Valida no startup, e não na primeira leitura
    var options = new AwsSecretsOptions();
    Apply(options);
    options.Validate();

    // O perfil é lido no startup: um nome errado falha aqui, e não na primeira leitura
    var profile = AwsSdkSupport.ResolveProfile(options.Profile, "Options.Secrets.Aws");

    // Um segundo registro empilharia outro Configure e misturaria as opções das duas chamadas: a configuração dele foi
    // conferida acima, e só o primeiro registro vale. O marcador é do método, e não do serviço, para que um serviço ou
    // um cliente que a aplicação registrou antes continue valendo com as opções registradas aqui
    if (services.Any(descriptor => descriptor.ServiceType == typeof(SecretsAwsRegistration)))
    {
      return services;
    }

    services.AddSingleton<SecretsAwsRegistration>();

    services.AddOptions<AwsSecretsOptions>().Configure(Apply);

    // O cliente é thread-safe e caro de criar: uma instância atende a aplicação
    services.TryAddSingleton<IAmazonSecretsManager>(_ => AwsClients.CreateSecretsManager(options, profile));
    services.TryAddSingleton<ISecretService, AwsSecretService>();

    return services;
  }

  /// <summary>
  /// Marca que o registro do provedor já foi feito no container.
  /// </summary>
  private sealed class SecretsAwsRegistration;
}
