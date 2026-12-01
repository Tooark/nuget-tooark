namespace Tooark.Media.Video.Enums;

/// <summary>
/// Etapa do processamento de um vídeo, informada no progresso.
/// </summary>
public enum EVideoStage
{
  /// <summary>
  /// Codificação das versões em H.264 (em HEVC na série HDR) e AAC: a etapa longa, com o percentual informado.
  /// </summary>
  Encoding = 0,

  /// <summary>
  /// Empacotamento em HLS, por cópia dos fluxos já codificados: segundos.
  /// </summary>
  Packaging = 1,

  /// <summary>
  /// Geração do pôster: segundos.
  /// </summary>
  Poster = 2,

  /// <summary>
  /// Processamento concluído.
  /// </summary>
  Completed = 3
}
