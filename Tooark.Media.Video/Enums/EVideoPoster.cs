namespace Tooark.Media.Video.Enums;

/// <summary>
/// Formato do pôster, a imagem que o player mostra antes de o vídeo começar.
/// </summary>
public enum EVideoPoster
{
  /// <summary>
  /// WebP (<c>poster.webp</c>), bem menor que o JPEG. Padrão. Precisa de um FFmpeg com o codificador <c>libwebp</c>.
  /// </summary>
  WebP = 0,

  /// <summary>
  /// JPEG (<c>poster.jpg</c>), com o codificador <c>mjpeg</c>, que todo FFmpeg tem.
  /// </summary>
  Jpeg = 1,

  /// <summary>
  /// Sem pôster.
  /// </summary>
  None = 2
}
