using Tooark.Media.Video.Enums;

namespace Tooark.Media.Video;

/// <summary>
/// Uma versão do vídeo numa resolução.
/// </summary>
public sealed class VideoRendition
{
  #region Properties

  /// <summary>
  /// Nome da versão, pela resolução: <c>1080p</c>, <c>720p</c>; na série HDR, com <c>-hdr</c>: <c>1080p-hdr</c>.
  /// </summary>
  public required string Name { get; init; }

  /// <summary>
  /// Faixa dinâmica da versão: <see cref="EVideoDynamicRange.Sdr"/> na série em H.264, e a do original
  /// (<see cref="EVideoDynamicRange.Pq"/> ou <see cref="EVideoDynamicRange.Hlg"/>) na série HDR.
  /// </summary>
  public EVideoDynamicRange DynamicRange { get; init; }

  /// <summary>
  /// Codec do vídeo da versão, no nome do FFmpeg: <c>h264</c> na série SDR e <c>hevc</c> na série HDR.
  /// </summary>
  public string VideoCodec { get; init; } = "h264";

  /// <summary>
  /// Largura, em pixels, sempre par.
  /// </summary>
  public required int Width { get; init; }

  /// <summary>
  /// Altura, em pixels, sempre par.
  /// </summary>
  public required int Height { get; init; }

  /// <summary>
  /// Teto da taxa de bits do vídeo, em kbit/s.
  /// </summary>
  public required int MaxBitrateKbps { get; init; }

  /// <summary>
  /// MP4 da versão (<c>720p.mp4</c>), ou nulo quando o MP4 não foi pedido.
  /// </summary>
  public string? Mp4 { get; init; }

  /// <summary>
  /// Playlist HLS da versão (<c>hls/720p/index.m3u8</c>), ou nula quando o HLS não foi pedido.
  /// </summary>
  public string? HlsPlaylist { get; init; }

  #endregion
}
