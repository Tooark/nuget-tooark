using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Tooark.Exceptions;

namespace Tooark.Shared;

/// <summary>
/// Conferência, no início da aplicação, das opções que só parametrizam um registro: o registro as lê da seção e da
/// <c>Action</c>, e nada as lê do sistema de options.
/// </summary>
/// <remarks>
/// <para>
/// Essas opções montam no próprio registro o que o framework usa depois, como o builder do Data Protection ou o handler
/// de autenticação. Um <c>services.Configure</c> ou <c>PostConfigure</c> da aplicação para o tipo delas, com ou sem
/// nome, não teria efeito, e uma fonte de configuração adicionada depois do registro que muda a seção também não: em
/// vez de ignorar o valor sem aviso, o host não sobe.
/// </para>
/// <para>
/// O registro guarda os valores da seção que leu; no início, a seção é lida de novo e comparada. A recarga da seção
/// depois do início não é conferida. Sem host, como numa aplicação de console que monta o <c>ServiceProvider</c> por
/// conta própria, nada lê essas opções: a conferência roda no primeiro uso do que o registro montou
/// (<see cref="CheckOnFirstUse{TOptions, TUsed}"/>), ou antes, quando a aplicação chama
/// <c>IStartupValidator.Validate()</c> logo depois de montar o container.
/// </para>
/// <para>
/// Este arquivo é compilado dentro de cada pacote que o usa (item <c>Compile</c> com <c>Link</c> no .csproj), como tipo
/// interno, como o <c>OptionsOnStart</c>.
/// </para>
/// </remarks>
internal static class RegistrationOnlyOptions
{
  #region Methods

  /// <summary>
  /// Registra a conferência da seção lida pelo registro e a recusa de um <c>Configure</c> à parte do tipo.
  /// </summary>
  /// <typeparam name="TOptions">Tipo das opções.</typeparam>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">A configuração lida pelo registro.</param>
  /// <param name="section">O caminho da seção lida pelo registro.</param>
  /// <param name="changedKey">
  /// Chave da mensagem quando a seção mudou depois do registro; recebe o caminho da chave que mudou.
  /// </param>
  /// <param name="configureKey">
  /// Chave da mensagem quando a aplicação registrou um <c>Configure</c> do tipo; recebe o nome do tipo.
  /// </param>
  internal static void Guard<TOptions>(
    IServiceCollection services,
    IConfiguration configuration,
    string section,
    string changedKey,
    string configureKey
  )
    where TOptions : class
  {
    // Cada registro confere a própria seção, com os valores que leu
    services.AddSingleton<IValidateOptions<TOptions>>(
      new SectionCheck<TOptions>(configuration, section, Snapshot(configuration, section), changedKey));

    RejectConfigure<TOptions>(services, configureKey);
  }

  /// <summary>
  /// Registra a recusa de um <c>Configure</c> ou <c>PostConfigure</c> da aplicação para o tipo, de qualquer nome.
  /// </summary>
  /// <remarks>
  /// O pacote não registra nenhum <c>Configure</c> para estes tipos: o que o sistema de options tiver para eles veio da
  /// aplicação, e não seria lido. Uma segunda chamada para o mesmo tipo não acrescenta outra conferência.
  /// </remarks>
  /// <typeparam name="TOptions">Tipo das opções.</typeparam>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configureKey">Chave da mensagem; recebe o nome do tipo.</param>
  internal static void RejectConfigure<TOptions>(IServiceCollection services, string configureKey)
    where TOptions : class
  {
    if (services.Any(descriptor => descriptor.ServiceType == typeof(ConfigureCheck<TOptions>)))
    {
      return;
    }

    services.AddSingleton(provider => new ConfigureCheck<TOptions>(
      configureKey,
      provider.GetServices<IConfigureOptions<TOptions>>().Any() || provider.GetServices<IPostConfigureOptions<TOptions>>().Any()));

    services.AddSingleton<IValidateOptions<TOptions>>(provider => provider.GetRequiredService<ConfigureCheck<TOptions>>());
    services.AddOptions<TOptions>().ValidateOnStart();
  }

