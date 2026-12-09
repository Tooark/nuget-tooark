using Google.Cloud.Storage.V1;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Tooark.Exceptions;
using Tooark.Storage.Gcp.Internal;
using Tooark.Storage.Gcp.Options;
using Tooark.Storage.Interfaces;
using Tooark.Storage.Options;

namespace Tooark.Storage.Gcp.Injections;

/// <summary>
/// Classe para adicionar o storage no Google Cloud ao container de injeção de dependência.
/// </summary>
public static partial class TooarkDependencyInjection
{
  /// <summary>
  /// Adiciona o <see cref="IStorageService"/> e o <see cref="IDirectUploadService"/> sobre o Google Cloud Storage, com
  /// as opções lidas da seção <c>Storage</c>.
  /// </summary>
  /// <remarks>
  /// <para>
  /// A seção é lida aqui, no registro, com a configuração estrita: uma chave desconhecida falha já na chamada. Os
  /// valores são conferidos no início da aplicação (<c>ValidateOnStart</c>), com as opções finais: a seção, a ação e
  /// qualquer <c>services.Configure&lt;GcpStorageOptions&gt;</c> ou <c>PostConfigure</c> da aplicação, que pode
  /// informar a <see cref="GcpStorageOptions.CredentialsJson"/> lida de um cofre. Um valor inválido impede o host de
  /// subir; sem host, a falha chega na primeira injeção do serviço.
  /// </para>
  /// <para>
  /// O cliente é montado a partir das opções finais e registrado como <see cref="StorageClient"/>. Se a aplicação já
  /// registrou um <see cref="StorageClient"/>, o dela é usado nas operações, e a credencial das opções vale só para
  /// assinar URLs e formulários. A credencial é carregada no primeiro uso, e a carga que falha não fica guardada: o uso
  /// seguinte tenta de novo. Os dois serviços usam o mesmo cliente, o mesmo assinador e as mesmas opções.
  /// Só o primeiro registro vale: uma segunda chamada confere a própria seção e não troca as opções, a credencial nem
  /// o cliente.
  /// </para>
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções.</param>
  /// <returns>A coleção de serviços com o storage adicionado.</returns>
  /// <exception cref="ArgumentNullException">Quando a coleção de serviços ou a configuração é nula.</exception>
  /// <exception cref="InternalServerErrorException">Quando a seção traz uma chave desconhecida, com a configuração estrita ligada.</exception>
  public static IServiceCollection AddTooarkStorageGcp(
    this IServiceCollection services,
    IConfiguration configuration,
    Action<GcpStorageOptions>? configure = null
  )
  {
    ArgumentNullException.ThrowIfNull(services);
    ArgumentNullException.ThrowIfNull(configuration);

    // Carrega da configuração e aplica os overrides programáticos por cima
    void Apply(GcpStorageOptions options)
    {
      StrictConfiguration.Bind(configuration, StorageOptions.Section, options);
      configure?.Invoke(options);
    }

    // Confere a seção no registro: uma chave desconhecida falha aqui. Os valores dependem das opções finais, que um
    // Configure à parte ainda completa, e são conferidos no início da aplicação
    Apply(new GcpStorageOptions());

    // Um segundo registro empilharia outro Configure e misturaria as opções das duas chamadas: a seção dele foi
    // conferida acima, e só o primeiro registro vale. O marcador é do método, e não do serviço, para que um serviço ou
    // um cliente que a aplicação registrou antes continue valendo com as opções registradas aqui
    if (services.Any(descriptor => descriptor.ServiceType == typeof(StorageGcpRegistration)))
    {
      return services;
    }

    services.AddSingleton<StorageGcpRegistration>();

    services.AddOptions<GcpStorageOptions>().Configure(Apply);

    // Confere as opções finais no início da aplicação, e não na primeira operação
    OptionsOnStart.Validate<GcpStorageOptions>(services, options => options.Validate());

    // A credencial sai das opções finais, e não das conferidas no registro: uma chave informada num Configure à parte
    // chega ao cliente e ao assinador
    services.AddSingleton<GcsCredentials>();

    services.TryAddSingleton(provider => StorageClient.Create(provider.GetRequiredService<GcsCredentials>().Credential.Value));
    services.TryAddSingleton<IStorageService>(provider => new GcpStorageService(
      provider.GetRequiredService<StorageClient>(),
      provider.GetRequiredService<GcsCredentials>().Signer,
      provider.GetRequiredService<IOptions<GcpStorageOptions>>()
    ));
    services.TryAddSingleton<IDirectUploadService>(provider => new GcpDirectUploadService(
      provider.GetRequiredService<StorageClient>(),
      provider.GetRequiredService<GcsCredentials>().Signer,
      provider.GetRequiredService<IOptions<GcpStorageOptions>>()
    ));

    return services;
  }

  /// <summary>
  /// Marca que o registro do provedor já foi feito no container.
  /// </summary>
  private sealed class StorageGcpRegistration;
}
