namespace Tooark.Storage.Dtos;

/// <summary>
/// Classe que representa uma parte enviada pelo navegador numa sessão no modo <c>Parts</c>.
/// </summary>
public sealed class UploadedPartDto
{
  #region Properties

  /// <summary>
  /// Número da parte, a partir de 1.
  /// </summary>
  public required int PartNumber { get; init; }

  /// <summary>
  /// Valor do cabeçalho <c>ETag</c> da resposta ao envio da parte, com ou sem aspas.
  /// </summary>
  /// <remarks>
  /// O navegador só lê o cabeçalho de outra origem se o CORS do bucket o expuser (<c>ExposeHeaders: ["ETag"]</c>).
  /// </remarks>
  public required string ETag { get; init; }

  #endregion
}
