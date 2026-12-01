using Tooark.Media.Video.Enums;

namespace Tooark.Media.Video;

/// <summary>
/// O que a análise do ffprobe mostra de um vídeo: contêiner, duração, dimensões de exibição, rotação e codecs.
/// </summary>
public sealed class VideoInfo
{
  #region Properties

  /// <summary>
  /// Contêiner, pela assinatura do conteúdo, e não pela extensão.
  /// </summary>
  public required EVideoContainer Container { get; init; }

  /// <summary>
  /// Duração declarada pelo contêiner, ou nulo quando ele não a declara.
  /// </summary>
  /// <remarks>
  /// Os vídeos gravados pelo <c>MediaRecorder</c> dos navegadores costumam vir em WebM sem duração. Sem ela, a saída é
  /// cortada no <c>MaxDurationSeconds</c> das opções.
  /// </remarks>
  public required TimeSpan? Duration { get; init; }

  /// <summary>
  /// Largura de exibição, em pixels, já com a rotação e a proporção do pixel aplicadas.
  /// </summary>
  /// <remarks>
  /// Um vídeo de celular em pé, gravado em 1920x1080 com rotação de 90 graus, tem largura 1080. Um 1440x1080 com pixel
  /// 4:3 (HDV) tem largura 1920, e as versões saem com pixel quadrado.
  /// </remarks>
  public required int Width { get; init; }

  /// <summary>
  /// Altura de exibição, em pixels, já com a rotação e a proporção do pixel aplicadas.
  /// </summary>
  public required int Height { get; init; }

  /// <summary>
  /// Rotação de exibição gravada no vídeo, em graus: 0, 90, 180 ou 270.
  /// </summary>
  /// <remarks>O FFmpeg aplica a rotação na codificação; as versões saem sem rotação e já de pé.</remarks>
  public required int Rotation { get; init; }

  /// <summary>
  /// Codec do vídeo, no nome do FFmpeg: <c>h264</c>, <c>hevc</c>, <c>vp9</c>, <c>av1</c>, entre outros.
  /// </summary>
  public required string VideoCodec { get; init; }

  /// <summary>
  /// Codec do áudio, no nome do FFmpeg (<c>aac</c>, <c>opus</c>), ou nulo quando o vídeo não tem áudio.
  /// </summary>
  public string? AudioCodec { get; init; }

  /// <summary>
  /// Indica se o vídeo tem áudio.
  /// </summary>
  public bool HasAudio => AudioCodec is not null;

  /// <summary>
  /// Faixa dinâmica do vídeo, pela transferência que ele declara: <see cref="EVideoDynamicRange.Pq"/> ou
  /// <see cref="EVideoDynamicRange.Hlg"/> num vídeo em HDR, e <see cref="EVideoDynamicRange.Sdr"/> nos demais.
  /// </summary>
  /// <remarks>
  /// Um vídeo em HDR tem os tons convertidos para SDR nas versões em H.264, e sai também numa série HDR quando o
  /// <c>HdrOutput</c> das opções está ligado.
  /// </remarks>
  public EVideoDynamicRange DynamicRange { get; init; }

  /// <summary>
  /// Quadros por segundo, ou nulo quando o contêiner não os informa.
  /// </summary>
  public double? FrameRate { get; init; }

  /// <summary>
  /// Taxa de bits total declarada, em bits por segundo, ou nula.
  /// </summary>
  public long? Bitrate { get; init; }

  /// <summary>
  /// Tamanho do arquivo, em bytes.
  /// </summary>
  public required long Length { get; init; }

  #endregion
}
