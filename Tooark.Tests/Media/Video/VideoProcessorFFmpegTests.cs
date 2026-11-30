using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Tooark.Exceptions;
using Tooark.Media.Video;
using Tooark.Media.Video.Enums;
using Tooark.Media.Video.Injections;
using Tooark.Media.Video.Interfaces;
using Tooark.Media.Video.Options;
using Tooark.Tests.Utils;
using Tooark.Utils;
using Tooark.Utils.Enums;
using static Tooark.Tests.Media.Video.VideoProcessorValidationTests;

namespace Tooark.Tests.Media.Video;

/// <summary>
/// Testes do processamento de vídeos com o FFmpeg de verdade, sobre vídeos pequenos gerados na hora.
/// </summary>
/// <remarks>
/// Só rodam com o FFmpeg disponível (<see cref="FFmpegDeTeste"/>); sem ele, aparecem como ignorados. Ficam na coleção
/// sem paralelismo, porque a codificação ocupa a CPU.
/// </remarks>
[Collection("FFmpeg")]
[Trait("Category", "FFmpeg")]
public sealed class VideoProcessorFFmpegTests : IDisposable
{
  // Pasta temporária do teste
  private readonly string _pasta = FFmpegDeTeste.Pasta();

  // Token de cancelamento do teste
  private static CancellationToken Token => TestContext.Current.CancellationToken;

  public void Dispose() => FFmpegDeTeste.Apagar(_pasta);

  // Monta o serviço com as opções do teste
  private static IVideoProcessor Servico(Action<MediaVideoOptions>? configure = null) =>
    new ServiceCollection().AddTooarkMediaVideo(configure).BuildServiceProvider().GetRequiredService<IVideoProcessor>();

  // Gera um vídeo na pasta do teste
  private string Video(string nome, int largura, int altura, double segundos, bool audio = true)
  {
    var caminho = Path.Combine(_pasta, nome);
    FFmpegDeTeste.GerarVideo(caminho, largura, altura, segundos, audio);

    return caminho;
  }

  // Lê as tags de metadados do formato de um arquivo gerado
  private static Dictionary<string, string> Tags(string arquivo)
  {
    var json = FFmpegDeTeste.Analisar("-v", "error", "-print_format", "json", "-show_format", arquivo);
    using var documento = JsonDocument.Parse(json);

    return documento.RootElement.GetProperty("format").TryGetProperty("tags", out var tags)
      ? tags.EnumerateObject().ToDictionary(tag => tag.Name, tag => tag.Value.GetString() ?? string.Empty)
      : [];
  }

  // A conferência dos binários passa com o FFmpeg instalado
  [Fact(Skip = FFmpegDeTeste.Motivo, SkipUnless = nameof(FFmpegDeTeste.Disponivel), SkipType = typeof(FFmpegDeTeste))]
  public async Task EnsureAvailableAsync_ShouldSucceed()
  {
    await Servico().EnsureAvailableAsync(Token);
  }

  // A análise lê o contêiner, a duração, as dimensões e os codecs
  [Fact(Skip = FFmpegDeTeste.Motivo, SkipUnless = nameof(FFmpegDeTeste.Disponivel), SkipType = typeof(FFmpegDeTeste))]
  public async Task ProbeAsync_ShouldReadTheVideo()
  {
    // Arrange
    var entrada = Video("entrada.mp4", 320, 240, 1);

    // Act
    var info = await Servico().ProbeAsync(entrada, Token);

    // Assert
    Assert.Equal(EVideoContainer.Mp4, info.Container);
    Assert.Equal((320, 240, 0), (info.Width, info.Height, info.Rotation));
    Assert.Equal(("h264", "aac"), (info.VideoCodec, info.AudioCodec));
    Assert.True(info.HasAudio);
    Assert.InRange(info.Duration!.Value.TotalSeconds, 0.9, 1.2);
    Assert.Equal(30, info.FrameRate!.Value, 0);
    Assert.Equal(new FileInfo(entrada).Length, info.Length);
  }

