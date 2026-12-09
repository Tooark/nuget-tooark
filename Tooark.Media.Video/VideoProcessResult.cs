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
