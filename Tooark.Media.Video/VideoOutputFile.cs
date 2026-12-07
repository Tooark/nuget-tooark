namespace Tooark.Media.Video;

/// <summary>
/// Um arquivo gerado, com o que o storage precisa para guardá-lo e servi-lo.
/// </summary>
public sealed class VideoOutputFile
{
  #region Properties

  /// <summary>
  /// Caminho relativo à pasta de saída, com <c>/</c> como separador.
  /// </summary>
  public required string Path { get; init; }

  /// <summary>
  /// Tipo do conteúdo para servir o arquivo: <c>application/vnd.apple.mpegurl</c> nas playlists,
  /// <c>video/iso.segment</c> nos segmentos, <c>video/mp4</c> nos MP4 e nos segmentos de inicialização, e o tipo da
  /// imagem no pôster.
  /// </summary>
  public required string ContentType { get; init; }

  /// <summary>
  /// Tamanho, em bytes.
  /// </summary>
  public required long Length { get; init; }

  #endregion
}
