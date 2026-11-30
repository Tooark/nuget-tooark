namespace Tooark.Storage.Dtos;

/// <summary>
/// Classe que representa o pedido de conclusão de uma sessão de upload direto.
/// </summary>
/// <remarks>
/// O mesmo pedido serve aos dois modos. No modo <c>Parts</c>, as partes vêm do navegador e concluem o upload. No
/// modo <c>Resumable</c>, o último bloco já criou o objeto: as partes ficam vazias, e a conclusão pergunta à sessão se
/// ela terminou e confere que o objeto criado por ela tem a chave e o tamanho registrados e ainda é o objeto atual da
/// chave.
/// </remarks>
public sealed class DirectUploadCompleteRequest
{
  #region Properties

  /// <summary>
  /// Chave (nome) do objeto, como na sessão.
  /// </summary>
  public required string Key { get; init; }

  /// <summary>
  /// Identificador do upload, como na sessão.
  /// </summary>
  public required string UploadId { get; init; }

  /// <summary>
  /// Tamanho do arquivo em bytes, como a aplicação registrou ao abrir a sessão.
  /// </summary>
  /// <remarks>
  /// Venha do registro da aplicação, e não do navegador: é o que impede um navegador de criar um objeto maior que o
  /// pedido. Um tamanho recebido diferente deste lança <c>Storage.UploadSizeMismatch</c>.
  /// </remarks>
  public required long Size { get; init; }

  /// <summary>
  /// Partes enviadas, com o número e o ETag de cada uma. Obrigatórias no modo <c>Parts</c>; ignoradas no modo
  /// <c>Resumable</c>.
  /// </summary>
  /// <remarks>
  /// Nos dois modos, uma parte informada passa pela mesma conferência: número menor que 1, ETag em branco ou número
  /// repetido lança <c>Storage.UploadPartsInvalid</c>.
  /// </remarks>
  public IReadOnlyList<UploadedPartDto> Parts { get; init; } = [];

  /// <summary>
  /// Bucket. Opcional: sem ele, vale o das opções.
  /// </summary>
  public string? Bucket { get; init; }

  #endregion
}
