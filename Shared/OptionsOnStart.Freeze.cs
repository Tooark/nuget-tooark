using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Tooark.Shared;

// Congelamento das opções no valor conferido: parte do OptionsOnStart que todo pacote que confere as opções linka,
// também os que registram o próprio validador (Tooark.Caching.Distributed, Tooark.Observability)
internal static partial class OptionsOnStart
{
  #region Methods

  /// <summary>
  /// Congela as opções do tipo no primeiro valor montado e conferido de cada nome, em cada container.
  /// </summary>
  /// <remarks>
  /// Troca a fábrica de opções do tipo por uma que monta cada nome uma vez, com as configurações e as conferências
  /// registradas, e devolve sempre o mesmo valor depois. Uma montagem que falha não fica guardada: sem host, a próxima
  /// leitura tenta de novo e falha de novo. Chamar de novo para o mesmo tipo não troca a fábrica outra vez, e a primeira
  /// troca vale, também diante de <c>FollowReload</c>.
  /// </remarks>
  /// <typeparam name="TOptions">Tipo das opções.</typeparam>
  /// <param name="services">Coleção de serviços.</param>
  internal static void Freeze<TOptions>(IServiceCollection services)
    where TOptions : class
  {
    if (!ReplaceFactory<TOptions>(services))
    {
      return;
    }

    // Por fábrica: cada container guarda os próprios valores
    services.AddSingleton<IOptionsFactory<TOptions>>(provider => new FrozenFactory<TOptions>(Inner<TOptions>(provider)));
  }

  #endregion

  #region Private Methods

  /// <summary>
  /// Marca a troca da fábrica de opções do tipo, uma só vez.
  /// </summary>
  /// <typeparam name="TOptions">Tipo das opções.</typeparam>
  /// <param name="services">Coleção de serviços.</param>
  /// <returns>Verdadeiro quando a fábrica ainda não foi trocada e deve ser registrada agora.</returns>
  private static bool ReplaceFactory<TOptions>(IServiceCollection services)
    where TOptions : class
  {
    if (services.Any(descriptor => descriptor.ServiceType == typeof(Factory<TOptions>)))
    {
      return false;
    }

    services.AddSingleton<Factory<TOptions>>();
    services.AddOptions();

    return true;
  }

  /// <summary>
  /// Monta a fábrica padrão, com as configurações e as conferências registradas no container.
  /// </summary>
  /// <typeparam name="TOptions">Tipo das opções.</typeparam>
  /// <param name="provider">O container.</param>
  /// <returns>A fábrica padrão do .NET.</returns>
  private static OptionsFactory<TOptions> Inner<TOptions>(IServiceProvider provider)
    where TOptions : class =>
    new(
      provider.GetServices<IConfigureOptions<TOptions>>(),
      provider.GetServices<IPostConfigureOptions<TOptions>>(),
      provider.GetServices<IValidateOptions<TOptions>>());

  #endregion

  #region Types

  /// <summary>
  /// Marca o tipo de opções com a fábrica já trocada.
  /// </summary>
  /// <typeparam name="TOptions">Tipo das opções.</typeparam>
  private sealed class Factory<TOptions>
    where TOptions : class;

  /// <summary>
  /// Fábrica de opções que guarda o primeiro valor montado e conferido de cada nome.
  /// </summary>
  /// <typeparam name="TOptions">Tipo das opções.</typeparam>
  /// <param name="inner">A fábrica padrão, com as configurações e as conferências registradas.</param>
  private sealed class FrozenFactory<TOptions>(IOptionsFactory<TOptions> inner) : IOptionsFactory<TOptions>
    where TOptions : class
  {
    /// <summary>
    /// Valores já montados e conferidos, por nome.
    /// </summary>
    private readonly ConcurrentDictionary<string, TOptions> _values = new(StringComparer.Ordinal);

    /// <summary>
    /// Devolve o valor guardado do nome, ou monta, confere e guarda o primeiro.
    /// </summary>
    /// <param name="name">Nome das opções.</param>
    /// <returns>O primeiro valor montado e conferido do nome.</returns>
    public TOptions Create(string name) =>
      _values.TryGetValue(name, out var value) ? value : _values.GetOrAdd(name, inner.Create(name));
  }

  #endregion
}
