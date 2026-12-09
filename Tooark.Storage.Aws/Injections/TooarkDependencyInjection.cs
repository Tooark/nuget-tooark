using Amazon.S3;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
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
  /// <para>
  /// A seção é lida aqui, no registro, com a configuração estrita: uma chave desconhecida falha já na chamada. Os
  /// valores e o perfil são conferidos no início da aplicação (<c>ValidateOnStart</c>), com as opções finais: a seção,
  /// a ação e qualquer <c>services.Configure&lt;AwsStorageOptions&gt;</c> ou <c>PostConfigure</c> da aplicação, que
  /// pode informar as chaves lidas de um cofre. Uma configuração incompleta ou um perfil que não existe impedem o host
  /// de subir; sem host, a falha chega na primeira injeção do serviço.
  /// </para>
  /// <para>
  /// O cliente do S3 é montado a partir das opções finais e registrado como <see cref="IAmazonS3"/>. Se a aplicação já
  /// registrou um <see cref="IAmazonS3"/>, o dela é usado, e região, credenciais e endereço das opções não se
  /// aplicam. Os dois serviços usam o mesmo cliente e as mesmas opções.
  /// Só o primeiro registro vale: uma segunda chamada confere a própria seção e não troca as opções nem o cliente.
  /// </para>
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções.</param>
  /// <returns>A coleção de serviços com o storage adicionado.</returns>
  /// <exception cref="ArgumentNullException">Quando a coleção de serviços ou a configuração é nula.</exception>
  /// <exception cref="Tooark.Exceptions.InternalServerErrorException">Quando a seção traz uma chave desconhecida, com a configuração estrita ligada.</exception>
  public static IServiceCollection AddTooarkStorageAws(
    this IServiceCollection services,
    IConfiguration configuration,
    Action<AwsStorageOptions>? configure = null
  )
  {
    ArgumentNullException.ThrowIfNull(services);
    ArgumentNullException.ThrowIfNull(configuration);

    // Carrega da configuração e aplica os overrides programáticos por cima
    void Apply(AwsStorageOptions options)
    {
      StrictConfiguration.Bind(configuration, StorageOptions.Section, options);
      configure?.Invoke(options);
    }

    // Confere a seção no registro: uma chave desconhecida falha aqui. Os valores dependem das opções finais, que um
    // Configure à parte ainda completa, e são conferidos no início da aplicação
    Apply(new AwsStorageOptions());

    // Um segundo registro empilharia outro Configure e misturaria as opções das duas chamadas: a seção dele foi
    // conferida acima, e só o primeiro registro vale. O marcador é do método, e não do serviço, para que um serviço ou
    // um cliente que a aplicação registrou antes continue valendo com as opções registradas aqui
    if (services.Any(descriptor => descriptor.ServiceType == typeof(StorageAwsRegistration)))
    {
      return services;
    }

    services.AddSingleton<StorageAwsRegistration>();

    services.AddOptions<AwsStorageOptions>().Configure(Apply);

    // Confere as opções finais no início da aplicação, e não na primeira operação. O perfil é lido ali também: um nome
    // errado impede o host de subir
    OptionsOnStart.Validate<AwsStorageOptions>(services, options =>
    {
      options.Validate();
      AwsSdkSupport.ResolveProfile(options.Profile, ProfileErrorPrefix);
    });

    // O cliente é thread-safe e caro de criar: uma instância atende a aplicação. Ele sai das opções finais, e não das
    // conferidas no registro: as chaves informadas num Configure à parte chegam ao cliente
    services.TryAddSingleton<IAmazonS3>(provider =>
    {
      var options = provider.GetRequiredService<IOptions<AwsStorageOptions>>().Value;

      return S3ClientFactory.Create(options, AwsSdkSupport.ResolveProfile(options.Profile, ProfileErrorPrefix));
    });
    services.TryAddSingleton<IStorageService, AwsStorageService>();
    services.TryAddSingleton<IDirectUploadService, AwsDirectUploadService>();

    return services;
  }

  /// <summary>
  /// Prefixo das chaves de mensagem do perfil da AWS.
  /// </summary>
  private const string ProfileErrorPrefix = "Options.Storage.Aws";

  /// <summary>
  /// Marca que o registro do provedor já foi feito no container.
  /// </summary>
  private sealed class StorageAwsRegistration;
}
