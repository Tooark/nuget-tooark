using Google.Cloud.SecretManager.V1;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Tooark.Secrets.Gcp.Internal;
using Tooark.Secrets.Gcp.Options;
using Tooark.Secrets.Interfaces;
using Tooark.Secrets.Options;

namespace Tooark.Secrets.Gcp.Injections;

/// <summary>
/// Classe para adicionar os segredos do Google Cloud ao container de injeção de dependência.
/// </summary>
public static partial class TooarkDependencyInjection
{
  /// <summary>
  /// Adiciona o <see cref="ISecretService"/> sobre o Google Cloud Secret Manager, com as opções lidas da seção
  /// <c>Secrets</c>.
  /// </summary>
  /// <remarks>
  /// <para>
  /// A seção é lida aqui, no registro, com a configuração estrita: uma chave desconhecida falha já na chamada. Os
  /// valores são conferidos no início da aplicação (<c>ValidateOnStart</c>), com as opções finais: a seção, a ação e
  /// qualquer <c>services.Configure&lt;GcpSecretsOptions&gt;</c> ou <c>PostConfigure</c> da aplicação. Sem o projeto,
  /// ou com um valor inválido, o host não sobe; sem host, a falha chega na primeira injeção do serviço.
  /// </para>
  /// <para>
  /// O cliente do Secret Manager é criado no primeiro uso, com o Application Default Credentials. Se a aplicação já
  /// registrou um <see cref="SecretManagerServiceClient"/>, o dela é usado. Para carregar segredos e parâmetros na
  /// configuração, use o <c>AddTooarkSecretsGcp</c> do <c>IConfigurationBuilder</c>.
  /// Só o primeiro registro vale: uma segunda chamada confere a própria seção e não troca as opções nem o serviço.
  /// </para>
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções.</param>
  /// <returns>A coleção de serviços com o serviço de segredos adicionado.</returns>
  /// <exception cref="ArgumentNullException">Quando a coleção de serviços ou a configuração é nula.</exception>
  /// <exception cref="Tooark.Exceptions.InternalServerErrorException">Quando a seção traz uma chave desconhecida, com a configuração estrita ligada.</exception>
  public static IServiceCollection AddTooarkSecretsGcp(
    this IServiceCollection services,
    IConfiguration configuration,
    Action<GcpSecretsOptions>? configure = null
  )
  {
    ArgumentNullException.ThrowIfNull(services);
    ArgumentNullException.ThrowIfNull(configuration);

    // Carrega da configuração e aplica os overrides programáticos por cima
    void Apply(GcpSecretsOptions options)
    {
      StrictConfiguration.Bind(configuration, SecretsOptions.Section, options);
      configure?.Invoke(options);
    }

    // Confere a seção no registro: uma chave desconhecida falha aqui. Os valores dependem das opções finais, que um
    // Configure à parte ainda completa, e são conferidos no início da aplicação
    Apply(new GcpSecretsOptions());

    // Um segundo registro empilharia outro Configure e misturaria as opções das duas chamadas: a seção dele foi
    // conferida acima, e só o primeiro registro vale. O marcador é do método, e não do serviço, para que um serviço ou
    // um cliente que a aplicação registrou antes continue valendo com as opções registradas aqui
    if (services.Any(descriptor => descriptor.ServiceType == typeof(SecretsGcpRegistration)))
    {
      return services;
    }

    services.AddSingleton<SecretsGcpRegistration>();

    services.AddOptions<GcpSecretsOptions>().Configure(Apply);

    // Confere as opções finais no início da aplicação, e não na primeira leitura
    OptionsOnStart.Validate<GcpSecretsOptions>(services, options => options.Validate());

    // Um cliente registrado pela aplicação vale; sem ele, o cliente é criado no primeiro uso
    services.TryAddSingleton<ISecretService>(provider => new GcpSecretService(
      new GcpSecretsClient(provider.GetService<SecretManagerServiceClient>()),
      provider.GetRequiredService<IOptions<GcpSecretsOptions>>(),
      provider.GetService<TimeProvider>()
    ));

    return services;
  }

  /// <summary>
  /// Marca que o registro do provedor já foi feito no container.
  /// </summary>
  private sealed class SecretsGcpRegistration;
}
