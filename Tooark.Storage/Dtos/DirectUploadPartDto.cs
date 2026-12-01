namespace Tooark.Storage.Dtos;

/// <summary>
/// Classe que representa uma parte de uma sessão de upload direto no modo <c>Parts</c>.
/// </summary>
/// <remarks>
/// O navegador envia o trecho <c>[Offset, Offset + Size)</c> do arquivo com <c>PUT</c> em <see cref="Url"/>, sem
/// cabeçalhos próprios, e guarda o <c>ETag</c> da resposta para a conclusão.
/// </remarks>
public sealed class DirectUploadPartDto
{
  #region Properties

  /// <summary>
  /// Número da parte, a partir de 1.
  /// </summary>
  public required int PartNumber { get; init; }

  /// <summary>
  /// Posição, em bytes, do início da parte no arquivo.
  /// </summary>
  public required long Offset { get; init; }

  /// <summary>
  /// Tamanho da parte em bytes. Só a última pode ser menor que as outras.
  /// </summary>
  public required long Size { get; init; }

  /// <summary>
  /// URL assinada que recebe a parte com <c>PUT</c>.
  /// </summary>
  public required Uri Url { get; init; }

  #endregion
}
