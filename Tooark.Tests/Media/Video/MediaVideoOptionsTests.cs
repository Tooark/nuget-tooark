using System.Reflection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Moq;
using Tooark.Exceptions;
using Tooark.Media.Video.Enums;
using Tooark.Media.Video.Injections;
using Tooark.Media.Video.Interfaces;
using Tooark.Media.Video.Internal;
using Tooark.Media.Video.Options;

namespace Tooark.Tests.Media.Video;

/// <summary>
/// Testes das opções e do registro do processamento de vídeos.
/// </summary>
public class MediaVideoOptionsTests
{
  // Um caminho completo que existe só como texto, em cada sistema
  private static readonly string CaminhoCompleto = OperatingSystem.IsWindows() ? @"C:\ffmpeg\bin\ffmpeg.exe" : "/opt/ffmpeg/bin/ffmpeg";

  // Monta a configuração com a seção informada
  private static IConfiguration Configuracao(Dictionary<string, string?> valores) =>
    new ConfigurationBuilder().AddInMemoryCollection(valores).Build();

  // Os padrões do Tooark
  [Fact]
  public void Defaults_ShouldBeTheDocumentedValues()
  {
    // Act
    var opcoes = new MediaVideoOptions();

    // Assert
    Assert.Equal("Media:Video", MediaVideoOptions.Section);
    Assert.Null(opcoes.FFmpegPath);
    Assert.Null(opcoes.FFprobePath);
    Assert.Equal(4_294_967_296, opcoes.MaxInputBytes);
    Assert.Equal(1_800, opcoes.MaxDurationSeconds);
    Assert.Equal(4_096, opcoes.MaxWidth);
    Assert.Equal(4_096, opcoes.MaxHeight);
    Assert.Null(opcoes.AllowedContainers);
    Assert.Equal(7_200, opcoes.TimeoutSeconds);
    Assert.Equal(30, opcoes.ProbeTimeoutSeconds);
    Assert.Equal(0, opcoes.Threads);
    Assert.Equal(6, opcoes.SegmentDurationSeconds);
    Assert.Equal("veryfast", opcoes.Preset);
    Assert.Equal(23, opcoes.Crf);
    Assert.Equal(60, opcoes.MaxFrameRate);
    Assert.Null(opcoes.AllowedVideoCodecs);
    Assert.Null(opcoes.AllowedAudioCodecs);
    Assert.False(opcoes.HdrOutput);
    Assert.True(opcoes.HdrSdrFallback);
    Assert.Equal(28, opcoes.HdrCrf);
    Assert.True(opcoes.CheckOnStartup);
    Assert.Equal(
      new HashSet<EVideoContainer> { EVideoContainer.Mp4, EVideoContainer.QuickTime, EVideoContainer.WebM, EVideoContainer.Matroska },
      opcoes.ResolveContainers());
    Assert.Equal(["h264", "hevc", "vp8", "vp9", "av1", "mpeg4", "prores"], MediaVideoOptions.SupportedVideoCodecs);
    Assert.Equal(["aac", "mp3", "opus", "vorbis", "flac", "alac", "ac3", "eac3", "pcm"], MediaVideoOptions.SupportedAudioCodecs);
  }

  // Cada codec suportado libera os decodificadores dele, e a lista padrão libera todos
  [Fact]
  public void ResolveCodecs_ShouldReleaseTheDecodersOfEveryCodec()
  {
    // Act
    var lista = new MediaVideoOptions().ResolveCodecs().Whitelist.Split(',');

    // Assert
    Assert.All(MediaVideoOptions.SupportedVideoCodecs, codec => Assert.True(CodecPolicy.VideoDecoders.ContainsKey(codec)));
    Assert.All(MediaVideoOptions.SupportedAudioCodecs, codec => Assert.True(CodecPolicy.AudioDecoders.ContainsKey(codec)));
    Assert.Contains("libdav1d", lista);
    Assert.Contains("mp3float", lista);
    Assert.Contains("pcm_s24le", lista);
    Assert.DoesNotContain("png", lista);
    Assert.DoesNotContain("mjpeg", lista);
    Assert.Equal(lista.Length, lista.Distinct().Count());
  }

