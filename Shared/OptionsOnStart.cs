using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Tooark.Shared;

/// <summary>
/// Conferência das opções finais de um pacote Tooark no início da aplicação, e o valor conferido congelado até o fim.
/// </summary>
/// <remarks>
/// <para>
/// As opções finais somam a seção, a <c>Action</c> do registro e qualquer <c>services.Configure</c> ou
/// <c>PostConfigure</c> da aplicação, que pode informar um valor lido de um cofre. Conferi-las no registro só enxerga as
/// duas primeiras: um valor obrigatório informado à parte faria o registro falhar, e um valor quebrado à parte passaria
/// sem conferência. Com o <c>ValidateOnStart</c>, o host não sobe com uma opção ausente ou inválida; sem host, como numa
/// aplicação de console que monta o <c>ServiceProvider</c> por conta própria, a falha chega na primeira leitura das
/// opções, ou antes, quando a aplicação chama <c>IStartupValidator.Validate()</c> logo depois de montar o container.
/// </para>
/// <para>
/// A conferência lança a exceção do pacote, com a chave de mensagem, em vez de devolver uma falha de validação. O
/// validador é registrado por nome de opções, e não passa por <c>TryAddEnumerable</c>, que descartaria o de um segundo
/// cliente nomeado. Chamar de novo para o mesmo tipo e nome não acrescenta outro validador: vale a conferência da
/// primeira chamada, o que serve aos registros sem marcador, que podem ser chamados mais de uma vez.
/// </para>
/// <para>
/// O primeiro valor montado e conferido de cada nome vale até o fim, em cada container (<see cref="Freeze{TOptions}"/>):
/// a recarga da configuração não chega às opções, nem ao <c>IOptions</c>, nem ao <c>IOptionsSnapshot</c>, nem ao
/// <c>IOptionsMonitor</c>. Um serviço lê as opções no primeiro uso, que pode vir horas depois do início; sem o
/// congelamento, ele leria a configuração daquele momento, sem conferência, e a leitura estrita da seção, refeita pelo
/// monitor a cada recarga, lançaria a exceção de uma chave desconhecida dentro do aviso de mudança da configuração,
/// derrubando a aplicação que está no ar.
/// </para>
/// <para>
/// Este arquivo é compilado dentro de cada pacote que o usa (item <c>Compile</c> com <c>Link</c> no .csproj), como tipo
/// interno, como o <c>StrictConfiguration</c>: a regra fica em um lugar só, sem API pública nova.
/// </para>
/// </remarks>
internal static class OptionsOnStart
{
  #region Methods

  /// <summary>
  /// Registra a conferência das opções finais no início da aplicação e congela o valor conferido.
  /// </summary>
  /// <typeparam name="TOptions">Tipo das opções.</typeparam>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="validate">
  /// Conferência das opções finais, que lança a exceção do pacote quando uma opção é inválida.
  /// </param>
  /// <param name="name">
  /// Nome das opções conferidas; nulo para as opções sem nome. As de outros nomes ficam de fora.
  /// </param>
  internal static void Validate<TOptions>(IServiceCollection services, Action<TOptions> validate, string? name = null)
    where TOptions : class
  {
    var optionsName = name ?? Microsoft.Extensions.Options.Options.DefaultName;

    // Um validador por tipo e nome: a segunda chamada de um registro sem marcador não confere duas vezes
    if (services.Any(descriptor =>
      descriptor.ServiceType == typeof(Registration<TOptions>)
      && descriptor.ImplementationInstance is Registration<TOptions> registered
      && string.Equals(registered.OptionsName, optionsName, StringComparison.Ordinal)))
    {
      return;
    }

    services.AddSingleton(new Registration<TOptions>(optionsName));

    Freeze<TOptions>(services);

    services.AddSingleton<IValidateOptions<TOptions>>(new Validator<TOptions>(optionsName, validate));
    services.AddOptions<TOptions>(optionsName).ValidateOnStart();
  }

  /// <summary>
  /// Congela as opções do tipo no primeiro valor montado e conferido de cada nome, em cada container.
  /// </summary>
  /// <remarks>
  /// Troca a fábrica de opções do tipo por uma que monta cada nome uma vez, com as configurações e as conferências
  /// registradas, e devolve sempre o mesmo valor depois. Uma montagem que falha não fica guardada: sem host, a próxima
  /// leitura tenta de novo e falha de novo. Chamar de novo para o mesmo tipo não troca a fábrica outra vez.
  /// </remarks>
  /// <typeparam name="TOptions">Tipo das opções.</typeparam>
  /// <param name="services">Coleção de serviços.</param>
  internal static void Freeze<TOptions>(IServiceCollection services)
    where TOptions : class
  {
    if (services.Any(descriptor => descriptor.ServiceType == typeof(Frozen<TOptions>)))
    {
      return;
    }

    services.AddSingleton<Frozen<TOptions>>();
    services.AddOptions();

    // Por fábrica: cada container guarda os próprios valores
    services.AddSingleton<IOptionsFactory<TOptions>>(provider => new FrozenFactory<TOptions>(new OptionsFactory<TOptions>(
      provider.GetServices<IConfigureOptions<TOptions>>(),
      provider.GetServices<IPostConfigureOptions<TOptions>>(),
      provider.GetServices<IValidateOptions<TOptions>>())));
  }

  #endregion

  #region Types

  /// <summary>
  /// Marca a conferência registrada para um tipo e nome de opções.
  /// </summary>
  /// <typeparam name="TOptions">Tipo das opções.</typeparam>
  /// <param name="optionsName">Nome das opções conferidas.</param>
  private sealed class Registration<TOptions>(string optionsName)
    where TOptions : class
  {
    /// <summary>
    /// Nome das opções conferidas.
    /// </summary>
    internal string OptionsName => optionsName;
  }

  /// <summary>
  /// Marca o tipo de opções já congelado.
  /// </summary>
  /// <typeparam name="TOptions">Tipo das opções.</typeparam>
  private sealed class Frozen<TOptions>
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

  /// <summary>
  /// Validador das opções de um nome, que delega a conferência ao pacote.
  /// </summary>
  /// <typeparam name="TOptions">Tipo das opções.</typeparam>
  /// <param name="optionsName">Nome das opções conferidas.</param>
  /// <param name="validate">Conferência do pacote.</param>
  private sealed class Validator<TOptions>(string optionsName, Action<TOptions> validate) : IValidateOptions<TOptions>
    where TOptions : class
  {
    /// <summary>
    /// Confere as opções do nome registrado.
    /// </summary>
    /// <param name="name">Nome das opções.</param>
    /// <param name="options">Opções já configuradas.</param>
    /// <returns>Sucesso quando as opções são válidas; as de outros nomes ficam de fora.</returns>
    public ValidateOptionsResult Validate(string? name, TOptions options)
    {
      if (!string.Equals(name, optionsName, StringComparison.Ordinal))
      {
        return ValidateOptionsResult.Skip;
      }

      validate(options);

      return ValidateOptionsResult.Success;
    }
  }

  #endregion
}
