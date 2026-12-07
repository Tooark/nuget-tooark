using Amazon.S3;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Tooark.Storage.Aws.Internal;
using Tooark.Storage.Aws.Options;
using Tooark.Storage.Interfaces;
using Tooark.Storage.Options;

namespace Tooark.Storage.Aws.Injections;

/// <summary>
/// Classe para adicionar o storage na AWS ao container de injeção de dependência.
/// </summary>
public static partial class TooarkDependencyInjection
{
  /// <summary>
  /// Adiciona o <see cref="IStorageService"/> e o <see cref="IDirectUploadService"/> sobre o Amazon S3, com as opções
  /// lidas da seção <c>Storage</c>.
  /// </summary>
  /// <remarks>
  /// O cliente do S3 é montado a partir das opções e registrado como <see cref="IAmazonS3"/>. Se a aplicação já
  /// registrou um <see cref="IAmazonS3"/>, o dela é usado, e região, credenciais e endereço das opções não se
  /// aplicam. As opções são validadas aqui, no registro, para que uma configuração incompleta falhe no startup. Os
  /// dois serviços usam o mesmo cliente e as mesmas opções.
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções.</param>
  /// <returns>A coleção de serviços com o storage adicionado.</returns>
  /// <exception cref="Tooark.Exceptions.InternalServerErrorException">Quando as opções são inválidas.</exception>
  public static IServiceCollection AddTooarkStorageAws(
    this IServiceCollection services,
    IConfiguration configuration,
    Action<AwsStorageOptions>? configure = null
  )
  {
    // Carrega da configuração e aplica os overrides programáticos por cima
    void Apply(AwsStorageOptions options)
    {
      StrictConfiguration.Bind(configuration, StorageOptions.Section, options);
      configure?.Invoke(options);
    }

    // Valida no startup, e não na primeira operação
    var options = new AwsStorageOptions();
    Apply(options);
    options.Validate();

    // O perfil é lido no startup: um nome errado falha aqui, e não na primeira operação
    var profile = AwsSdkSupport.ResolveProfile(options.Profile, "Options.Storage.Aws");

    services.AddOptions<AwsStorageOptions>().Configure(Apply);

    // O cliente é thread-safe e caro de criar: uma instância atende a aplicação
    services.TryAddSingleton<IAmazonS3>(_ => S3ClientFactory.Create(options, profile));
    services.TryAddSingleton<IStorageService, AwsStorageService>();
    services.TryAddSingleton<IDirectUploadService, AwsDirectUploadService>();

    return services;
  }
}
