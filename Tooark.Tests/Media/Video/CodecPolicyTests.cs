using Tooark.Media.Video.Internal;

namespace Tooark.Tests.Media.Video;

/// <summary>
/// Testes da política de codecs: os decodificadores liberados e a leitura da recusa do FFmpeg.
/// </summary>
public class CodecPolicyTests
{
  // A recusa do FFmpeg traz o decodificador; o de um codec conhecido volta pelo nome do codec, e o PCM, pelo formato
  [Theory]
  [InlineData("[srt @ 000001ecbf2f5bc0] Codec (srt) not on whitelist 'h264,aac'", "srt")]
  [InlineData("The process ffprobe exited with code 1.\n[mp3float @ 0x55] Codec (mp3float) not on whitelist 'h264,aac'", "mp3")]
  [InlineData("[libdav1d @ 0x1] Codec (libdav1d) not on whitelist 'h264'", "av1")]
  [InlineData("[aac_fixed @ 0x1] Codec (aac_fixed) not on whitelist 'h264'", "aac")]
  [InlineData("[pcm_s24le @ 0x1] Codec (pcm_s24le) not on whitelist 'h264'", "pcm_s24le")]
  [InlineData("[png @ 0x1] Codec (png) not on whitelist 'h264'\n    Last message repeated 1 times", "png")]
  public void Refused_ShouldReadTheDecoder(string saida, string esperado)
  {
    Assert.Equal(esperado, CodecPolicy.Refused(saida));
  }

  // Outra falha do ffprobe não é recusa de codec
  [Theory]
  [InlineData("The process ffprobe exited with code 1.\nfile:/tmp/a.mp4: Invalid data found when processing input")]
  [InlineData("")]
  [InlineData("Codec (a b) not on whitelist")]
  public void Refused_ShouldIgnoreOtherFailures(string saida)
  {
    Assert.Null(CodecPolicy.Refused(saida));
  }
}
