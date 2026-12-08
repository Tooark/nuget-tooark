using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Tooark.Shared;

/// <summary>
/// Conferência das opções finais de um pacote Tooark no início da aplicação.
/// </summary>
/// <remarks>
/// <para>
/// As opções finais somam a seção, a <c>Action</c> do registro e qualquer <c>services.Configure</c> ou
/// <c>PostConfigure</c> da aplicação, que pode informar um valor lido de um cofre. Conferi-las no registro só enxerga as
/// duas primeiras: um valor obrigatório informado à parte faria o registro falhar, e um valor quebrado à parte passaria
/// sem conferência. Com o <c>ValidateOnStart</c>, o host não sobe com uma opção ausente ou inválida; sem host, como numa
/// aplicação de console que monta o <c>ServiceProvider</c> por conta própria, a falha chega na primeira leitura das
/// opções.
/// </para>
/// <para>
/// A conferência lança a exceção do pacote, com a chave de mensagem, em vez de devolver uma falha de validação. O
/// validador é registrado por nome de opções, e não passa por <c>TryAddEnumerable</c>, que descartaria o de um segundo
/// cliente nomeado. Chamar de novo para o mesmo tipo e nome não acrescenta outro validador: vale a conferência da
/// primeira chamada, o que serve aos registros sem marcador, que podem ser chamados mais de uma vez.
/// </para>
/// <para>
/// A conferência roda só até a primeira que passa, em cada container. Um <c>services.Configure&lt;T&gt;(seção)</c> da
/// aplicação faz as opções acompanharem a recarga da configuração, e o <c>ValidateOnStart</c> mantém vivo o
/// <c>IOptionsMonitor</c>, que monta as opções de novo a cada recarga: conferi-las ali lançaria a exceção dentro do
/// aviso de mudança da configuração e em toda leitura seguinte, derrubando a aplicação que está no ar. A recarga depois
/// do início não é conferida, como na 5.0.0, que não tinha a conferência. O validador é criado por fábrica, para que
/// cada container tenha o seu.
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
  /// Registra a conferência das opções finais no início da aplicação.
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

    // Por fábrica: cada container tem a própria conferência, que roda até a primeira que passa
    services.AddSingleton<IValidateOptions<TOptions>>(_ => new Validator<TOptions>(optionsName, validate));
    services.AddOptions<TOptions>(optionsName).ValidateOnStart();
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
  /// Validador das opções de um nome, que delega a conferência ao pacote até a primeira que passa.
  /// </summary>
  /// <typeparam name="TOptions">Tipo das opções.</typeparam>
  /// <param name="optionsName">Nome das opções conferidas.</param>
  /// <param name="validate">Conferência do pacote.</param>
  private sealed class Validator<TOptions>(string optionsName, Action<TOptions> validate) : IValidateOptions<TOptions>
    where TOptions : class
  {
    /// <summary>
    /// Um quando uma conferência já passou neste container.
    /// </summary>
    private int _passed;

    /// <summary>
    /// Confere as opções do nome registrado, até a primeira conferência que passa.
    /// </summary>
    /// <param name="name">Nome das opções.</param>
    /// <param name="options">Opções já configuradas.</param>
    /// <returns>
    /// Sucesso quando as opções são válidas ou quando uma conferência já passou; as de outros nomes ficam de fora.
    /// </returns>
    public ValidateOptionsResult Validate(string? name, TOptions options)
    {
      if (!string.Equals(name, optionsName, StringComparison.Ordinal))
      {
        return ValidateOptionsResult.Skip;
      }

      if (Volatile.Read(ref _passed) == 1)
      {
        return ValidateOptionsResult.Success;
      }

      validate(options);

      Volatile.Write(ref _passed, 1);

      return ValidateOptionsResult.Success;
    }
  }

  #endregion
}