  // As listas de codecs não diferenciam maiúsculas e só liberam os decodificadores dos codecs informados
  [Fact]
  public void ResolveCodecs_ShouldNarrowTheLists()
  {
    // Arrange
    var opcoes = new MediaVideoOptions { AllowedVideoCodecs = [" H264 ", "vp9"], AllowedAudioCodecs = ["AAC", "pcm"] };

    // Act
    var politica = opcoes.ResolveCodecs();

    // Assert
    Assert.Equal("h264,vp9,aac,aac_fixed," + string.Join(',', CodecPolicy.PcmCodecs), politica.Whitelist);
    Assert.True(politica.AllowsVideo("h264"));
    Assert.False(politica.AllowsVideo("hevc"));
    Assert.True(politica.AllowsAudio("pcm_s16be"));
    Assert.False(politica.AllowsAudio("mp3"));
  }

  // Um codec fora do teto e a lista vazia falham na validação
  [Theory]
  [InlineData("AllowedVideoCodecs", new[] { "h264", "wmv3" }, "Options.Media.Video.CodecNotSupported;wmv3")]
  [InlineData("AllowedAudioCodecs", new[] { "aac", "pcm_s16le" }, "Options.Media.Video.CodecNotSupported;pcm_s16le")]
  [InlineData("AllowedVideoCodecs", new string[0], "Options.Media.Video.CodecsRequired;AllowedVideoCodecs")]
  [InlineData("AllowedAudioCodecs", new string[0], "Options.Media.Video.CodecsRequired;AllowedAudioCodecs")]
  public void Validate_ShouldCheckTheCodecs(string opcao, string[] codecs, string mensagem)
  {
    // Arrange
    var opcoes = new MediaVideoOptions();
    typeof(MediaVideoOptions).GetProperty(opcao)!.SetValue(opcoes, codecs);

    // Act
    var excecao = Assert.Throws<InternalServerErrorException>(opcoes.Validate);

    // Assert
    Assert.Equal(mensagem, excecao.Message);
  }

  // A conferência no startup entra como serviço hospedado, salvo com a opção desligada
  [Theory]
  [InlineData(true, 1)]
  [InlineData(false, 0)]
  public void AddTooarkMediaVideo_ShouldRegisterTheStartupCheck(bool conferir, int servicos)
  {
    // Act
    var colecao = new ServiceCollection().AddTooarkMediaVideo(options => options.CheckOnStartup = conferir);

    // Assert
    Assert.Equal(servicos, colecao.Count(descritor => descritor.ServiceType == typeof(IHostedService) && descritor.ImplementationType == typeof(VideoStartupCheck)));
  }

