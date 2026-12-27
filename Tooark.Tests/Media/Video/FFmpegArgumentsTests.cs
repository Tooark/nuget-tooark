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

  // As mesmas versões na série HDR, com HLG
  private static readonly RenditionPlan[] PlanosHdr =
  [
    new("720p-hdr", 1280, 720, 2765, EVideoDynamicRange.Hlg),
    new("360p-hdr", 640, 360, 692, EVideoDynamicRange.Hlg),
  ];

  // Decodificadores liberados nos testes
  private const string Lista = "h264,aac";

  // O primeiro fluxo de vídeo, o que a análise escolhe num arquivo com um só vídeo
  private const string PrimeiroVideo = "0:v:0";

  // Um original em HDR com HLG, como o do iPhone
  private static readonly VideoColor Hlg = VideoColor.From("arib-std-b67", "bt2020", "bt2020nc", "tv");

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
    var argumentos = FFmpegArguments.Probe(Entrada, EVideoContainer.WebM, Lista);

    // Assert
    Assert.Equal(Lista, Valor(argumentos, "-codec_whitelist"));
    Assert.Equal("file", Valor(argumentos, "-protocol_whitelist"));
    Assert.Equal("matroska", Valor(argumentos, "-format_whitelist"));
    Assert.Equal("matroska", Valor(argumentos, "-f"));
    Assert.Equal($"file:{Entrada}", Valor(argumentos, "-i"));
    Assert.Equal("json", Valor(argumentos, "-print_format"));
    Assert.Equal(FFmpegArguments.ProbeEntries, Valor(argumentos, "-show_entries"));

    // Pedidos inteiros, o formato e os fluxos trariam os textos do arquivo, que não têm limite de tamanho
    Assert.DoesNotContain("-show_streams", argumentos);
    Assert.DoesNotContain("-show_format", argumentos);

    // As opções da entrada vêm antes do -i, como o ffprobe exige
    Assert.True(argumentos.ToList().IndexOf("-format_whitelist") < argumentos.ToList().IndexOf("-i"));
    Assert.True(argumentos.ToList().IndexOf("-codec_whitelist") < argumentos.ToList().IndexOf("-i"));
  }

  // A análise só pede seções que o ffprobe conhece desde a 4.4, a do Ubuntu 22.04: com um nome desconhecido, ele recusa todo
  // vídeo, e o stream_side_data só existe a partir da 5.1
  [Fact]
  public void ProbeEntries_ShouldAskOnlyForSectionsOfOldVersions()
  {
    // Act
    var secoes = FFmpegArguments.ProbeEntries.Split(':').Select(secao => secao.Split('=')[0]);

    // Assert
    Assert.Equal(["format", "stream", "stream_disposition", "stream_side_data_list", "stream_tags"], secoes);
  }

  // A codificação decodifica uma vez, divide para cada versão e grava um MP4 por versão com as opções de cada uma
  [Fact]
  public void Encode_ShouldMapEveryRenditionToItsOwnMp4()
  {
    // Arrange
    var opcoes = new MediaVideoOptions();

    // Act
    var argumentos = FFmpegArguments.Encode(Entrada, EVideoContainer.QuickTime, Planos, ["720p.mp4", "360p.mp4"], opcoes, TimeSpan.FromSeconds(12.5), Lista, VideoColor.Sdr, PrimeiroVideo);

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
    Assert.Equal(Lista, Valor(argumentos, "-codec_whitelist"));
    Assert.Equal("libx264", Valor(argumentos, "-c:v"));
    Assert.DoesNotContain("-color_trc", argumentos);
  }

  // Com uma versão só, não há divisão; com threads, a decodificação e cada versão recebem o número; o preset sai na
  // forma do libx264, sem os espaços e em minúsculas
  [Fact]
  public void Encode_ShouldSkipTheSplit_ForOneRendition_AndApplyThreads()
  {
    // Arrange
    var opcoes = new MediaVideoOptions { Threads = 2, Preset = " Fast ", Crf = 20, SegmentDurationSeconds = 4, MaxFrameRate = 30 };

    // Act
    var argumentos = FFmpegArguments.Encode(Entrada, EVideoContainer.Mp4, [Planos[0]], ["720p.mp4"], opcoes, TimeSpan.FromMinutes(30), Lista, VideoColor.Sdr, PrimeiroVideo);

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
    Assert.Equal([FFmpegArguments.PackageWhitelist, FFmpegArguments.PackageWhitelist], argumentos.Where((_, i) => i > 0 && argumentos[i - 1] == "-codec_whitelist"));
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
    var argumentos = FFmpegArguments.Poster(Entrada, EVideoContainer.Mp4, TimeSpan.FromSeconds(1.25), 1280, 720, formato, saida, Lista, VideoColor.Sdr, PrimeiroVideo);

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
  [Trait("Category", "Icu")]
  public void Arguments_ShouldIgnoreTheCurrentCulture()
  {
    // Arrange
    var anterior = CultureInfo.CurrentCulture;
    CultureInfo.CurrentCulture = new CultureInfo("pt-BR");

    try
    {
      // Act
      var argumentos = FFmpegArguments.Encode(Entrada, EVideoContainer.Mp4, [new("2160p", 3840, 2160, 24883)], ["2160p.mp4"], new MediaVideoOptions(), TimeSpan.FromSeconds(1234.5), Lista, VideoColor.Sdr, PrimeiroVideo);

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

  // De um original em HDR, a série SDR reduz para a maior versão, converte os tons e sai marcada como BT.709
  [Fact]
  public void Encode_ShouldToneMapTheSdrSeries_FromAnHdrSource()
  {
    // Act
    var argumentos = FFmpegArguments.Encode(Entrada, EVideoContainer.QuickTime, Planos, ["720p.mp4", "360p.mp4"], new MediaVideoOptions(), TimeSpan.FromSeconds(10), Lista, Hlg, PrimeiroVideo);

    // Assert
    Assert.Equal(
      $"[0:v:0]scale=1280:720,{FFmpegArguments.ToneMap(Hlg)},split=2[s0][s1];[s0]scale=1280:720,setsar=1[v0];[s1]scale=640:360,setsar=1[v1]",
      Valor(argumentos, "-filter_complex"));
    Assert.Equal("libx264", Valor(argumentos, "-c:v"));
    Assert.Equal("yuv420p", Valor(argumentos, "-pix_fmt"));
    Assert.Equal("bt709", Valor(argumentos, "-color_primaries"));
    Assert.Equal("bt709", Valor(argumentos, "-color_trc"));
    Assert.Equal("bt709", Valor(argumentos, "-colorspace"));
    Assert.DoesNotContain("libx265", argumentos);
  }

  // Com uma versão só, a conversão já reduz para o tamanho dela, sem outra escala
  [Fact]
  public void FilterGraph_ShouldNotScaleTwice_ForOneToneMappedRendition()
  {
    Assert.Equal($"[0:v:0]scale=1280:720,{FFmpegArguments.ToneMap(Hlg)},setsar=1[v0]", FFmpegArguments.FilterGraph([Planos[0]], FFmpegArguments.ToneMap(Hlg), PrimeiroVideo));
  }

  // A série HDR sai em HEVC Main 10 com hvc1, as cores do original, 10 bits e segmentos independentes
  [Fact]
  public void Encode_ShouldEncodeTheHdrSeriesInHevc()
  {
    // Arrange
    var opcoes = new MediaVideoOptions { HdrOutput = true, HdrCrf = 26, Preset = "fast" };

    // Act
    var argumentos = FFmpegArguments.Encode(Entrada, EVideoContainer.QuickTime, PlanosHdr, ["720p-hdr.mp4", "360p-hdr.mp4"], opcoes, TimeSpan.FromSeconds(10), Lista, Hlg, PrimeiroVideo);

    // Assert
    Assert.Equal(
      "[0:v:0]split=2[s0][s1];[s0]scale=1280:720,setsar=1,format=yuv420p10le[v0];[s1]scale=640:360,setsar=1,format=yuv420p10le[v1]",
      Valor(argumentos, "-filter_complex"));
    Assert.Equal(["libx265", "libx265"], argumentos.Where((_, i) => i > 0 && argumentos[i - 1] == "-c:v"));
    Assert.Equal("fast", Valor(argumentos, "-preset"));
    Assert.Equal("26", Valor(argumentos, "-crf"));
    Assert.Equal("main10", Valor(argumentos, "-profile:v"));
    Assert.Equal("yuv420p10le", Valor(argumentos, "-pix_fmt"));
    Assert.Equal("hvc1", Valor(argumentos, "-tag:v"));
    Assert.Equal("bt2020", Valor(argumentos, "-color_primaries"));
    Assert.Equal("arib-std-b67", Valor(argumentos, "-color_trc"));
    Assert.Equal("bt2020nc", Valor(argumentos, "-colorspace"));
    Assert.Equal(FFmpegArguments.HevcParameters, Valor(argumentos, "-x265-params"));
    Assert.Equal("expr:gte(t,n_forced*6)", Valor(argumentos, "-force_key_frames"));
    Assert.Equal("2765k", Valor(argumentos, "-maxrate"));
    Assert.DoesNotContain("-sc_threshold", argumentos);
    Assert.DoesNotContain("zscale", Valor(argumentos, "-filter_complex"));
  }

  // A conversão usa a transferência, as primárias, a matriz e a faixa do original, todas de uma lista fixa
  [Theory]
  [InlineData("smpte2084", "bt2020", "bt2020nc", "tv", "zscale=tin=smpte2084:pin=bt2020:min=bt2020nc:rin=tv:")]
  [InlineData("arib-std-b67", "smpte432", "bt2020c", "pc", "zscale=tin=arib-std-b67:pin=smpte432:min=bt2020c:rin=pc:")]
  [InlineData("smpte2084", null, null, null, "zscale=tin=smpte2084:pin=bt2020:min=bt2020nc:rin=tv:")]
  [InlineData("smpte2084", "bt2020,x=1", "bt2020nc:a", "tv;", "zscale=tin=smpte2084:pin=bt2020:min=bt2020nc:rin=tv:")]
  public void ToneMap_ShouldUseTheSourceColors(string transferencia, string? primarias, string? matriz, string? faixa, string inicio)
  {
    // Act
    var cadeia = FFmpegArguments.ToneMap(VideoColor.From(transferencia, primarias, matriz, faixa));

    // Assert
    Assert.StartsWith(inicio, cadeia);
    Assert.EndsWith("t=linear:npl=100,format=gbrpf32le,zscale=p=bt709,tonemap=tonemap=hable:desat=0,zscale=t=bt709:m=bt709:r=tv,format=yuv420p", cadeia);
  }

  // O pôster de um original em HDR também tem os tons convertidos
  [Fact]
  public void Poster_ShouldToneMap_FromAnHdrSource()
  {
    // Act
    var argumentos = FFmpegArguments.Poster(Entrada, EVideoContainer.Mp4, TimeSpan.Zero, 1280, 720, EVideoPoster.Jpeg, "poster.jpg", Lista, Hlg, PrimeiroVideo);

    // Assert
    Assert.Equal($"scale=1280:720,{FFmpegArguments.ToneMap(Hlg)},setsar=1", Valor(argumentos, "-vf"));
    Assert.Equal(Lista, Valor(argumentos, "-codec_whitelist"));
  }

  // A codificação e o pôster leem o fluxo que a análise escolheu, e não o primeiro vídeo do arquivo
  [Fact]
  public void EncodeAndPoster_ShouldReadTheChosenStream()
  {
    // Act
    var codificacao = FFmpegArguments.Encode(Entrada, EVideoContainer.Mp4, Planos, ["720p.mp4", "360p.mp4"], new MediaVideoOptions(), TimeSpan.FromSeconds(10), Lista, VideoColor.Sdr, "0:2");
    var convertida = FFmpegArguments.Encode(Entrada, EVideoContainer.Mp4, [Planos[0]], ["720p.mp4"], new MediaVideoOptions(), TimeSpan.FromSeconds(10), Lista, Hlg, "0:2");
    var poster = FFmpegArguments.Poster(Entrada, EVideoContainer.Mp4, TimeSpan.Zero, 1280, 720, EVideoPoster.Jpeg, "poster.jpg", Lista, VideoColor.Sdr, "0:2");

    // Assert
    Assert.StartsWith("[0:2]split=2", Valor(codificacao, "-filter_complex"));
    Assert.StartsWith("[0:2]scale=1280:720,zscale=", Valor(convertida, "-filter_complex"));
    Assert.Equal("0:2", Valor(poster, "-map"));
  }

  // Uma duração negativa nunca vira argumento negativo
  [Fact]
  public void Seconds_ShouldNotBeNegative()
  {
    Assert.Equal("0", FFmpegArguments.Seconds(TimeSpan.FromSeconds(-3)));
  }
}
