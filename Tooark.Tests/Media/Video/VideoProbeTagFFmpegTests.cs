using Microsoft.Extensions.DependencyInjection;
using Tooark.Media.Video.Injections;
using Tooark.Media.Video.Interfaces;

namespace Tooark.Tests.Media.Video;

/// <summary>
/// Testes da análise de um vídeo com textos enormes nos metadados, com o FFmpeg de verdade.
/// </summary>
[Collection("FFmpeg")]
[Trait("Category", "FFmpeg")]
public sealed class VideoProbeTagFFmpegTests : IDisposable
{
  // Pasta temporária do teste
  private readonly string _pasta = FFmpegDeTeste.Pasta();

  // Token de cancelamento do teste
  private static CancellationToken Token => TestContext.Current.CancellationToken;

  public void Dispose() => FFmpegDeTeste.Apagar(_pasta);

  // O texto do arquivo saía inteiro na análise, seis vezes maior por causa dos caracteres de controle, e ocupava centenas de
  // MB até a recusa: agora o ffprobe nem o imprime, e o vídeo é analisado como outro qualquer
  [Fact(Skip = FFmpegDeTeste.Motivo, SkipUnless = nameof(FFmpegDeTeste.Disponivel), SkipType = typeof(FFmpegDeTeste))]
  public async Task ProbeAsync_ShouldIgnoreTheTags_WhenTheyAreHuge()
  {
    // Arrange
    var servico = new ServiceCollection().AddTooarkMediaVideo().BuildServiceProvider().GetRequiredService<IVideoProcessor>();
    var video = Path.Combine(_pasta, "video.mp4");
    var textos = Path.Combine(_pasta, "textos.txt");
    var comTextos = Path.Combine(_pasta, "com-textos.mp4");
    FFmpegDeTeste.GerarVideo(video, 320, 240, 1);
    await File.WriteAllTextAsync(textos, $";FFMETADATA1\ncomment={new string('\u0001', 8 * 1024 * 1024)}\n", Token);
    FFmpegDeTeste.Executar("-hide_banner", "-nostdin", "-loglevel", "error", "-i", video, "-i", textos, "-map_metadata", "1", "-c", "copy", comTextos);

    // Act
    var esperado = await servico.ProbeAsync(video, Token);
    var info = await servico.ProbeAsync(comTextos, Token);

    // Assert
    Assert.True(info.Length > 8 * 1024 * 1024);
    Assert.Equal((esperado.Width, esperado.Height, esperado.Duration, esperado.VideoCodec, esperado.AudioCodec), (info.Width, info.Height, info.Duration, info.VideoCodec, info.AudioCodec));
  }
}
