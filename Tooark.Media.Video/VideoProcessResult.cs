using Tooark.Media.Video.Enums;

namespace Tooark.Media.Video;

/// <summary>
/// Resultado do processamento de um vídeo: a análise do original, as versões, o HLS, o pôster e a lista de arquivos.
/// </summary>
/// <remarks>
/// Os caminhos são relativos à pasta de saída, com <c>/</c> como separador, para virarem chaves do storage:
/// <c>videos/123/hls/master.m3u8</c>.
/// </remarks>
public sealed class VideoProcessResult
{
  #region Properties

  /// <summary>
  /// A análise do original.
  /// </summary>
  public required VideoInfo Source { get; init; }

  /// <summary>
  /// Pasta de saída, com o caminho completo.
  /// </summary>
  public required string OutputDirectory { get; init; }

  /// <summary>
  /// Versões geradas, da maior para a menor: a série SDR, e depois a série HDR, quando há.
  /// </summary>
  public required IReadOnlyList<VideoRendition> Renditions { get; init; }

  /// <summary>
  /// Playlist principal do HLS (<c>hls/master.m3u8</c>), ou nula quando o HLS não foi pedido.
  /// </summary>
  public string? HlsMasterPlaylist { get; init; }

  /// <summary>
  /// O pôster, ou nulo quando não foi pedido.
  /// </summary>
  public VideoPoster? Poster { get; init; }

  /// <summary>
  /// Todos os arquivos gerados, com o caminho relativo, o tipo do conteúdo e o tamanho, para enviar a pasta inteira.
  /// </summary>
  public required IReadOnlyList<VideoOutputFile> Files { get; init; }

  #endregion
}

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
