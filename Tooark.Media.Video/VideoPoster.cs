using Tooark.Media.Video.Enums;

namespace Tooark.Media.Video;

/// <summary>
/// O pôster do vídeo.
/// </summary>
public sealed class VideoPoster
{
  #region Properties

  /// <summary>
  /// Caminho relativo: <c>poster.webp</c> ou <c>poster.jpg</c>.
  /// </summary>
  public required string Path { get; init; }

  /// <summary>
  /// Formato.
  /// </summary>
  public required EVideoPoster Format { get; init; }

  /// <summary>
  /// Largura, em pixels, a da maior versão.
  /// </summary>
  public required int Width { get; init; }

  /// <summary>
  /// Altura, em pixels, a da maior versão.
  /// </summary>
  public required int Height { get; init; }

  #endregion
}
