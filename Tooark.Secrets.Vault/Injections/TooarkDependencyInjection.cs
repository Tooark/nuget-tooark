using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Tooark.Secrets.Interfaces;
using Tooark.Secrets.Options;
using Tooark.Secrets.Vault.Options;

namespace Tooark.Secrets.Vault.Injections;

/// <summary>
/// Classe para adicionar os segredos do Vault ou do OpenBao ao container de injeção de dependência.
/// </summary>
public static partial class TooarkDependencyInjection
{
  /// <summary>
  /// Adiciona o <see cref="ISecretService"/> sobre o KV v2 do Vault ou do OpenBao, com as opções lidas da seção
  /// <c>Secrets</c> e das variáveis <c>VAULT_*</c> ou <c>BAO_*</c>.
  /// </summary>
  /// <remarks>
  /// <para>
  /// A seção é lida aqui, no registro, com a configuração estrita: uma chave desconhecida falha já na chamada. Os
  /// valores são conferidos no início da aplicação (<c>ValidateOnStart</c>), com as opções finais: a seção, a ação, as
  /// variáveis <c>VAULT_*</c> ou <c>BAO_*</c> e qualquer <c>services.Configure&lt;VaultSecretsOptions&gt;</c> ou
  /// <c>PostConfigure</c> da aplicação, que pode informar o token. Um endereço ou uma credencial ausentes impedem o
  /// host de subir; sem host, a falha chega na primeira injeção do serviço.
  /// </para>
  /// <para>
  /// Para carregar os segredos na configuração, use o <c>AddTooarkSecretsVault</c> do <c>IConfigurationBuilder</c>.
  /// Só o primeiro registro vale: uma segunda chamada confere a própria seção e não troca as opções nem o serviço.
  /// </para>
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções.</param>
  /// <returns>A coleção de serviços com o serviço de segredos adicionado.</returns>
  /// <exception cref="ArgumentNullException">Quando a coleção de serviços ou a configuração é nula.</exception>
  /// <exception cref="Tooark.Exceptions.InternalServerErrorException">Quando a seção traz uma chave desconhecida, com a configuração estrita ligada.</exception>
  public static IServiceCollection AddTooarkSecretsVault(
    this IServiceCollection services,
    IConfiguration configuration,
    Action<VaultSecretsOptions>? configure = null
  )
  {
    ArgumentNullException.ThrowIfNull(services);
    ArgumentNullException.ThrowIfNull(configuration);

    // Carrega da configuração, completa com o ambiente e aplica os overrides programáticos por cima
    void Apply(VaultSecretsOptions options)
    {
      StrictConfiguration.Bind(configuration, SecretsOptions.Section, options);
      configure?.Invoke(options);
      options.ApplyEnvironment(Environment.GetEnvironmentVariable);
    }

    // Confere a seção no registro: uma chave desconhecida falha aqui. Os valores dependem das opções finais, que um
    // Configure à parte ainda completa, como o token lido de outro cofre, e são conferidos no início da aplicação
    Apply(new VaultSecretsOptions());

    // Um segundo registro empilharia outro Configure e misturaria as opções das duas chamadas: a seção dele foi
    // conferida acima, e só o primeiro registro vale. O marcador é do método, e não do serviço, para que um serviço ou
    // um cliente que a aplicação registrou antes continue valendo com as opções registradas aqui
    if (services.Any(descriptor => descriptor.ServiceType == typeof(SecretsVaultRegistration)))
    {
      return services;
    }

    services.AddSingleton<SecretsVaultRegistration>();

    services.AddOptions<VaultSecretsOptions>().Configure(Apply);

    // Confere as opções finais no início da aplicação, e não na primeira leitura
    OptionsOnStart.Validate<VaultSecretsOptions>(services, options => options.Validate());

    // Pela factory, e não pelo tipo: o contêiner escolheria o construtor com handler se a aplicação registrasse um
    // HttpMessageHandler para outro fim
    services.TryAddSingleton<ISecretService>(provider => new VaultSecretService(
      provider.GetRequiredService<IOptions<VaultSecretsOptions>>(),
      provider.GetService<TimeProvider>()
    ));

    return services;
  }

  /// <summary>
  /// Marca que o registro do provedor já foi feito no container.
  /// </summary>
  private sealed class SecretsVaultRegistration;
}
