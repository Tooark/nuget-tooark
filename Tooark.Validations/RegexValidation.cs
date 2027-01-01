using System.Text.RegularExpressions;
using Tooark.Validations.Messages;

namespace Tooark.Validations;

/// <summary>
/// Classe de validação de Regex.
/// </summary>
public partial class Validation
{
  #region Validates
  /// <summary>
  /// Verifica se o valor corresponde ao padrão.
  /// </summary>
  /// <remarks>
  /// O tempo limite protege contra padrões sujeitos a retrocesso excessivo. Quando ele acaba, não há resposta (nulo) nem
  /// exceção: o <c>Match</c> e o <c>NotMatch</c> reprovam o valor.
  /// </remarks>
  /// <param name="value">Valor a ser validado.</param>
  /// <param name="pattern">Padrão a ser comparado.</param>
  /// <param name="options">Opções de regex para Case Sensitive.</param>
  /// <param name="timeout">Tempo limite para validação. Em milissegundos.</param>
  /// <returns>True quando o valor corresponde ao padrão, false quando não corresponde e nulo quando o tempo acaba.</returns>
  private static bool? MatchFunc(string value, string pattern, RegexOptions options, int timeout)
  {
    try
    {
      return Regex.IsMatch(value ?? "", pattern, options, TimeSpan.FromMilliseconds(timeout));
    }
    catch (RegexMatchTimeoutException)
    {
      // Sem resposta no tempo limite: as duas validações reprovam o valor
      return null;
    }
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


  #region Match
  /// <summary>
  /// Verifica se o valor corresponde ao padrão. Com mensagem padrão.
  /// </summary>
  /// <param name="value">Valor a ser validado.</param>
  /// <param name="pattern">Padrão a ser comparado.</param>
  /// <param name="property">Propriedade a ser validada.</param>
  /// <returns>Validação.</returns>
  public Validation Match(string value, string pattern, string property) =>
    Match(value, pattern, property, ValidationErrorMessages.Match(property, value));

  /// <summary>
  /// Verifica se o valor corresponde ao padrão. Com mensagem padrão.
  /// </summary>
  /// <param name="value">Valor a ser validado.</param>
  /// <param name="pattern">Padrão a ser comparado.</param>
  /// <param name="property">Propriedade a ser validada.</param>
  /// <param name="options">Opções de regex para Case Sensitive.</param>
  /// <returns>Validação.</returns>
  public Validation Match(string value, string pattern, string property, RegexOptions options) =>
    Match(value, pattern, property, ValidationErrorMessages.Match(property, value), options);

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
    string value,
    string pattern,
    string property,
    string message,
    RegexOptions options = RegexOptions.None,
    int timeout = 300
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
  public Validation NotMatch(string value, string pattern, string property) =>
    NotMatch(value, pattern, property, ValidationErrorMessages.NotMatch(property, value));

  /// <summary>
  /// Verifica se o valor não corresponde ao padrão. Com mensagem padrão.
  /// </summary>
  /// <param name="value">Valor a ser validado.</param>
  /// <param name="pattern">Padrão a ser comparado.</param>
  /// <param name="property">Propriedade a ser validada.</param>
  /// <param name="options">Opções de regex para Case Sensitive.</param>
  /// <returns>Validação.</returns>
  public Validation NotMatch(string value, string pattern, string property, RegexOptions options) =>
    NotMatch(value, pattern, property, ValidationErrorMessages.NotMatch(property, value), options);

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
    string value,
    string pattern,
    string property,
    string message,
    RegexOptions options = RegexOptions.None,
    int timeout = 300
  ) => Validate(property, message, () => MatchFunc(value, pattern, options, timeout) != false);
  #endregion
}
