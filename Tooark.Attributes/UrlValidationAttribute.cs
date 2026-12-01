using System.ComponentModel.DataAnnotations;
using Tooark.Validations.Patterns;

namespace Tooark.Attributes;

/// <summary>
/// Atributo de validação de URL.
/// </summary>
/// <remarks>
/// A URL é aceita nos protocolos de email (envio e recebimento), FTP, HTTP e WebSocket. Só o esquema do
/// início é conferido (<c>smtp://</c>, <c>imap://</c>, <c>pop3://</c>, <c>ftp://</c>, <c>sftp://</c>,
/// <c>http://</c>, <c>https://</c>, <c>ws://</c> ou <c>wss://</c>), não o restante do endereço.
/// Valor ausente é reportado como campo obrigatório.
/// </remarks>
/// <param name="propertyName">Nome do campo usado na mensagem de erro. Padrão: "Url".</param>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter, AllowMultiple = false)]
public class UrlValidationAttribute(string propertyName = "Url") : TooarkValidationAttribute(propertyName)
{
  #region Methods

  /// <summary>
  /// Verifica se o valor é uma URL válida em algum dos protocolos aceitos.
  /// </summary>
  /// <param name="value">O valor a ser verificado.</param>
  /// <returns>Verdadeiro quando o valor é uma URL válida.</returns>
  protected override bool IsSatisfied(string value) =>
    Matches(value, RegexPattern.ProtocolEmailReceiver) ||
    Matches(value, RegexPattern.ProtocolEmailSender) ||
    Matches(value, RegexPattern.ProtocolFtp) ||
    Matches(value, RegexPattern.ProtocolHttp) ||
    Matches(value, RegexPattern.ProtocolWebSocket);

  #endregion
}