  /// <summary>
  /// Faz a conferência das opções rodar também quando as opções do que o registro montou são montadas pela primeira
  /// vez, sem host.
  /// </summary>
  /// <remarks>
  /// Acrescenta às opções usadas, como as do gerenciador de chaves do Data Protection ou as do handler de autenticação,
  /// uma configuração que lê as opções sem nome do tipo pelo <c>IOptionsMonitor</c>, o que roda a conferência delas.
  /// Com host, ela já rodou no início (<c>ValidateOnStart</c>) e o monitor guarda o valor: a leitura não confere de novo,
  /// e uma fonte de configuração que muda a seção depois do início não derruba o primeiro uso. Sem host, a falha chega
  /// no primeiro uso, em vez de o valor da aplicação ser ignorado sem aviso.
  /// </remarks>
  /// <typeparam name="TOptions">Tipo das opções que só o registro lê.</typeparam>
  /// <typeparam name="TUsed">Tipo das opções do que o registro montou.</typeparam>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="usedName">Nome das opções usadas, como o esquema de autenticação.</param>
  internal static void CheckOnFirstUse<TOptions, TUsed>(IServiceCollection services, string usedName)
    where TOptions : class
    where TUsed : class =>
    services.AddOptions<TUsed>(usedName).Configure<IOptionsMonitor<TOptions>>(
      (_, monitor) => monitor.Get(Microsoft.Extensions.Options.Options.DefaultName));

  /// <summary>
  /// Lê os valores da seção, pelo caminho completo de cada chave.
  /// </summary>
  /// <param name="configuration">A configuração.</param>
  /// <param name="section">O caminho da seção.</param>
  /// <returns>Os valores da seção, sem diferenciar maiúsculas no caminho, como a configuração.</returns>
  private static Dictionary<string, string> Snapshot(IConfiguration configuration, string section) =>
    configuration.GetSection(section).AsEnumerable()
      .Where(pair => pair.Value is not null)
      .ToDictionary(pair => pair.Key, pair => pair.Value!, StringComparer.OrdinalIgnoreCase);

  #endregion

  #region Types

  /// <summary>
  /// Compara, no início, a seção com os valores que o registro leu.
  /// </summary>
  /// <typeparam name="TOptions">Tipo das opções.</typeparam>
  /// <param name="configuration">A configuração lida pelo registro.</param>
  /// <param name="section">O caminho da seção.</param>
  /// <param name="registered">Os valores lidos pelo registro.</param>
  /// <param name="changedKey">Chave da mensagem.</param>
  private sealed class SectionCheck<TOptions>(
    IConfiguration configuration,
    string section,
    Dictionary<string, string> registered,
    string changedKey
  ) : IValidateOptions<TOptions>
    where TOptions : class
  {
    /// <summary>
    /// Lança a exceção do pacote quando uma chave da seção mudou, apareceu ou sumiu depois do registro.
    /// </summary>
    /// <param name="name">Nome das opções; só as sem nome disparam a conferência.</param>
    /// <param name="options">As opções, que nada lê.</param>
    /// <returns>Sucesso, quando a seção não mudou.</returns>
    public ValidateOptionsResult Validate(string? name, TOptions options)
    {
      if (!string.Equals(name, Microsoft.Extensions.Options.Options.DefaultName, StringComparison.Ordinal))
      {
        return ValidateOptionsResult.Skip;
      }

      var current = Snapshot(configuration, section);

      var changed = registered.Keys
        .Concat(current.Keys)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Order(StringComparer.OrdinalIgnoreCase)
        .FirstOrDefault(key => !registered.TryGetValue(key, out var before)
          || !current.TryGetValue(key, out var now)
          || !string.Equals(before, now, StringComparison.Ordinal));

      // O caminho vem da configuração e entra como parâmetro da mensagem, que não aceita ;
      if (changed is not null)
      {
        throw new InternalServerErrorException($"{changedKey};{changed.Replace(';', '_')}");
      }

      return ValidateOptionsResult.Success;
    }
  }

  /// <summary>
  /// Recusa, no início, um <c>Configure</c> ou <c>PostConfigure</c> da aplicação para o tipo.
  /// </summary>
  /// <typeparam name="TOptions">Tipo das opções.</typeparam>
  /// <param name="configureKey">Chave da mensagem.</param>
  /// <param name="configured">Se a aplicação registrou algum <c>Configure</c> ou <c>PostConfigure</c> do tipo.</param>
  private sealed class ConfigureCheck<TOptions>(string configureKey, bool configured) : IValidateOptions<TOptions>
    where TOptions : class
  {
    /// <summary>
    /// Lança a exceção do pacote quando a aplicação registrou um <c>Configure</c> ou <c>PostConfigure</c> do tipo.
    /// </summary>
    /// <param name="name">Nome das opções.</param>
    /// <param name="options">As opções, que nada lê.</param>
    /// <returns>Sucesso, quando não há <c>Configure</c> da aplicação.</returns>
    public ValidateOptionsResult Validate(string? name, TOptions options)
    {
      if (configured)
      {
        throw new InternalServerErrorException($"{configureKey};{typeof(TOptions).Name}");
      }

      return ValidateOptionsResult.Success;
    }
  }

  #endregion
}
