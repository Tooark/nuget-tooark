using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Tooark.Extensions.Factories;

namespace Tooark.Extensions.Injections;

/// <summary>
/// Classe de extensão para adicionar os serviços de localização de recursos ao container de injeção de dependência.
/// </summary>
public static class TooarkJsonStringLocalizerDependencyInjection
{
  #region Private Static Fields

  /// <summary>
  /// Configuração da pasta de recursos registrada pelo Tooark, reconhecida pela referência.
  /// </summary>
  private static readonly ConfigureNamedOptions<LocalizationOptions> ConfigureResourcesPath =
    new(Options.DefaultName, options => options.ResourcesPath = "Resources");

  /// <summary>
  /// Fábrica do localizador registrada pelo Tooark, reconhecida pela referência.
  /// </summary>
  private static readonly Func<IServiceProvider, object> CreateLocalizer = provider =>
    provider.GetRequiredService<IStringLocalizerFactory>().Create(typeof(JsonStringLocalizerExtension));

  #endregion

  #region Methods

  /// <summary>
  /// Adiciona o localizador de strings baseado em arquivos JSON ao container de injeção de dependência.
  /// </summary>
  /// <remarks>
  /// Chama <c>AddLocalization</c>, configura a pasta <c>Resources</c> em <see cref="LocalizationOptions"/> e
  /// registra o <see cref="JsonStringLocalizerFactory"/> como <see cref="IStringLocalizerFactory"/> (singleton) e o
  /// <see cref="JsonStringLocalizerExtension"/> como <see cref="IStringLocalizer"/> (transitório).
  /// <para>
  /// Chamar mais de uma vez, direto ou por outro registro do Tooark, não duplica os descritores: os registrados
  /// pelo Tooark saem da coleção e entram de novo no fim. Por isso, como em uma chamada só, vale o último registro
  /// feito na coleção: uma fábrica ou um localizador da aplicação registrado depois do Tooark vence, e um registro
  /// do Tooark feito depois deles volta a valer.
  /// </para>
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <returns>A coleção de serviços com o serviço de localização de recursos adicionado.</returns>
  public static IServiceCollection AddJsonStringLocalizer(this IServiceCollection services)
  {
    ArgumentNullException.ThrowIfNull(services);

    // Adiciona os serviços de localização do framework, que usam TryAdd e não se repetem
    services.AddLocalization();

    // Remove os registros feitos por uma chamada anterior, para que entrem uma vez só e no fim da coleção
    RemoveTooarkDescriptors(services);

    // Adiciona a pasta de recursos
    services.AddSingleton<IConfigureOptions<LocalizationOptions>>(ConfigureResourcesPath);

    // Adiciona o serviço de localização de recurso padrão
    services.AddSingleton<IStringLocalizerFactory, JsonStringLocalizerFactory>();

    // Adiciona o serviço de localização de recursos
    services.Add(new ServiceDescriptor(typeof(IStringLocalizer), CreateLocalizer, ServiceLifetime.Transient));

    // Retorna os serviços
    return services;
  }

  #endregion

  #region Private Methods

  /// <summary>
  /// Remove da coleção os descritores registrados pelo Tooark.
  /// </summary>
  /// <param name="services">Coleção de serviços.</param>
  private static void RemoveTooarkDescriptors(IServiceCollection services)
  {
    // Percorre de trás para frente para remover sem pular itens
    for (int i = services.Count - 1; i >= 0; i--)
    {
      if (IsTooarkDescriptor(services[i]))
      {
        services.RemoveAt(i);
      }
    }
  }

  /// <summary>
  /// Verifica se o descritor é um dos registrados pelo Tooark.
  /// </summary>
  /// <remarks>
  /// Descritor com chave é sempre da aplicação, e ler o tipo de implementação dele lança exceção.
  /// </remarks>
  /// <param name="descriptor">Descritor de serviço.</param>
  /// <returns>Verdadeiro quando o descritor foi registrado pelo Tooark.</returns>
  private static bool IsTooarkDescriptor(ServiceDescriptor descriptor)
  {
    // Descritor com chave nunca é do Tooark
    if (descriptor.IsKeyedService)
    {
      return false;
    }

    // Compara pela referência ou pelo tipo registrado pelo Tooark
    return (descriptor.ServiceType == typeof(IConfigureOptions<LocalizationOptions>) && ReferenceEquals(descriptor.ImplementationInstance, ConfigureResourcesPath)) ||
      (descriptor.ServiceType == typeof(IStringLocalizerFactory) && descriptor.ImplementationType == typeof(JsonStringLocalizerFactory)) ||
      (descriptor.ServiceType == typeof(IStringLocalizer) && ReferenceEquals(descriptor.ImplementationFactory, CreateLocalizer));
  }

  #endregion
}