  // A rotação gravada pelo celular troca a largura pela altura
  [Fact(Skip = FFmpegDeTeste.Motivo, SkipUnless = nameof(FFmpegDeTeste.Disponivel), SkipType = typeof(FFmpegDeTeste))]
  public async Task ProbeAsync_ShouldSwapDimensions_ForRotatedVideos()
  {
    // Arrange
    var deitado = Video("deitado.mp4", 320, 240, 1);
    var empe = Path.Combine(_pasta, "empe.mov");
    FFmpegDeTeste.Girar(deitado, empe, 90);

    // Act
    var info = await Servico().ProbeAsync(empe, Token);

    // Assert
    Assert.Equal(EVideoContainer.QuickTime, info.Container);
    Assert.Equal(90, info.Rotation % 180);
    Assert.Equal((240, 320), (info.Width, info.Height));
  }

  // O vídeo em pé sai de pé: a rotação é aplicada na codificação, e a versão não guarda rotação
  [Fact(Skip = FFmpegDeTeste.Motivo, SkipUnless = nameof(FFmpegDeTeste.Disponivel), SkipType = typeof(FFmpegDeTeste))]
  public async Task ProcessAsync_ShouldApplyTheRotation()
  {
    // Arrange
    var deitado = Video("deitado.mp4", 320, 240, 1);
    var empe = Path.Combine(_pasta, "empe.mov");
    FFmpegDeTeste.Girar(deitado, empe, 90);
    var saida = Path.Combine(_pasta, "saida");

    // Act
    var resultado = await Servico().ProcessAsync(empe, saida, new VideoProcessRequest { Hls = false }, cancellationToken: Token);

    // Assert
    Assert.Equal(("240p", 240, 320), (resultado.Renditions[0].Name, resultado.Renditions[0].Width, resultado.Renditions[0].Height));
    Assert.Equal((240, 320), (resultado.Poster!.Width, resultado.Poster.Height));

    var versao = await Servico().ProbeAsync(Path.Combine(saida, "240p.mp4"), Token);
    Assert.Equal((240, 320, 0), (versao.Width, versao.Height, versao.Rotation));
  }

  // O pedido padrão gera o MP4, o HLS com a playlist principal e o pôster, sem os metadados do original
  [Fact(Skip = FFmpegDeTeste.Motivo, SkipUnless = nameof(FFmpegDeTeste.Disponivel), SkipType = typeof(FFmpegDeTeste))]
  public async Task ProcessAsync_ShouldGenerateMp4HlsAndPoster()
  {
    // Arrange
    var entrada = Video("entrada.mp4", 320, 240, 2);
    var saida = Path.Combine(_pasta, "saida");
    var progresso = new List<VideoProgress>();

    // Act
    var resultado = await Servico(options => options.SegmentDurationSeconds = 1)
      .ProcessAsync(entrada, saida, progress: new ProgressoSincrono(progresso.Add), cancellationToken: Token);

    // Assert: uma versão só, porque todas as padrão ampliariam
    var versao = Assert.Single(resultado.Renditions);
    Assert.Equal(("240p", 320, 240), (versao.Name, versao.Width, versao.Height));
    Assert.Equal("240p.mp4", versao.Mp4);
    Assert.Equal("hls/240p/index.m3u8", versao.HlsPlaylist);
    Assert.Equal("hls/master.m3u8", resultado.HlsMasterPlaylist);
    Assert.Equal(Path.GetFullPath(saida), resultado.OutputDirectory);

    Assert.Equal(EFileFormat.Mp4, FileSignature.Detect(File.ReadAllBytes(Path.Combine(saida, "240p.mp4"))));
    Assert.Equal(EFileFormat.WebP, FileSignature.Detect(File.ReadAllBytes(Path.Combine(saida, "poster.webp"))));
    Assert.Equal(("poster.webp", 320, 240), (resultado.Poster!.Path, resultado.Poster.Width, resultado.Poster.Height));

    var master = File.ReadAllText(Path.Combine(saida, "hls", "master.m3u8"));
    Assert.Contains("#EXT-X-STREAM-INF", master, StringComparison.Ordinal);
    Assert.Contains("RESOLUTION=320x240", master, StringComparison.Ordinal);
    Assert.Contains("240p/index.m3u8", master, StringComparison.Ordinal);

    var playlist = File.ReadAllText(Path.Combine(saida, "hls", "240p", "index.m3u8"));
    Assert.Contains("#EXT-X-MAP:URI=", playlist, StringComparison.Ordinal);
    Assert.Contains(".m4s", playlist, StringComparison.Ordinal);
    Assert.Contains("#EXT-X-ENDLIST", playlist, StringComparison.Ordinal);

    // A lista de arquivos cobre tudo o que está na pasta, com o tipo de cada um
    Assert.Equal(
      Directory.EnumerateFiles(saida, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(saida, f).Replace('\\', '/')).Order(StringComparer.Ordinal),
      resultado.Files.Select(f => f.Path));
    Assert.Contains(resultado.Files, f => f.Path.EndsWith(".m4s", StringComparison.Ordinal) && f.ContentType == "video/iso.segment");
    Assert.All(resultado.Files, f => Assert.True(f.Length > 0, f.Path));

    // A localização gravada no original não chega às versões
    Assert.True(Tags(entrada).ContainsKey("location"));
    Assert.False(Tags(Path.Combine(saida, "240p.mp4")).ContainsKey("location"));

    // O progresso passa pelas etapas e termina em 100%
    Assert.Equal(EVideoStage.Encoding, progresso[0].Stage);
    Assert.Contains(progresso, p => p.Stage == EVideoStage.Packaging);
    Assert.Contains(progresso, p => p.Stage == EVideoStage.Poster);
    Assert.Equal((EVideoStage.Completed, 100.0), (progresso[^1].Stage, progresso[^1].Percent!.Value));
  }

