using System.Globalization;
using Tooark.Media.Video.Enums;
using Tooark.Media.Video.Internal;
using Tooark.Media.Video.Options;

namespace Tooark.Tests.Media.Video;

/// <summary>
/// Testes da montagem dos argumentos do ffprobe e do ffmpeg, sem os binários.
/// </summary>
public class FFmpegArgumentsTests
{
  // Um caminho de entrada com espaço, acento e caracteres que um shell interpretaria
  private static readonly string Entrada = OperatingSystem.IsWindows()
    ? @"C:\uploads\vídeo de teste; rm -rf $HOME & echo.mp4"
    : "/uploads/vídeo de teste; rm -rf $HOME & echo.mp4";

  // Duas versões, como o plano de um vídeo 1280x720
  private static readonly RenditionPlan[] Planos =
  [
    new("720p", 1280, 720, 2765),
    new("360p", 640, 360, 692),
  ];

  // O valor que vem depois de uma opção
  private static string Valor(IReadOnlyList<string> argumentos, string opcao, int ocorrencia = 0)
  {
    var indices = argumentos.Select((argumento, indice) => (argumento, indice)).Where(par => par.argumento == opcao).ToList();

    return argumentos[indices[ocorrencia].indice + 1];
  }

  // O demuxer sai do contêiner reconhecido pela assinatura, nunca do nome do arquivo
  [Theory]
  [InlineData(EVideoContainer.Mp4, "mov")]
  [InlineData(EVideoContainer.QuickTime, "mov")]
  [InlineData(EVideoContainer.WebM, "matroska")]
  [InlineData(EVideoContainer.Matroska, "matroska")]
  public void Demuxer_ShouldFollowTheContainer(EVideoContainer contêiner, string demuxer)
  {
    Assert.Equal(demuxer, FFmpegArguments.Demuxer(contêiner));
  }

  // A análise força o demuxer, só o protocolo de arquivo, e o caminho entra inteiro, num item só, com file:
  [Fact]
  public void Probe_ShouldForceTheDemuxerAndTheFileProtocol()
  {
    // Act
    var argumentos = FFmpegArguments.Probe(Entrada, EVideoContainer.WebM);

    // Assert
    Assert.Equal("file", Valor(argumentos, "-protocol_whitelist"));
    Assert.Equal("matroska", Valor(argumentos, "-format_whitelist"));
    Assert.Equal("matroska", Valor(argumentos, "-f"));
    Assert.Equal($"file:{Entrada}", Valor(argumentos, "-i"));
    Assert.Equal("json", Valor(argumentos, "-print_format"));
    Assert.Contains("-show_streams", argumentos);
    Assert.Contains("-show_format", argumentos);

    // As opções da entrada vêm antes do -i, como o ffprobe exige
    Assert.True(argumentos.ToList().IndexOf("-format_whitelist") < argumentos.ToList().IndexOf("-i"));
  }

  // A codificação decodifica uma vez, divide para cada versão e grava um MP4 por versão com as opções de cada uma
  [Fact]
  public void Encode_ShouldMapEveryRenditionToItsOwnMp4()
  {
    // Arrange
    var opcoes = new MediaVideoOptions();

    // Act
    var argumentos = FFmpegArguments.Encode(Entrada, EVideoContainer.QuickTime, Planos, ["720p.mp4", "360p.mp4"], opcoes, TimeSpan.FromSeconds(12.5));

    // Assert
    Assert.Equal("[0:v:0]split=2[s0][s1];[s0]scale=1280:720,setsar=1[v0];[s1]scale=640:360,setsar=1[v1]", Valor(argumentos, "-filter_complex"));
    Assert.Equal(["[v0]", "0:a:0?", "[v1]", "0:a:0?"], argumentos.Where((_, i) => i > 0 && argumentos[i - 1] == "-map"));
    Assert.Equal("2765k", Valor(argumentos, "-maxrate", 0));
    Assert.Equal("5530k", Valor(argumentos, "-bufsize", 0));
    Assert.Equal("692k", Valor(argumentos, "-maxrate", 1));
    Assert.Contains("file:720p.mp4", argumentos);
    Assert.True(argumentos.ToList().IndexOf("file:720p.mp4") < argumentos.ToList().IndexOf("file:360p.mp4"));
    Assert.Equal("veryfast", Valor(argumentos, "-preset"));
    Assert.Equal("23", Valor(argumentos, "-crf"));
    Assert.Equal("yuv420p", Valor(argumentos, "-pix_fmt"));
    Assert.Equal("expr:gte(t,n_forced*6)", Valor(argumentos, "-force_key_frames"));
    Assert.Equal("0", Valor(argumentos, "-sc_threshold"));
    Assert.Equal("60", Valor(argumentos, "-fpsmax"));
    Assert.Equal("12.5", Valor(argumentos, "-t"));
    Assert.Equal("-1", Valor(argumentos, "-map_metadata"));
    Assert.Equal("-1", Valor(argumentos, "-map_chapters"));
    Assert.Equal("+faststart", Valor(argumentos, "-movflags"));
    Assert.Equal("pipe:1", Valor(argumentos, "-progress"));
    Assert.Contains("-nostdin", argumentos);
    Assert.DoesNotContain("-threads", argumentos);
    Assert.Equal($"file:{Entrada}", Valor(argumentos, "-i"));
    Assert.Equal("mov", Valor(argumentos, "-format_whitelist"));
  }

