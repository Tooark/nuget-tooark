using System.Text.Json;

namespace Tooark.Secrets.Internal;

/// <summary>
/// Leitura comum dos valores JSON dos segredos.
/// </summary>
internal static class SecretJson
{
  #region Methods

  /// <summary>
  /// Lê um elemento JSON como texto.
  /// </summary>
  /// <param name="element">O elemento.</param>
  /// <returns>O texto de uma string, nulo para <c>null</c> e o JSON dos demais tipos (número, booleano, objeto, lista).</returns>
  internal static string? ToText(JsonElement element) => element.ValueKind switch
  {
    JsonValueKind.String => element.GetString(),
    JsonValueKind.Null => null,
    _ => element.GetRawText()
  };

  #endregion
}