  // Várias resoluções, da maior para a menor, com dimensões pares e sem ampliar
  [Fact(Skip = FFmpegDeTeste.Motivo, SkipUnless = nameof(FFmpegDeTeste.Disponivel), SkipType = typeof(FFmpegDeTeste))]
  public async Task ProcessAsync_ShouldGenerateEveryRendition()
  {
    // Arrange
    var entrada = Video("entrada.mp4", 640, 360, 1);
    var saida = Path.Combine(_pasta, "saida");
    var pedido = new VideoProcessRequest { Resolutions = [1080, 360, 240, 144], Poster = EVideoPoster.Jpeg };

    // Act
    var resultado = await Servico().ProcessAsync(entrada, saida, pedido, cancellationToken: Token);

    // Assert
    Assert.Equal([("360p", 640, 360), ("240p", 426, 240), ("144p", 256, 144)], resultado.Renditions.Select(r => (r.Name, r.Width, r.Height)));

    foreach (var versao in resultado.Renditions)
    {
      var info = await Servico().ProbeAsync(Path.Combine(saida, versao.Mp4!), Token);
      Assert.Equal((versao.Width, versao.Height), (info.Width, info.Height));
    }

    Assert.Equal(EFileFormat.Jpeg, FileSignature.Detect(File.ReadAllBytes(Path.Combine(saida, "poster.jpg"))));
    Assert.Equal(3, File.ReadAllText(Path.Combine(saida, "hls", "master.m3u8")).Split("#EXT-X-STREAM-INF").Length - 1);
  }

  // Só o HLS: os MP4 de trabalho saem no fim; um vídeo sem áudio também empacota
  [Fact(Skip = FFmpegDeTeste.Motivo, SkipUnless = nameof(FFmpegDeTeste.Disponivel), SkipType = typeof(FFmpegDeTeste))]
  public async Task ProcessAsync_ShouldKeepOnlyHls_WhenMp4IsOff()
  {
    // Arrange
    var entrada = Video("mudo.mp4", 320, 240, 1, audio: false);
    var saida = Path.Combine(_pasta, "saida");

    // Act
    var resultado = await Servico().ProcessAsync(entrada, saida, new VideoProcessRequest { Mp4 = false, Poster = EVideoPoster.None }, cancellationToken: Token);

    // Assert
    Assert.False(resultado.Source.HasAudio);
    Assert.Null(resultado.Renditions[0].Mp4);
    Assert.Null(resultado.Poster);
    Assert.False(Directory.Exists(Path.Combine(saida, ".tooark-work")));
    Assert.Empty(Directory.EnumerateFiles(saida, "*.mp4", SearchOption.TopDirectoryOnly));
    Assert.True(File.Exists(Path.Combine(saida, "hls", "master.m3u8")));
    Assert.DoesNotContain("mp4a", File.ReadAllText(Path.Combine(saida, "hls", "master.m3u8")), StringComparison.Ordinal);
  }

