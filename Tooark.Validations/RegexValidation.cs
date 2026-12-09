using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Tooark.Validations.Messages;

namespace Tooark.Validations;

/// <summary>
/// Classe de validação de Regex.
/// </summary>
public partial class Validation
{
  #region Constants
  /// <summary>
  /// Tempo limite padrão para validação por expressão regular. Em milissegundos.
  /// </summary>
  public const int DefaultTimeout = 300;

  /// <summary>
  /// Quantidade de combinações de padrão, opções e tempo limite guardadas no cache de expressões regulares.
  /// </summary>
  /// <remarks>
  /// Depois de cheio, o cache não recebe combinações novas: a expressão de uma combinação fora dele é criada a cada
  /// validação e descartada em seguida. Assim, um padrão montado com dado variável não faz o cache crescer sem
  /// limite. Com chamadas simultâneas, o cache pode passar do limite por poucas entradas.
  /// </remarks>
  public const int RegexCacheLimit = 256;
  #endregion

  #region Private Static Fields
  /// <summary>
  /// Cache de expressões regulares por padrão, opções e tempo limite, com até <see cref="RegexCacheLimit"/> entradas.
  /// </summary>
  private static readonly ConcurrentDictionary<(string Pattern, RegexOptions Options, int Timeout), Regex> _regexCache = new();
  #endregion

  #region Validates
  /// <summary>
  /// Verifica se o valor corresponde ao padrão.
  /// </summary>
  /// <remarks>
  /// O tempo limite protege contra padrões suscetíveis a backtracking excessivo. Ao ser atingido, não há resposta
  /// (nulo), sem exceção: o <c>Match</c> e o <c>NotMatch</c> reprovam a entrada.
  /// </remarks>
  /// <param name="value">Valor a ser validado.</param>
  /// <param name="pattern">Padrão a ser comparado.</param>
  /// <param name="options">Opções de regex para Case Sensitive.</param>
  /// <param name="timeout">Tempo limite para validação. Em milissegundos.</param>
  /// <returns>True quando o valor corresponde ao padrão, false quando não corresponde, e nulo quando o tempo acaba.</returns>
  private static bool? MatchFunc(string? value, string pattern, RegexOptions options, int timeout)
  {
    try
    {
      return GetRegex(pattern, options, timeout).IsMatch(value ?? "");
    }
    catch (RegexMatchTimeoutException)
    {
      // Entrada patológica: sem resposta, e as duas validações reprovam
      return null;
    }
  }

  /// <summary>
  /// Obtém a expressão regular do cache, criando-a na primeira ocorrência de cada combinação.
  /// </summary>
  /// <remarks>
  /// O cache interno do <see cref="Regex"/> estático guarda apenas 15 combinações, enquanto o pacote
  /// oferece dezenas de padrões: em uso real as entradas se expulsam entre si e o padrão é recompilado a
  /// cada validação. O cache próprio elimina a recompilação e vale também para padrões da aplicação, até
  /// <see cref="RegexCacheLimit"/> combinações.
  /// </remarks>
  /// <param name="pattern">Padrão a ser comparado.</param>
  /// <param name="options">Opções de regex para Case Sensitive.</param>
  /// <param name="timeout">Tempo limite para validação. Em milissegundos.</param>
  /// <returns>Expressão regular correspondente à combinação.</returns>
  private static Regex GetRegex(string pattern, RegexOptions options, int timeout)
  {
    var key = (pattern, options, timeout);

    // Caminho comum: a combinação já está no cache
    if (_regexCache.TryGetValue(key, out var cached))
    {
      return cached;
    }

    var regex = new Regex(pattern, options, TimeSpan.FromMilliseconds(timeout));

    // Cache cheio: a expressão é usada sem ser guardada. O Count só é lido quando a combinação não está no cache
    if (_regexCache.Count >= RegexCacheLimit)
    {
      return regex;
    }

    // Outra chamada pode ter guardado a mesma combinação antes: vale a que ficou no cache
    return _regexCache.GetOrAdd(key, regex);
  }

  /// <summary>
  /// Função para validar condição.
  /// </summary>
  /// <param name="property">Propriedade a ser validada.</param>
  /// <param name="message">Mensagem de erro.</param>
  /// <param name="condition">Condição a ser validada.</param>
  /// <returns>Validação.</returns>
  private Validation Validate(string property, string message, Func<bool> condition)
  {
    // Se a condição for verdadeira, adicione a notificação.
    if (condition())
    {
      // Adiciona a notificação.
      AddNotification(message, property, "T.VLD.RGX1");
    }

    // Retorna uma validação.
    return this;
  }
  #endregion


