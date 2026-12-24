namespace Tooark.Sanitizers.Interfaces;

/// <summary>
/// Interface do serviço que sanitiza HTML com lista de permissão.
/// </summary>
public interface IHtmlSanitizerService
{
  /// <summary>
  /// Sanitiza um fragmento de HTML, mantendo só as tags, os atributos, os esquemas e o CSS permitidos.
  /// </summary>
  /// <param name="html">O HTML a ser sanitizado.</param>
  /// <returns>
  /// O HTML sanitizado. Volta vazio quando a entrada é nula ou em branco, quando nada dela é permitido e quando o
  /// trabalho que ela dá ao analisador passa do limite, mesmo sem as etiquetas que mais pesam. Nenhum caso lança exceção.
  /// </returns>
  string Sanitize(string? html);
}
