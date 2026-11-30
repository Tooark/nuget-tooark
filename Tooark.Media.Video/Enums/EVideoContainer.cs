namespace Tooark.Media.Video.Enums;

/// <summary>
/// Contêiner de um vídeo aceito pelo pacote, reconhecido pela assinatura do conteúdo.
/// </summary>
/// <remarks>
/// O contêiner decide qual demuxer do FFmpeg lê o arquivo: MP4 e MOV pelo <c>mov</c>, WebM e MKV pelo
/// <c>matroska</c>. Nenhum outro demuxer é usado, nem para um arquivo que diz ser de outro tipo.
/// </remarks>
public enum EVideoContainer
{
  /// <summary>
  /// MP4 (ISO Base Media), o formato dos celulares Android e da maioria das câmeras. Nome nas opções: <c>mp4</c>.
  /// </summary>
  Mp4 = 0,

  /// <summary>
  /// QuickTime (MOV), o formato dos vídeos do iPhone. Nome nas opções: <c>mov</c>.
  /// </summary>
  QuickTime = 1,

  /// <summary>
  /// WebM, o formato gravado pelos navegadores (<c>MediaRecorder</c>). Nome nas opções: <c>webm</c>.
  /// </summary>
  WebM = 2,

  /// <summary>
  /// Matroska (MKV). Nome nas opções: <c>mkv</c>.
  /// </summary>
  Matroska = 3
}