  // A conferência no startup chama o EnsureAvailableAsync, e a falha dele impede o host de subir
  [Fact]
  public async Task VideoStartupCheck_ShouldEnsureTheTools()
  {
    // Arrange
    var processador = new Mock<IVideoProcessor>();
    processador
      .Setup(p => p.EnsureAvailableAsync(It.IsAny<CancellationToken>()))
      .ThrowsAsync(new InternalServerErrorException("Media.Video.FilterNotAvailable;zscale"));
    var conferencia = new VideoStartupCheck(processador.Object);

    // Act
    var excecao = await Assert.ThrowsAsync<InternalServerErrorException>(() => conferencia.StartAsync(TestContext.Current.CancellationToken));
    await conferencia.StopAsync(TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("Media.Video.FilterNotAvailable;zscale", excecao.Message);
    processador.Verify(p => p.EnsureAvailableAsync(It.IsAny<CancellationToken>()), Times.Once);
  }

  // Um valor fora da faixa falha na validação, com a chave e a faixa na mensagem
  [Theory]
  [InlineData("MaxInputBytes", 0L, "1;1099511627776")]
  [InlineData("MaxDurationSeconds", 86_401L, "1;86400")]
  [InlineData("MaxWidth", 0L, "1;16384")]
  [InlineData("MaxHeight", 16_385L, "1;16384")]
  [InlineData("TimeoutSeconds", 0L, "1;172800")]
  [InlineData("ProbeTimeoutSeconds", 3_601L, "1;3600")]
  [InlineData("Threads", 65L, "0;64")]
  [InlineData("SegmentDurationSeconds", 31L, "1;30")]
  [InlineData("Crf", 15L, "16;35")]
  [InlineData("MaxFrameRate", 241L, "1;240")]
  [InlineData("HdrCrf", 36L, "16;35")]
  public void Validate_ShouldRejectValuesOutOfRange(string opcao, long valor, string faixa)
  {
    // Arrange
    var opcoes = new MediaVideoOptions();
    var propriedade = typeof(MediaVideoOptions).GetProperty(opcao, BindingFlags.Public | BindingFlags.Instance)!;
    propriedade.SetValue(opcoes, Convert.ChangeType(valor, propriedade.PropertyType));

    // Act
    var excecao = Assert.Throws<InternalServerErrorException>(opcoes.Validate);

    // Assert
    Assert.Equal($"Options.Media.Video.ValueInvalid;{opcao};{faixa}", excecao.Message);
  }

  // O caminho de um binário precisa ser completo; o binário em si só é procurado no primeiro uso
  [Theory]
  [InlineData("FFmpegPath", "ffmpeg")]
  [InlineData("FFprobePath", "bin/ffprobe")]
  [InlineData("FFmpegPath", "")]
  public void Validate_ShouldRejectRelativeBinaryPaths(string opcao, string caminho)
  {
    // Arrange
    var opcoes = new MediaVideoOptions();
    typeof(MediaVideoOptions).GetProperty(opcao)!.SetValue(opcoes, caminho);

    // Act
    var excecao = Assert.Throws<InternalServerErrorException>(opcoes.Validate);

    // Assert
    Assert.Equal($"Options.Media.Video.PathInvalid;{opcao}", excecao.Message);
  }

  // Um caminho completo passa, mesmo sem o arquivo: a falta do binário aparece no primeiro uso, com a própria chave
  [Fact]
  public void Validate_ShouldAcceptFullBinaryPaths()
  {
    // Arrange
    var opcoes = new MediaVideoOptions { FFmpegPath = CaminhoCompleto, FFprobePath = CaminhoCompleto };

    // Act & Assert
    opcoes.Validate();
  }

  // Os contêineres não diferenciam maiúsculas; um fora do teto e a lista vazia falham; o preset precisa existir
  [Fact]
  public void Validate_ShouldCheckContainersAndPreset()
  {
    // Arrange
    var lista = new MediaVideoOptions { AllowedContainers = [" MOV ", "mp4"] };
    var avi = new MediaVideoOptions { AllowedContainers = ["mp4", "avi"] };
    var vazia = new MediaVideoOptions { AllowedContainers = [] };
    var preset = new MediaVideoOptions { Preset = "rapidissimo" };

    // Act & Assert
    Assert.Equal(new HashSet<EVideoContainer> { EVideoContainer.QuickTime, EVideoContainer.Mp4 }, lista.ResolveContainers());
    Assert.Equal("Options.Media.Video.ContainerNotSupported;avi", Assert.Throws<InternalServerErrorException>(avi.Validate).Message);
    Assert.Equal("Options.Media.Video.ContainersRequired", Assert.Throws<InternalServerErrorException>(vazia.Validate).Message);
    Assert.Equal("Options.Media.Video.PresetNotSupported;rapidissimo", Assert.Throws<InternalServerErrorException>(preset.Validate).Message);
  }

  // Testa se o preset não diferencia maiúsculas nem os espaços das pontas, e sai na forma do libx264
  [Theory]
  [InlineData("VeryFast", "veryfast")]
  [InlineData(" MEDIUM ", "medium")]
  [InlineData("slow", "slow")]
  public void ResolvePreset_ShouldIgnoreCase(string informado, string esperado)
  {
    // Arrange
    var opcoes = new MediaVideoOptions { Preset = informado };

    // Act
    opcoes.Validate();
    var preset = opcoes.ResolvePreset();

    // Assert
    Assert.Equal(esperado, preset);
    Assert.Equal(informado, opcoes.Preset);
  }

  // Testa se os limites públicos são os que a validação usa, e cada valor na borda passa
  [Fact]
  public void Limits_ShouldMatchTheValidation()
  {
    // Arrange
    var opcoes = new MediaVideoOptions
    {
      ProbeTimeoutSeconds = MediaVideoOptions.MaximumProbeTimeoutSeconds,
      Threads = MediaVideoOptions.MaximumThreads,
      SegmentDurationSeconds = MediaVideoOptions.MaximumSegmentDurationSeconds,
      Crf = MediaVideoOptions.MinimumCrf,
      HdrCrf = MediaVideoOptions.MaximumCrf,
      MaxFrameRate = MediaVideoOptions.MaximumFrameRate,
    };

    // Act
    opcoes.Validate();

    // Assert
    Assert.Equal((3_600, 64, 30), (MediaVideoOptions.MaximumProbeTimeoutSeconds, MediaVideoOptions.MaximumThreads, MediaVideoOptions.MaximumSegmentDurationSeconds));
    Assert.Equal((16, 35, 240), (MediaVideoOptions.MinimumCrf, MediaVideoOptions.MaximumCrf, MediaVideoOptions.MaximumFrameRate));
  }

  // A lista do appsettings substitui a padrão inteira, e a Action vem por cima da seção
  [Fact]
  public void AddTooarkMediaVideo_ShouldReadTheSection()
  {
    // Arrange
    var configuracao = Configuracao(new()
    {
      ["Media:Video:AllowedContainers:0"] = "webm",
      ["Media:Video:SegmentDurationSeconds"] = "4",
      ["Media:Video:Preset"] = "medium",
      ["Media:Video:AllowedVideoCodecs:0"] = "vp9",
      ["Media:Video:HdrOutput"] = "true",
      ["Media:Video:HdrSdrFallback"] = "false",
      ["Media:Video:CheckOnStartup"] = "false"
    });

    // Act
    var opcoes = new ServiceCollection()
      .AddTooarkMediaVideo(configuracao, options => options.Crf = 28)
      .BuildServiceProvider()
      .GetRequiredService<IOptions<MediaVideoOptions>>().Value;

    // Assert
    Assert.Equal(new HashSet<EVideoContainer> { EVideoContainer.WebM }, opcoes.ResolveContainers());
    Assert.Equal(4, opcoes.SegmentDurationSeconds);
    Assert.Equal("medium", opcoes.Preset);
    Assert.Equal(28, opcoes.Crf);
    Assert.Equal(["vp9"], opcoes.AllowedVideoCodecs!);
    Assert.True(opcoes.HdrOutput);
    Assert.False(opcoes.HdrSdrFallback);
    Assert.False(opcoes.CheckOnStartup);
  }

  // Uma configuração inválida falha no registro, sem executar o FFmpeg
  [Fact]
  public void AddTooarkMediaVideo_ShouldValidateAtRegistration()
  {
    // Act
    var excecao = Assert.Throws<InternalServerErrorException>(
      () => new ServiceCollection().AddTooarkMediaVideo(Configuracao(new() { ["Media:Video:FFmpegPath"] = "ffmpeg" })));

    // Assert
    Assert.Equal("Options.Media.Video.PathInvalid;FFmpegPath", excecao.Message);
  }

  // O serviço entra como singleton, e um segundo registro não troca as opções
  [Fact]
  public void AddTooarkMediaVideo_ShouldRegisterOnce()
  {
    // Arrange
    var servicos = new ServiceCollection()
      .AddTooarkMediaVideo(options => options.Crf = 20)
      .AddTooarkMediaVideo(options => options.Crf = 30);

    // Act
    using var provedor = servicos.BuildServiceProvider();

    // Assert
    Assert.Single(servicos, descritor => descritor.ServiceType == typeof(IVideoProcessor));
    Assert.Same(provedor.GetRequiredService<IVideoProcessor>(), provedor.GetRequiredService<IVideoProcessor>());
    Assert.Equal(20, provedor.GetRequiredService<IOptions<MediaVideoOptions>>().Value.Crf);
  }

  // Argumentos nulos são erro de quem chamou
  [Fact]
  public void AddTooarkMediaVideo_ShouldRejectNullArguments()
  {
    // Act & Assert
    Assert.Throws<ArgumentNullException>(() => TooarkDependencyInjection.AddTooarkMediaVideo(null!));
    Assert.Throws<ArgumentNullException>(() => new ServiceCollection().AddTooarkMediaVideo((IConfiguration)null!));
  }
}
