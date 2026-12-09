using Amazon.SecretsManager;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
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
  /// <para>
  /// A seção é lida aqui, no registro, com a configuração estrita: uma chave desconhecida falha já na chamada. Os
  /// valores e o perfil são conferidos no início da aplicação (<c>ValidateOnStart</c>), com as opções finais: a seção,
  /// a ação e qualquer <c>services.Configure&lt;AwsSecretsOptions&gt;</c> ou <c>PostConfigure</c> da aplicação. Um
  /// valor inválido ou um perfil que não existe impedem o host de subir; sem host, a falha chega na primeira injeção do
  /// serviço.
  /// </para>
  /// <para>
  /// O cliente é montado a partir das opções finais e registrado como <see cref="IAmazonSecretsManager"/>. Se a
  /// aplicação já registrou um, o dela é usado. Para carregar segredos e parâmetros na configuração, use o
  /// <c>AddTooarkSecretsAws</c> do <c>IConfigurationBuilder</c>.
  /// Só o primeiro registro vale: uma segunda chamada confere a própria seção e não troca as opções nem o cliente.
  /// </para>
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções.</param>
  /// <returns>A coleção de serviços com o serviço de segredos adicionado.</returns>
  /// <exception cref="ArgumentNullException">Quando a coleção de serviços ou a configuração é nula.</exception>
  /// <exception cref="Tooark.Exceptions.InternalServerErrorException">Quando a seção traz uma chave desconhecida, com a configuração estrita ligada.</exception>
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

    // Confere a seção no registro: uma chave desconhecida falha aqui. Os valores dependem das opções finais, que um
    // Configure à parte ainda completa, e são conferidos no início da aplicação
    Apply(new AwsSecretsOptions());

    // Um segundo registro empilharia outro Configure e misturaria as opções das duas chamadas: a seção dele foi
    // conferida acima, e só o primeiro registro vale. O marcador é do método, e não do serviço, para que um serviço ou
    // um cliente que a aplicação registrou antes continue valendo com as opções registradas aqui
    if (services.Any(descriptor => descriptor.ServiceType == typeof(SecretsAwsRegistration)))
    {
      return services;
    }

    services.AddSingleton<SecretsAwsRegistration>();

    services.AddOptions<AwsSecretsOptions>().Configure(Apply);

    // Confere as opções finais no início da aplicação, e não na primeira leitura. O perfil é lido ali também: um nome
    // errado impede o host de subir
    OptionsOnStart.Validate<AwsSecretsOptions>(services, options =>
    {
      options.Validate();
      AwsSdkSupport.ResolveProfile(options.Profile, ProfileErrorPrefix);
    });

    // O cliente é thread-safe e caro de criar: uma instância atende a aplicação. Ele sai das opções finais, e não das
    // conferidas no registro: a região, o endereço e o perfil informados num Configure à parte chegam ao cliente
    services.TryAddSingleton<IAmazonSecretsManager>(provider =>
    {
      var options = provider.GetRequiredService<IOptions<AwsSecretsOptions>>().Value;

      return AwsClients.CreateSecretsManager(options, AwsSdkSupport.ResolveProfile(options.Profile, ProfileErrorPrefix));
    });
    services.TryAddSingleton<ISecretService, AwsSecretService>();

    return services;
  }

  /// <summary>
  /// Prefixo das chaves de mensagem do perfil da AWS.
  /// </summary>
  private const string ProfileErrorPrefix = "Options.Secrets.Aws";

  /// <summary>
  /// Marca que o registro do provedor já foi feito no container.
  /// </summary>
  private sealed class SecretsAwsRegistration;
}
