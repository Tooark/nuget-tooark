namespace Tooark.Media.Video.Enums;

/// <summary>
/// Faixa dinâmica de um vídeo, pela função de transferência, com os nomes do atributo <c>VIDEO-RANGE</c> do HLS.
/// </summary>
public enum EVideoDynamicRange
{
  /// <summary>
  /// SDR, a faixa comum (BT.709 e afins): todo vídeo cuja transferência não é PQ nem HLG, inclusive o que não a declara.
  /// </summary>
  Sdr = 0,

  /// <summary>
  /// HDR com PQ (SMPTE ST 2084), a transferência do HDR10, do HDR10+ e da maior parte do Dolby Vision.
  /// </summary>
  Pq = 1,

  /// <summary>
  /// HDR com HLG (ARIB STD-B67), o HDR que o iPhone grava e o das transmissões de TV.
  /// </summary>
  Hlg = 2
}
