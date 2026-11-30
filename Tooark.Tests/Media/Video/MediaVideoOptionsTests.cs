using System.Reflection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Tooark.Exceptions;
using Tooark.Media.Video.Enums;
using Tooark.Media.Video.Injections;
using Tooark.Media.Video.Interfaces;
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
    Assert.Equal(
      new HashSet<EVideoContainer> { EVideoContainer.Mp4, EVideoContainer.QuickTime, EVideoContainer.WebM, EVideoContainer.Matroska },
      opcoes.ResolveContainers());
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

  // A lista do appsettings substitui a padrão inteira, e a Action vem por cima da seção
  [Fact]
  public void AddTooarkMediaVideo_ShouldReadTheSection()
  {
    // Arrange
    var configuracao = Configuracao(new()
    {
      ["Media:Video:AllowedContainers:0"] = "webm",
      ["Media:Video:SegmentDurationSeconds"] = "4",
      ["Media:Video:Preset"] = "medium"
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