  // Com uma versão só, não há divisão; com threads, a decodificação e cada versão recebem o número
  [Fact]
  public void Encode_ShouldSkipTheSplit_ForOneRendition_AndApplyThreads()
  {
    // Arrange
    var opcoes = new MediaVideoOptions { Threads = 2, Preset = "fast", Crf = 20, SegmentDurationSeconds = 4, MaxFrameRate = 30 };

    // Act
    var argumentos = FFmpegArguments.Encode(Entrada, EVideoContainer.Mp4, [Planos[0]], ["720p.mp4"], opcoes, TimeSpan.FromMinutes(30));

    // Assert
    Assert.Equal("[0:v:0]scale=1280:720,setsar=1[v0]", Valor(argumentos, "-filter_complex"));
    Assert.Equal(2, argumentos.Count(argumento => argumento == "-threads"));
    Assert.True(argumentos.ToList().IndexOf("-threads") < argumentos.ToList().IndexOf("-i"));
    Assert.Equal("fast", Valor(argumentos, "-preset"));
    Assert.Equal("20", Valor(argumentos, "-crf"));
    Assert.Equal("expr:gte(t,n_forced*4)", Valor(argumentos, "-force_key_frames"));
    Assert.Equal("30", Valor(argumentos, "-fpsmax"));
    Assert.Equal("1800", Valor(argumentos, "-t"));
  }

  // O HLS copia os MP4, com segmentos fMP4, a playlist principal e uma pasta por versão; sem áudio, o mapa não o cita
  [Theory]
  [InlineData(true, "v:0,a:0,name:720p v:1,a:1,name:360p", 4)]
  [InlineData(false, "v:0,name:720p v:1,name:360p", 2)]
  public void Package_ShouldCopyIntoCmafHls(bool audio, string mapa, int mapas)
  {
    // Act
    var argumentos = FFmpegArguments.Package(Planos, ["../720p.mp4", "../360p.mp4"], audio, 6);

    // Assert
    Assert.Equal(["file:../720p.mp4", "file:../360p.mp4"], argumentos.Where((_, i) => i > 0 && argumentos[i - 1] == "-i"));
    Assert.Equal(2, argumentos.Count(argumento => argumento == "-protocol_whitelist"));
    Assert.Equal(mapas, argumentos.Count(argumento => argumento == "-map"));
    Assert.Equal("copy", Valor(argumentos, "-c"));
    Assert.Equal("hls", Valor(argumentos, "-f", 2));
    Assert.Equal("fmp4", Valor(argumentos, "-hls_segment_type"));
    Assert.Equal("vod", Valor(argumentos, "-hls_playlist_type"));
    Assert.Equal("6", Valor(argumentos, "-hls_time"));
    Assert.Equal("master.m3u8", Valor(argumentos, "-master_pl_name"));
    Assert.Equal("%v/segment_%05d.m4s", Valor(argumentos, "-hls_segment_filename"));
    Assert.Equal(mapa, Valor(argumentos, "-var_stream_map"));
    Assert.Equal("%v/index.m3u8", argumentos[^1]);
  }

  // O pôster é um quadro, no tamanho da maior versão, sem metadados, em WebP ou JPEG
  [Theory]
  [InlineData(EVideoPoster.WebP, "libwebp", "webp", "poster.webp")]
  [InlineData(EVideoPoster.Jpeg, "mjpeg", "mjpeg", "poster.jpg")]
  public void Poster_ShouldExtractOneScaledFrame(EVideoPoster formato, string codificador, string muxer, string saida)
  {
    // Act
    var argumentos = FFmpegArguments.Poster(Entrada, EVideoContainer.Mp4, TimeSpan.FromSeconds(1.25), 1280, 720, formato, saida);

    // Assert
    Assert.Equal("1.25", Valor(argumentos, "-ss"));
    Assert.True(argumentos.ToList().IndexOf("-ss") < argumentos.ToList().IndexOf("-i"));
    Assert.Equal("1", Valor(argumentos, "-frames:v"));
    Assert.Equal("scale=1280:720,setsar=1", Valor(argumentos, "-vf"));
    Assert.Equal(codificador, Valor(argumentos, "-c:v"));
    Assert.Equal(muxer, Valor(argumentos, "-f", 1));
    Assert.Equal($"file:{saida}", argumentos[^1]);
    Assert.Equal("-1", Valor(argumentos, "-map_metadata"));
  }

  // Os números saem com ponto e sem separador de milhar, qualquer que seja a cultura da thread
  [Fact]
  public void Arguments_ShouldIgnoreTheCurrentCulture()
  {
    // Arrange
    var anterior = CultureInfo.CurrentCulture;
    CultureInfo.CurrentCulture = new CultureInfo("pt-BR");

    try
    {
      // Act
      var argumentos = FFmpegArguments.Encode(Entrada, EVideoContainer.Mp4, [new("2160p", 3840, 2160, 24883)], ["2160p.mp4"], new MediaVideoOptions(), TimeSpan.FromSeconds(1234.5));

      // Assert
      Assert.Equal("1234.5", Valor(argumentos, "-t"));
      Assert.Equal("24883k", Valor(argumentos, "-maxrate"));
      Assert.Equal("49766k", Valor(argumentos, "-bufsize"));
      Assert.Equal("0.5", FFmpegArguments.Seconds(TimeSpan.FromMilliseconds(500)));
    }
    finally
    {
      CultureInfo.CurrentCulture = anterior;
    }
  }

  // Uma duração negativa nunca vira argumento negativo
  [Fact]
  public void Seconds_ShouldNotBeNegative()
  {
    Assert.Equal("0", FFmpegArguments.Seconds(TimeSpan.FromSeconds(-3)));
  }
}