  // Só o MP4, sem HLS
  [Fact(Skip = FFmpegDeTeste.Motivo, SkipUnless = nameof(FFmpegDeTeste.Disponivel), SkipType = typeof(FFmpegDeTeste))]
  public async Task ProcessAsync_ShouldKeepOnlyMp4_WhenHlsIsOff()
  {
    // Arrange
    var entrada = Video("entrada.mp4", 320, 240, 1);
    var saida = Path.Combine(_pasta, "saida");

    // Act
    var resultado = await Servico().ProcessAsync(entrada, saida, new VideoProcessRequest { Hls = false, Poster = EVideoPoster.None }, cancellationToken: Token);

    // Assert
    Assert.Null(resultado.HlsMasterPlaylist);
    Assert.Null(resultado.Renditions[0].HlsPlaylist);
    Assert.False(Directory.Exists(Path.Combine(saida, "hls")));
    Assert.Equal(["240p.mp4"], resultado.Files.Select(f => f.Path));
  }

  // A pasta de saída com conteúdo é recusada, e nada dela é apagado
  [Fact(Skip = FFmpegDeTeste.Motivo, SkipUnless = nameof(FFmpegDeTeste.Disponivel), SkipType = typeof(FFmpegDeTeste))]
  public async Task ProcessAsync_ShouldRejectANonEmptyOutputDirectory()
  {
    // Arrange
    var entrada = Video("entrada.mp4", 320, 240, 1);
    var saida = Path.Combine(_pasta, "saida");
    Directory.CreateDirectory(saida);
    var existente = Path.Combine(saida, "importante.txt");
    File.WriteAllText(existente, "não apagar");

    // Act
    var excecao = await Assert.ThrowsAsync<InternalServerErrorException>(() => Servico().ProcessAsync(entrada, saida, cancellationToken: Token));

    // Assert
    Assert.Equal("Media.Video.OutputDirectoryNotEmpty", excecao.Message);
    Assert.True(File.Exists(existente));
  }

  // A duração e as dimensões são conferidas na análise, antes da codificação
  [Fact(Skip = FFmpegDeTeste.Motivo, SkipUnless = nameof(FFmpegDeTeste.Disponivel), SkipType = typeof(FFmpegDeTeste))]
  public async Task ProbeAsync_ShouldApplyTheLimits()
  {
    // Arrange
    var entrada = Video("entrada.mp4", 320, 240, 2);

    // Act
    var duracao = await Assert.ThrowsAsync<UnprocessableEntityException>(() => Servico(options => options.MaxDurationSeconds = 1).ProbeAsync(entrada, Token));
    var largura = await Assert.ThrowsAsync<UnprocessableEntityException>(() => Servico(options => options.MaxWidth = 300).ProbeAsync(entrada, Token));

    // Assert
    Assert.Equal("Media.Video.DurationExceeded;2;1", duracao.Message);
    Assert.Equal("Media.Video.DimensionsExceeded;320;240;300;4096", largura.Message);
  }

  // Um arquivo com o cabeçalho de MP4 e o resto danificado falha na análise; um áudio não tem vídeo
  [Fact(Skip = FFmpegDeTeste.Motivo, SkipUnless = nameof(FFmpegDeTeste.Disponivel), SkipType = typeof(FFmpegDeTeste))]
  public async Task ProbeAsync_ShouldRejectDamagedFilesAndAudioOnly()
  {
    // Arrange
    var danificado = Path.Combine(_pasta, "danificado.mp4");
    File.WriteAllBytes(danificado, [.. FileSignatureTests.Ftyp("isom", "isom", "avc1"), .. new byte[256]]);

    var audio = Path.Combine(_pasta, "audio.m4a");
    FFmpegDeTeste.Executar("-hide_banner", "-nostdin", "-loglevel", "error", "-y", "-f", "lavfi", "-i", "sine=frequency=440", "-t", "1", "-c:a", "aac", audio);

    // Act
    var ilegivel = await Assert.ThrowsAsync<UnprocessableEntityException>(() => Servico().ProbeAsync(danificado, Token));
    var semVideo = await Assert.ThrowsAsync<UnprocessableEntityException>(() => Servico().ProbeAsync(audio, Token));

    // Assert
    Assert.Equal("Media.Video.Invalid", ilegivel.Message);
    Assert.IsType<Tooark.Media.Video.Internal.FFmpegProcessException>(ilegivel.InnerException);
    Assert.Equal("Media.Video.NoVideoStream", semVideo.Message);
  }

