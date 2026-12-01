using Tooark.Media.Video.Enums;

namespace Tooark.Media.Video;

/// <summary>
/// Pedido de processamento de um vídeo: as resoluções, as saídas (HLS e MP4) e o pôster.
/// </summary>
/// <remarks>
/// O pedido padrão gera 1080p, 720p, 480p e 360p (só as que não ampliam o original), em HLS e em MP4, e um pôster em
/// WebP.
/// </remarks>
public sealed class VideoProcessRequest
{
  #region Constants

  /// <summary>
  /// Menor resolução aceita, no lado menor do quadro: 144.
  /// </summary>
  public const int MinimumResolution = 144;

  /// <summary>
  /// Maior resolução aceita, no lado menor do quadro: 4320 (8K).
  /// </summary>
  public const int MaximumResolution = 4_320;

  /// <summary>
  /// Número máximo de resoluções num pedido: 8.
  /// </summary>
  public const int MaximumResolutions = 8;

  #endregion

  #region Properties

  /// <summary>
  /// Resoluções das versões, pelo lado menor do quadro, de 144 a 4320. Padrão: 1080, 720, 480 e 360.
  /// </summary>
  /// <remarks>
  /// <para>
  /// O lado menor é a altura de um vídeo deitado e a largura de um vídeo em pé: 720 gera 1280x720 de um vídeo 16:9
  /// deitado e 720x1280 do mesmo vídeo em pé. O outro lado segue a proporção do original, arredondado para par.
  /// </para>
  /// <para>
  /// Uma resolução acima da do original é descartada, porque ampliar só aumenta o arquivo. Se todas forem acima, sai uma
  /// versão só, na resolução do original. Até 8 resoluções, sem repetir.
  /// </para>
  /// </remarks>
  public IReadOnlyList<int> Resolutions { get; init; } = [1080, 720, 480, 360];

  /// <summary>
  /// Gera o HLS: uma playlist principal (<c>hls/master.m3u8</c>) com uma playlist e segmentos CMAF por versão. Padrão:
  /// true.
  /// </summary>
  /// <remarks>
  /// O player escolhe a versão pela banda disponível e troca no meio do vídeo. É o formato para assistir no navegador
  /// e no celular.
  /// </remarks>
  public bool Hls { get; init; } = true;

  /// <summary>
  /// Guarda um MP4 por versão (<c>720p.mp4</c>), com o índice no início, pronto para download ou para um player simples.
  /// Padrão: true.
  /// </summary>
  /// <remarks>
  /// Desligado, os MP4 ficam numa pasta de trabalho (<c>.tooark-work</c>, dentro da pasta de saída) só até o HLS ser
  /// montado, e são apagados. Se a pasta não puder ser apagada (um arquivo em uso), o resultado é entregue mesmo assim
  /// e ela fica.
  /// </remarks>
  public bool Mp4 { get; init; } = true;

  /// <summary>
  /// Formato do pôster. Padrão: <see cref="EVideoPoster.WebP"/>.
  /// </summary>
  public EVideoPoster Poster { get; init; } = EVideoPoster.WebP;

  /// <summary>
  /// Momento do vídeo de onde sai o pôster. Padrão: 10% da duração, ou o início quando a duração não é conhecida.
  /// </summary>
  /// <remarks>
  /// Um momento depois do fim do vídeo vira o último meio segundo. O começo de muitos vídeos é escuro ou uma
  /// transição, por isso o padrão não é o primeiro quadro.
  /// </remarks>
  public TimeSpan? PosterPosition { get; init; }

  #endregion
}
