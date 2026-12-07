using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Tooark.Exceptions;
using Tooark.Securities.Interfaces;
using Tooark.Securities.Internal;
using Tooark.Securities.Options;

namespace Tooark.Securities.Injections;

/// <summary>
/// Classe para adicionar o serviço de criptografia ao container de injeção de dependência.
/// </summary>
public static partial class TooarkDependencyInjection
{
  /// <summary>
  /// Adiciona o serviço de criptografia ao container de injeção de dependência, permitindo configuração de options.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Com <see cref="CryptographyOptions.Keys"/> preenchido, registra o <see cref="KeyedCryptographyService"/> como
  /// <see cref="ICryptographyService"/> e como <see cref="IKeyedCryptographyService"/>: quem já injeta a interface
  /// de chave única passa a cifrar com a chave corrente e a abrir os valores legados sem mudar de código. Sem
  /// chaves identificadas, registra o <see cref="CryptographyService"/> de chave única, como sempre.
  /// </para>
  /// <para>
  /// O algoritmo é conferido aqui, no registro. As chaves (<see cref="CryptographyOptions.SecretBase64"/> ou as
  /// identificadas) são conferidas no início da aplicação (<c>ValidateOnStart</c>), com as opções finais, que incluem
  /// um <c>services.Configure&lt;CryptographyOptions&gt;</c> ou <c>PostConfigure</c> da aplicação: uma chave ausente ou
  /// inválida impede o host de subir. Sem host, a falha chega na primeira injeção do serviço.
  /// </para>
  /// <para>
  /// O registro não sobrepõe o que a aplicação já registrou para as interfaces, e chamar mais de uma vez não repete
  /// os serviços. Uma chamada seguinte que troca o modo (chave única ou chaves identificadas) troca só os serviços
  /// registrados pelo próprio pacote.
  /// </para>
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <returns>A coleção de serviços com o serviço de criptografia adicionado.</returns>
  /// <exception cref="InternalServerErrorException">Quando a seção traz uma chave desconhecida, com a configuração estrita ligada, ou um algoritmo desconhecido.</exception>
  public static IServiceCollection AddTooarkCryptography(this IServiceCollection services, IConfiguration configuration)
    => AddTooarkCryptography(services, configuration, configure: null);

  /// <summary>
  /// Adiciona o serviço de criptografia ao container de injeção de dependência, com as opções lidas da seção
  /// <c>Cryptography</c> e ajustadas por código.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Faz o mesmo que <see cref="AddTooarkCryptography(IServiceCollection, IConfiguration)"/>, com
  /// <paramref name="configure"/> aplicado depois da leitura da seção. O modo (chave única ou
  /// <see cref="CryptographyOptions.Keys"/>) é decidido aqui, no registro, pela seção e pela ação: as chaves
  /// identificadas precisam vir de uma das duas, e, informadas só num <c>Configure</c> à parte, impedem a aplicação
  /// de subir (<c>Options.Cryptography.RegistrationOnly;Keys</c>). As chaves do modo são conferidas no início da
  /// aplicação (<c>ValidateOnStart</c>), com as opções finais, que incluem um
  /// <c>services.Configure&lt;CryptographyOptions&gt;</c> ou <c>PostConfigure</c> da aplicação:
  /// <see cref="CryptographyOptions.SecretBase64"/> na chave única, e as chaves identificadas, mais a chave legada
  /// quando informada, com <see cref="CryptographyOptions.Keys"/>. Sem host, a falha chega na primeira injeção do
  /// serviço.
  /// </para>
  /// <para>
  /// A seção é lida uma única vez nas opções registradas, mesmo com <c>AddTooarkSecurities</c> na mesma aplicação, e
  /// as ações de cada chamada rodam na ordem das chamadas.
  /// </para>
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <param name="configure">Ação para configurar programaticamente as opções, executada depois da leitura da seção.</param>
  /// <returns>A coleção de serviços com o serviço de criptografia adicionado.</returns>
  /// <exception cref="InternalServerErrorException">Quando a seção traz uma chave desconhecida, com a configuração estrita ligada, ou um algoritmo desconhecido.</exception>
  public static IServiceCollection AddTooarkCryptography(
    this IServiceCollection services,
    IConfiguration configuration,
    Action<CryptographyOptions>? configure
  )
  {
    // Lê as opções para decidir qual serviço registrar; o algoritmo desconhecido chega com a chave de mensagem
    var options = new CryptographyOptions();
    StrictConfiguration.Bind(configuration, CryptographyOptions.Section, options);
    configure?.Invoke(options);

    // O modo é decidido no registro; as chaves dependem das opções finais, que um Configure à parte ainda completa
    var keyed = options.Keys is { Count: > 0 };

    // Registra as opções da Criptografia a partir da configuração, com a ação por cima
    AddSectionOptions(services, configuration, CryptographyOptions.Section, configure);

    // Chaves identificadas: um único serviço atende as duas interfaces
    AddCryptographyServices(services, keyed);

    // Confere as chaves do modo registrado no início da aplicação, com as opções finais
    services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<CryptographyOptions>, CryptographyOptionsValidator>());
    services.AddOptions<CryptographyOptions>().ValidateOnStart();

    return services;
  }

  /// <summary>
  /// Registra os serviços de criptografia do modo informado, sem sobrepor o que a aplicação já registrou.
  /// </summary>
  /// <remarks>
  /// A mesma regra do <c>TryAddSingleton</c>, com o registro guardado num marcador: a chamada seguinte no mesmo modo
  /// não faz nada, e a chamada seguinte no outro modo remove os descritores que o pacote acrescentou antes. Sem
  /// isso, a interface de chave única ficaria com o serviço do primeiro modo e a de chaves identificadas com o do
  /// segundo.
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="keyed">Indica se o registro é o das chaves identificadas.</param>
  private static void AddCryptographyServices(IServiceCollection services, bool keyed)
  {
    // O registro anterior do próprio pacote, quando houver
    var markerDescriptor = services.FirstOrDefault(descriptor =>
      descriptor.ServiceType == typeof(CryptographyRegistrationMarker) && !descriptor.IsKeyedService);
    var previous = markerDescriptor?.ImplementationInstance as CryptographyRegistrationMarker;

    // Mesmo modo: os serviços já estão registrados
    if (previous is not null && previous.Keyed == keyed)
    {
      return;
    }

    // Outro modo: a última chamada vence, como antes, mas só sobre o que o próprio pacote registrou
    if (previous is not null)
    {
      foreach (var descriptor in previous.Descriptors)
      {
        services.Remove(descriptor);
      }

      services.Remove(markerDescriptor!);
    }

    ServiceDescriptor[] candidates = keyed
      ? [
          ServiceDescriptor.Singleton<KeyedCryptographyService, KeyedCryptographyService>(),
          ServiceDescriptor.Singleton<IKeyedCryptographyService>(provider => provider.GetRequiredService<KeyedCryptographyService>()),
          ServiceDescriptor.Singleton<ICryptographyService>(provider => provider.GetRequiredService<KeyedCryptographyService>())
        ]
      : [ServiceDescriptor.Singleton<ICryptographyService, CryptographyService>()];

    // O que a aplicação registrou antes para o mesmo serviço vence
    var added = new List<ServiceDescriptor>();

    foreach (var candidate in candidates)
    {
      if (!services.Any(descriptor => descriptor.ServiceType == candidate.ServiceType && !descriptor.IsKeyedService))
      {
        services.Add(candidate);
        added.Add(candidate);
      }
    }

    services.AddSingleton(new CryptographyRegistrationMarker(keyed, added));
  }
}