  // Sem duração declarada (um vídeo gravado ao vivo), um pôster pedido depois do fim volta para o início, e não sai vazio
  [Fact(Skip = FFmpegDeTeste.Motivo, SkipUnless = nameof(FFmpegDeTeste.Disponivel), SkipType = typeof(FFmpegDeTeste))]
  public async Task ProcessAsync_ShouldUseTheStart_WhenThePosterIsPastTheEndOfAVideoWithoutDuration()
  {
    // Arrange: um Matroska gravado como transmissão ao vivo não declara a duração
    var entrada = Path.Combine(_pasta, "aovivo.mkv");
    FFmpegDeTeste.Executar(
      "-hide_banner", "-nostdin", "-loglevel", "error", "-y", "-f", "lavfi", "-i", "testsrc=size=320x240:rate=30", "-t", "2",
      "-c:v", "libx264", "-preset", "ultrafast", "-pix_fmt", "yuv420p", "-f", "matroska", "-live", "1", entrada);
    var saida = Path.Combine(_pasta, "saida");

    // Act
    var resultado = await Servico().ProcessAsync(
      entrada, saida, new VideoProcessRequest { Hls = false, PosterPosition = TimeSpan.FromSeconds(30) }, cancellationToken: Token);

    // Assert
    Assert.Null(resultado.Source.Duration);
    Assert.NotNull(resultado.Poster);
    Assert.True(new FileInfo(Path.Combine(saida, resultado.Poster.Path)).Length > 0);
  }

  // O tempo esgotado encerra o ffmpeg e apaga o que foi gravado
  [Fact(Skip = FFmpegDeTeste.Motivo, SkipUnless = nameof(FFmpegDeTeste.Disponivel), SkipType = typeof(FFmpegDeTeste))]
  public async Task ProcessAsync_ShouldStopAndClean_WhenTheTimeoutExpires()
  {
    // Arrange: um vídeo que leva mais de um segundo para codificar, com o preset mais lento
    var entrada = Video("longo.mp4", 1280, 720, 8);
    var saida = Path.Combine(_pasta, "saida");

    // Act
    var excecao = await Assert.ThrowsAsync<GatewayTimeoutException>(
      () => Servico(options => { options.TimeoutSeconds = 1; options.Preset = "veryslow"; }).ProcessAsync(entrada, saida, cancellationToken: Token));

    // Assert
    Assert.Equal("Media.Video.Timeout;1", excecao.Message);
    Assert.False(Directory.Exists(saida));
  }

  // O cancelamento encerra o ffmpeg e apaga o que foi gravado
  [Fact(Skip = FFmpegDeTeste.Motivo, SkipUnless = nameof(FFmpegDeTeste.Disponivel), SkipType = typeof(FFmpegDeTeste))]
  public async Task ProcessAsync_ShouldStopAndClean_WhenCanceled()
  {
    // Arrange
    var entrada = Video("longo.mp4", 1280, 720, 8);
    var saida = Path.Combine(_pasta, "saida");
    using var cancelamento = CancellationTokenSource.CreateLinkedTokenSource(Token);
    var progresso = new ProgressoSincrono(p =>
    {
      // Cancela no meio da codificação, quando o ffmpeg já está gravando
      if (p.Stage == EVideoStage.Encoding && p.Position > TimeSpan.Zero)
      {
        cancelamento.Cancel();
      }
    });

    // Act
    await Assert.ThrowsAnyAsync<OperationCanceledException>(
      () => Servico(options => options.Preset = "veryslow").ProcessAsync(entrada, saida, progress: progresso, cancellationToken: cancelamento.Token));

    // Assert
    Assert.False(Directory.Exists(saida));
  }
}
