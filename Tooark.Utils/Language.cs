using System.Globalization;
using System.Text.RegularExpressions;
using Tooark.Utils.Interfaces;
using Tooark.Validations.Patterns;

namespace Tooark.Utils;

/// <summary>
/// Classe estática Language que contém propriedades e métodos para gerenciamento de idiomas.
/// </summary>
/// <remarks>
/// O idioma atual acompanha a cultura do fluxo de execução (<see cref="CultureInfo.CurrentCulture"/>), e não um
/// estado global do processo. Em uma aplicação web, cada requisição enxerga apenas a própria cultura.
/// </remarks>
public static class Language
{
  #region Private Static Fields

  /// <summary>
  /// Campo privado que armazena a instância da interface ILanguage.
  /// </summary>
  private static ILanguage _instance = new LanguageImplementation();

  #endregion

  #region Properties

  /// <summary>
  /// A instância da interface ILanguage.
  /// </summary>
  /// <exception cref="ArgumentNullException">Se a instância informada for nula.</exception>
  public static ILanguage Instance
  {
    get => _instance;
    set => _instance = value ?? throw new ArgumentNullException(nameof(value));
  }

  /// <summary>
  /// O código de idioma padrão usado na aplicação. Padrão "en-US".
  /// </summary>
  public static string Default { get => Instance.DefaultLanguage; }

  /// <summary>
  /// O código de idioma atual do ambiente de execução.
  /// </summary>
  public static string Current { get => Instance.CurrentLanguage; }

  /// <summary>
  /// A cultura atual do ambiente de execução.
  /// </summary>
  public static CultureInfo CurrentCulture { get => Instance.CurrentCultureInfo; }

  #endregion

  #region Methods

  /// <summary>
  /// Define a cultura atual (<see cref="CultureInfo.CurrentCulture"/> e <see cref="CultureInfo.CurrentUICulture"/>).
  /// </summary>
  /// <remarks>
  /// A cultura vale apenas para o fluxo de execução atual. O nome é aceito sem diferenciar maiúsculas de minúsculas.
  /// Se o nome for nulo, estiver em branco, não corresponder ao formato <c>xx-XX</c> ou não for reconhecido pelo .NET,
  /// a cultura padrão da aplicação é aplicada.
  /// </remarks>
  /// <param name="culture">O nome da cultura a ser definida. Exemplo: "en-US" ou "pt-BR".</param>
  public static void SetCulture(string? culture)
  {
    Instance.SetCultureInfo(culture);
  }

  /// <summary>
  /// Define a cultura atual (<see cref="CultureInfo.CurrentCulture"/> e <see cref="CultureInfo.CurrentUICulture"/>).
  /// </summary>
  /// <remarks>
  /// A cultura vale apenas para o fluxo de execução atual. Se a cultura for nula, a cultura padrão da aplicação
  /// é aplicada.
  /// </remarks>
  /// <param name="culture">A cultura a ser definida. Exemplo: "en-US" ou "pt-BR".</param>
  public static void SetCulture(CultureInfo? culture)
  {
    Instance.SetCultureInfo(culture);
  }

  #endregion

  #region Internal Classes

  /// <summary>
  /// Implementação da interface ILanguage.
  /// </summary>
  internal class LanguageImplementation : ILanguage
  {
    #region Private Static Fields

    /// <summary>
    /// Tempo máximo de execução da expressão regular que valida o nome da cultura.
    /// </summary>
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// O código do idioma padrão, que escolhe o arquivo de tradução. Não depende das culturas que o .NET tem.
    /// </summary>
    private const string DefaultLanguageCode = "en-US";

    /// <summary>
    /// A cultura padrão usada na aplicação, aplicada quando a cultura solicitada é inválida.
    /// </summary>
    private static readonly CultureInfo DefaultCulture = CreateDefaultCulture();

    #endregion

    #region Properties

    /// <summary>
    /// O código de idioma padrão usado na aplicação. Padrão "en-US".
    /// </summary>
    public string DefaultLanguage => DefaultLanguageCode;

    /// <summary>
    /// O código de idioma atual do ambiente de execução.
    /// </summary>
    public string CurrentLanguage => CurrentCultureInfo.Name;

    /// <summary>
    /// A cultura atual do ambiente de execução.
    /// </summary>
    /// <remarks>
    /// Lê diretamente a cultura do fluxo de execução, que o .NET propaga por requisição e por contexto assíncrono.
    /// Guardar esse valor em um campo estático faria o idioma de uma requisição vazar para as demais.
    /// </remarks>
    public CultureInfo CurrentCultureInfo => CultureInfo.CurrentCulture;

    #endregion

    #region Methods

    /// <summary>
    /// Função para definir a cultura atual para a aplicação.
    /// </summary>
    /// <param name="culture">O nome da cultura a ser definida. Exemplo: "en-US" ou "pt-BR".</param>
    public void SetCultureInfo(string? culture)
    {
      // Define a cultura atual a partir do nome informado
      SetCultureInfo(CreateCulture(culture));
    }

    /// <summary>
    /// Função para definir a cultura atual para a aplicação.
    /// </summary>
    /// <param name="culture">A cultura a ser definida. Exemplo: "en-US" ou "pt-BR".</param>
    public void SetCultureInfo(CultureInfo? culture)
    {
      // Se a cultura for nula, aplica a cultura padrão
      culture ??= DefaultCulture;

      // Define a cultura atual e a cultura de interface do usuário do fluxo de execução
      CultureInfo.CurrentCulture = culture;
      CultureInfo.CurrentUICulture = culture;
    }

    #endregion

    #region Private Methods

    /// <summary>
    /// Cria a cultura padrão da aplicação.
    /// </summary>
    /// <returns>
    /// A cultura do idioma padrão, ou a invariante em modo invariante, o das imagens Alpine e chiseled, em que o .NET não
    /// aceita nenhuma outra.
    /// </returns>
    private static CultureInfo CreateDefaultCulture()
    {
      try
      {
        return CultureInfo.GetCultureInfo(DefaultLanguageCode);
      }
      catch (CultureNotFoundException)
      {
        return CultureInfo.InvariantCulture;
      }
    }

    /// <summary>
    /// Cria a cultura a partir do nome informado, retornando a cultura padrão quando o nome é inválido.
    /// </summary>
    /// <param name="culture">O nome da cultura. Exemplo: "en-US" ou "pt-BR".</param>
    /// <returns>A cultura correspondente ao nome informado, ou a cultura padrão.</returns>
    private static CultureInfo CreateCulture(string? culture)
    {
      // Verifica se o nome da cultura foi informado
      if (string.IsNullOrWhiteSpace(culture))
      {
        // Retorna a cultura padrão caso o nome não tenha sido informado
        return DefaultCulture;
      }

      try
      {
        // Verifica se o nome da cultura segue o formato esperado, sem diferenciar maiúsculas de minúsculas
        if (!Regex.IsMatch(culture, RegexPattern.CultureIgnoreCase, RegexOptions.None, RegexTimeout))
        {
          // Retorna a cultura padrão caso o nome não siga o formato esperado
          return DefaultCulture;
        }

        // Cria a cultura com o nome informado, que o .NET normaliza para o formato "xx-XX"
        return CultureInfo.GetCultureInfo(culture);
      }
      catch (CultureNotFoundException)
      {
        // Retorna a cultura padrão caso a cultura não exista
        return DefaultCulture;
      }
      catch (RegexMatchTimeoutException)
      {
        // Retorna a cultura padrão caso a validação do nome exceda o tempo limite
        return DefaultCulture;
      }
    }

    #endregion
  }

  #endregion
}
