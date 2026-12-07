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
  /// Tipo MIME do arquivo: o mesmo valor de <see cref="ContentType"/>.
  /// </summary>
  /// <remarks>
  /// Tem o nome usado pelo <c>MimeType</c> das variantes do <c>Tooark.Media.Image</c> e pelo
  /// <c>FileSignature.GetMimeType</c> da <c>Tooark.Utils</c>.
  /// </remarks>
  public string MimeType => ContentType;

  /// <summary>
  /// Tamanho, em bytes.
  /// </summary>
  public required long Length { get; init; }

  #endregion
}