  #region IsMatch
  /// <summary>
  /// Verifica se o valor corresponde ao padrão, sem registrar notificação.
  /// </summary>
  /// <remarks>
  /// Usa o mesmo cache de expressões regulares e o mesmo tempo limite padrão (<see cref="DefaultTimeout"/>) do
  /// <c>Match</c>, sem opções. Ao atingir o tempo limite, devolve falso, sem exceção. Valor nulo é tratado como texto
  /// vazio.
  /// </remarks>
  /// <param name="value">Valor a ser verificado.</param>
  /// <param name="pattern">Padrão a ser aplicado.</param>
  /// <returns>Verdadeiro quando o valor corresponde ao padrão; falso quando não corresponde ou quando o tempo acaba.</returns>
  /// <exception cref="ArgumentNullException">Quando o padrão é nulo.</exception>
  public static bool IsMatch(string? value, string pattern)
  {
    ArgumentNullException.ThrowIfNull(pattern);

    return MatchFunc(value, pattern, RegexOptions.None, DefaultTimeout) == true;
  }
  #endregion

  #region Match
  /// <summary>
  /// Verifica se o valor corresponde ao padrão. Com mensagem padrão.
  /// </summary>
  /// <param name="value">Valor a ser validado.</param>
  /// <param name="pattern">Padrão a ser comparado.</param>
  /// <param name="property">Propriedade a ser validada.</param>
  /// <returns>Validação.</returns>
  public Validation Match(string? value, string pattern, string property) =>
    Match(value, pattern, property, ValidationErrorMessages.Match(property));

  /// <summary>
  /// Verifica se o valor corresponde ao padrão. Com mensagem padrão.
  /// </summary>
  /// <param name="value">Valor a ser validado.</param>
  /// <param name="pattern">Padrão a ser comparado.</param>
  /// <param name="property">Propriedade a ser validada.</param>
  /// <param name="options">Opções de regex para Case Sensitive.</param>
  /// <returns>Validação.</returns>
  public Validation Match(string? value, string pattern, string property, RegexOptions options) =>
    Match(value, pattern, property, ValidationErrorMessages.Match(property), options);

  /// <summary>
  /// Verifica se o valor corresponde ao padrão.
  /// </summary>
  /// <param name="value">Valor a ser validado.</param>
  /// <param name="pattern">Padrão a ser comparado.</param>
  /// <param name="property">Propriedade a ser validada.</param>
  /// <param name="message">Mensagem de erro.</param>
  /// <param name="options">Opções de regex para Case Sensitive. Parâmetro opcional. Padrão RegexOptions.None.</param>
  /// <param name="timeout">Tempo limite para validação. Em milissegundos. Parâmetro opcional. Padrão 300.</param>
  /// <returns>Validação.</returns>
  public Validation Match(
    string? value,
    string pattern,
    string property,
    string message,
    RegexOptions options = RegexOptions.None,
    int timeout = DefaultTimeout
  ) => Validate(property, message, () => MatchFunc(value, pattern, options, timeout) != true);
  #endregion

  #region NotMatch
  /// <summary>
  /// Verifica se o valor não corresponde ao padrão. Com mensagem padrão.
  /// </summary>
  /// <param name="value">Valor a ser validado.</param>
  /// <param name="pattern">Padrão a ser comparado.</param>
  /// <param name="property">Propriedade a ser validada.</param>
  /// <returns>Validação.</returns>
  public Validation NotMatch(string? value, string pattern, string property) =>
    NotMatch(value, pattern, property, ValidationErrorMessages.NotMatch(property));

  /// <summary>
  /// Verifica se o valor não corresponde ao padrão. Com mensagem padrão.
  /// </summary>
  /// <param name="value">Valor a ser validado.</param>
  /// <param name="pattern">Padrão a ser comparado.</param>
  /// <param name="property">Propriedade a ser validada.</param>
  /// <param name="options">Opções de regex para Case Sensitive.</param>
  /// <returns>Validação.</returns>
  public Validation NotMatch(string? value, string pattern, string property, RegexOptions options) =>
    NotMatch(value, pattern, property, ValidationErrorMessages.NotMatch(property), options);

  /// <summary>
  /// Verifica se o valor não corresponde ao padrão.
  /// </summary>
  /// <param name="value">Valor a ser validado.</param>
  /// <param name="pattern">Padrão a ser comparado.</param>
  /// <param name="property">Propriedade a ser validada.</param>
  /// <param name="message">Mensagem de erro.</param>
  /// <param name="options">Opções de regex para Case Sensitive. Parâmetro opcional. Padrão RegexOptions.None.</param>
  /// <param name="timeout">Tempo limite para validação. Em milissegundos. Parâmetro opcional. Padrão 300.</param>
  /// <returns>Validação.</returns>
  public Validation NotMatch(
    string? value,
    string pattern,
    string property,
    string message,
    RegexOptions options = RegexOptions.None,
    int timeout = DefaultTimeout
  ) => Validate(property, message, () => MatchFunc(value, pattern, options, timeout) != false);
  #endregion
}
