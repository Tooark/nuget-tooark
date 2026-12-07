using Google.Apis.Auth.OAuth2;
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
  /// O cliente é montado a partir das opções e registrado como <see cref="StorageClient"/>. Se a aplicação já
  /// registrou um <see cref="StorageClient"/>, o dela é usado nas operações, e a credencial das opções vale só para
  /// assinar URLs e formulários. As opções são validadas aqui, no registro; a credencial é carregada no primeiro uso,
  /// e a carga que falha não fica guardada: o uso seguinte tenta de novo.
  /// Os dois serviços usam o mesmo cliente, o mesmo assinador e as mesmas opções.
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções.</param>
  /// <returns>A coleção de serviços com o storage adicionado.</returns>
  /// <exception cref="InternalServerErrorException">Quando as opções são inválidas.</exception>
  public static IServiceCollection AddTooarkStorageGcp(
    this IServiceCollection services,
    IConfiguration configuration,
    Action<GcpStorageOptions>? configure = null
  )
  {
    // Carrega da configuração e aplica os overrides programáticos por cima
    void Apply(GcpStorageOptions options)
    {
      StrictConfiguration.Bind(configuration, StorageOptions.Section, options);
      configure?.Invoke(options);
    }

    // Valida no startup, e não na primeira operação
    var options = new GcpStorageOptions();
    Apply(options);
    options.Validate();

    services.AddOptions<GcpStorageOptions>().Configure(Apply);

    // A credencial é lida no primeiro uso: o Application Default Credentials consulta o ambiente. A leitura que falha
    // não fica guardada (um arquivo ainda não montado, o servidor de metadados fora): o uso seguinte tenta de novo
    var credential = new Lazy<GoogleCredential>(() => GcsCredentialFactory.Create(options), LazyThreadSafetyMode.PublicationOnly);

    // O assinador também é criado no primeiro uso, porque nem toda credencial assina
    var signer = new Lazy<UrlSigner>(() => UrlSigner.FromCredential(credential.Value), LazyThreadSafetyMode.PublicationOnly);

    services.TryAddSingleton(_ => StorageClient.Create(credential.Value));
    services.TryAddSingleton<IStorageService>(provider => new GcpStorageService(
      provider.GetRequiredService<StorageClient>(),
      signer,
      provider.GetRequiredService<IOptions<GcpStorageOptions>>()
    ));
    services.TryAddSingleton<IDirectUploadService>(provider => new GcpDirectUploadService(
      provider.GetRequiredService<StorageClient>(),
      signer,
      provider.GetRequiredService<IOptions<GcpStorageOptions>>()
    ));

    return services;
  }
}
