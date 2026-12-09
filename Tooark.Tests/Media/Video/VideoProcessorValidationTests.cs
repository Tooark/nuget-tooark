using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Tooark.Exceptions;
using Tooark.Media.Video;
using Tooark.Media.Video.Enums;
using Tooark.Media.Video.Injections;
using Tooark.Media.Video.Interfaces;
using Tooark.Media.Video.Internal;
using Tooark.Media.Video.Options;
using Tooark.Tests.Utils;

namespace Tooark.Tests.Media.Video;

/// <summary>
/// Testes das conferências que vêm antes do FFmpeg: o pedido, os caminhos, o tamanho, o contêiner pela assinatura e a
/// falta dos binários. Nenhum deles executa o ffmpeg.
/// </summary>
public sealed class VideoProcessorValidationTests : IDisposable
{
  // Pasta temporária do teste
  private readonly string _pasta = FFmpegDeTeste.Pasta();

  // Token de cancelamento do teste
  private static CancellationToken Token => TestContext.Current.CancellationToken;

  // Um binário que não existe, em cada sistema
  private static readonly string Ausente = Path.Combine(Path.GetTempPath(), "tooark-sem-ffmpeg", OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg");

  public void Dispose() => FFmpegDeTeste.Apagar(_pasta);

  // Monta o serviço com as opções do teste
  private static IVideoProcessor Servico(Action<MediaVideoOptions>? configure = null) =>
    new ServiceCollection().AddTooarkMediaVideo(configure).BuildServiceProvider().GetRequiredService<IVideoProcessor>();

  // Grava um arquivo na pasta do teste
  private string Arquivo(string nome, byte[] conteudo)
  {
    var caminho = Path.Combine(_pasta, nome);
    File.WriteAllBytes(caminho, conteudo);

    return caminho;
  }

  // O início de um MP4: a caixa ftyp e uma caixa vazia, o bastante para passar pela assinatura
  private static byte[] CabecalhoMp4() => [.. FileSignatureTests.Ftyp("isom", "isom", "avc1"), .. new byte[64]];

  // Relata uma linha do ffmpeg como a primeira de uma execução, sem posição já alcançada
  private static void Relatar(string linha, TimeSpan? duracao, IProgress<VideoProgress>? progresso, int execucao = 0, int execucoes = 1)
  {
    var adiantada = TimeSpan.Zero;

    VideoProcessor.ReportEncoding(linha, duracao, progresso, execucao, execucoes, ref adiantada);
  }

  // O pedido é conferido antes de qualquer leitura
  [Theory]
  [InlineData("saidas", "Media.Video.OutputRequired")]
  [InlineData("vazio", "Media.Video.ResolutionsRequired")]
  [InlineData("muitas", "Media.Video.ResolutionsTooMany;8")]
  [InlineData("pequena", "Media.Video.ResolutionInvalid;100;144;4320")]
  [InlineData("grande", "Media.Video.ResolutionInvalid;4321;144;4320")]
  [InlineData("poster", "Media.Video.PosterInvalid")]
  [InlineData("momento", "Media.Video.PosterInvalid")]
  public async Task ProcessAsync_ShouldValidateTheRequestFirst(string caso, string mensagem)
  {
    // Arrange
    var pedido = caso switch
    {
      "saidas" => new VideoProcessRequest { Hls = false, Mp4 = false },
      "vazio" => new VideoProcessRequest { Resolutions = [] },
      "muitas" => new VideoProcessRequest { Resolutions = [1080, 900, 720, 600, 480, 360, 240, 180, 144] },
      "pequena" => new VideoProcessRequest { Resolutions = [100] },
      "grande" => new VideoProcessRequest { Resolutions = [4321] },
      "poster" => new VideoProcessRequest { Poster = (EVideoPoster)9 },
      _ => new VideoProcessRequest { PosterPosition = TimeSpan.FromSeconds(-1) },
    };

    // Act: a entrada nem existe; o pedido falha antes
    var excecao = await Assert.ThrowsAsync<BadRequestException>(
      () => Servico().ProcessAsync(Path.Combine(_pasta, "nao-existe.mp4"), Path.Combine(_pasta, "saida"), pedido, cancellationToken: Token));

    // Assert
    Assert.Equal(mensagem, excecao.Message);
  }

  // Um caminho relativo ou com caracteres de controle é erro da aplicação, e não do usuário
  [Theory]
  [InlineData("video.mp4")]
  [InlineData("../video.mp4")]
  [InlineData("")]
  public async Task ProbeAsync_ShouldRejectRelativePaths(string caminho)
  {
    // Act
    var excecao = await Assert.ThrowsAsync<InternalServerErrorException>(() => Servico().ProbeAsync(caminho, Token));

    // Assert
    Assert.Equal("Media.Video.PathInvalid", excecao.Message);
  }

  // Um caminho com quebra de linha também é recusado, e nunca chega a um argumento
  [Fact]
  public async Task ProbeAsync_ShouldRejectControlCharacters()
  {
    // Act
    var excecao = await Assert.ThrowsAsync<InternalServerErrorException>(() => Servico().ProbeAsync(Path.Combine(_pasta, "a\nb.mp4"), Token));

    // Assert
    Assert.Equal("Media.Video.PathInvalid", excecao.Message);
  }

  // A entrada que não existe, a vazia e a grande demais falham antes do FFmpeg
  [Fact]
  public async Task ProbeAsync_ShouldCheckTheInputFile()
  {
    // Arrange
    var vazio = Arquivo("vazio.mp4", []);
    var grande = Arquivo("grande.mp4", CabecalhoMp4());

    // Act
    var inexistente = await Assert.ThrowsAsync<InternalServerErrorException>(() => Servico().ProbeAsync(Path.Combine(_pasta, "nao-existe.mp4"), Token));
    var semConteudo = await Assert.ThrowsAsync<BadRequestException>(() => Servico().ProbeAsync(vazio, Token));
    var excesso = await Assert.ThrowsAsync<PayloadTooLargeException>(() => Servico(options => options.MaxInputBytes = 10).ProbeAsync(grande, Token));

    // Assert
    Assert.Equal("Media.Video.InputNotFound", inexistente.Message);
    Assert.Equal("Media.Video.Empty", semConteudo.Message);
    Assert.Equal("File.SizeExceeded;10", excesso.Message);
  }

  // O contêiner é o real: uma playlist, um AVI ou uma imagem chamados .mp4 são recusados antes de o FFmpeg ser chamado
  [Theory]
  [InlineData("playlist", "Text")]
  [InlineData("avi", "Avi")]
  [InlineData("jpeg", "Jpeg")]
  [InlineData("concat", "Text")]
  public async Task ProbeAsync_ShouldRejectContainersOutsideTheAllowlist(string caso, string formato)
  {
    // Arrange
    var conteudo = caso switch
    {
      "playlist" => Encoding.ASCII.GetBytes("#EXTM3U\n#EXT-X-TARGETDURATION:1\n#EXTINF:1,\nfile:///etc/passwd\n#EXT-X-ENDLIST\n"),
      "avi" => FileSignatureTests.Hex("52 49 46 46 24 00 00 00 41 56 49 20 4C 49 53 54", 64),
      "jpeg" => FileSignatureTests.Hex("FF D8 FF E0 00 10 4A 46 49 46", 64),
      _ => Encoding.ASCII.GetBytes("ffconcat version 1.0\nfile '/etc/passwd'\n"),
    };
    var entrada = Arquivo("video.mp4", conteudo);

    // Act
    var excecao = await Assert.ThrowsAsync<UnsupportedMediaTypeException>(() => Servico().ProbeAsync(entrada, Token));

    // Assert
    Assert.Equal($"Media.Video.FormatNotAllowed;{formato}", excecao.Message);
  }

  // Um contêiner fora da lista configurada também é recusado
  [Fact]
  public async Task ProbeAsync_ShouldRejectContainersOutsideTheConfiguredList()
  {
    // Arrange
    var entrada = Arquivo("video.mp4", CabecalhoMp4());

    // Act
    var excecao = await Assert.ThrowsAsync<UnsupportedMediaTypeException>(
      () => Servico(options => options.AllowedContainers = ["webm"]).ProbeAsync(entrada, Token));

    // Assert
    Assert.Equal("Media.Video.FormatNotAllowed;Mp4", excecao.Message);
  }

  // Um binário configurado que não existe falha no primeiro uso, com o nome dele, e a conferência explícita também
  [Fact]
  public async Task ProbeAsync_ShouldFailClearly_WhenTheBinaryIsMissing()
  {
    // Arrange
    var entrada = Arquivo("video.mp4", CabecalhoMp4());
    var servico = Servico(options =>
    {
      options.FFmpegPath = Ausente;
      options.FFprobePath = Ausente;
    });

    // Act
    var analise = await Assert.ThrowsAsync<InternalServerErrorException>(() => servico.ProbeAsync(entrada, Token));
    var conferencia = await Assert.ThrowsAsync<InternalServerErrorException>(() => servico.EnsureAvailableAsync(Token));

    // Assert
    Assert.Equal("Media.Video.BinaryNotFound;ffmpeg", analise.Message);
    Assert.Equal("Media.Video.BinaryNotFound;ffmpeg", conferencia.Message);
  }

  // Um arquivo que existe mas não executa também falha como binário indisponível, com a falha original como interna
  [Fact]
  public async Task EnsureAvailableAsync_ShouldFail_WhenTheBinaryDoesNotRun()
  {
    // Arrange
    var falso = Arquivo(OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg", Encoding.ASCII.GetBytes("não é um executável"));
    var servico = Servico(options =>
    {
      options.FFmpegPath = falso;
      options.FFprobePath = falso;
    });

    // Act
    var excecao = await Assert.ThrowsAsync<InternalServerErrorException>(() => servico.EnsureAvailableAsync(Token));

    // Assert
    Assert.Equal("Media.Video.BinaryNotFound;ffmpeg", excecao.Message);
    Assert.NotNull(excecao.InnerException);
  }

  // Argumentos nulos são erro de quem chamou
  [Fact]
  public async Task ProcessAsync_ShouldRejectNullPaths()
  {
    // Act & Assert
    await Assert.ThrowsAsync<ArgumentNullException>(() => Servico().ProbeAsync(null!, Token));
    await Assert.ThrowsAsync<ArgumentNullException>(() => Servico().ProcessAsync(null!, _pasta, cancellationToken: Token));
  }

  // Testa se a pasta de saída é conferida antes do FFmpeg: com o binário ausente, o erro é o da saída, e nenhuma pasta
  // é criada
  [Theory]
  [InlineData("nula", null)]
  [InlineData("relativa", "Media.Video.PathInvalid")]
  [InlineData("arquivo", "Media.Video.PathInvalid")]
  [InlineData("cheia", "Media.Video.OutputDirectoryNotEmpty")]
  public async Task ProcessAsync_ShouldCheckTheOutputBeforeFFmpeg(string caso, string? mensagem)
  {
    // Arrange
    var entrada = Arquivo("video.mp4", CabecalhoMp4());
    var cheia = Path.Combine(_pasta, "cheia");
    Directory.CreateDirectory(cheia);
    File.WriteAllText(Path.Combine(cheia, "importante.txt"), "não apagar");
    var saida = caso switch
    {
      "nula" => null!,
      "relativa" => "saida",
      "arquivo" => entrada,
      _ => cheia,
    };
    var servico = Servico(options =>
    {
      options.FFmpegPath = Ausente;
      options.FFprobePath = Ausente;
    });

    // Act
    var excecao = await Record.ExceptionAsync(() => servico.ProcessAsync(entrada, saida, cancellationToken: Token));

    // Assert
    if (mensagem is null)
    {
      Assert.Equal("outputDirectory", Assert.IsType<ArgumentNullException>(excecao).ParamName);
    }
    else
    {
      Assert.Equal(mensagem, Assert.IsType<InternalServerErrorException>(excecao).Message);
    }

    Assert.Equal(["cheia", "video.mp4"], Directory.EnumerateFileSystemEntries(_pasta).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    Assert.True(File.Exists(Path.Combine(cheia, "importante.txt")));
  }

  // Testa se a criação da pasta de saída cria a que falta, aceita a vazia e confere de novo a que mudou desde a
  // conferência
  [Fact]
  public void CreateOutput_ShouldCreateOrRecheckTheFolder()
  {
    // Arrange
    var nova = Path.Combine(_pasta, "nova");
    var vazia = Directory.CreateDirectory(Path.Combine(_pasta, "vazia")).FullName;
    var cheia = Directory.CreateDirectory(Path.Combine(_pasta, "cheia")).FullName;
    File.WriteAllText(Path.Combine(cheia, "outro.mp4"), "gravado por outro processo");
    var arquivo = Arquivo("saida", [1]);

    // Act
    var criada = VideoProcessor.CreateOutput(nova);
    var existente = VideoProcessor.CreateOutput(vazia);
    var naoVazia = Assert.Throws<InternalServerErrorException>(() => VideoProcessor.CreateOutput(cheia));
    var virouArquivo = Assert.Throws<InternalServerErrorException>(() => VideoProcessor.CreateOutput(arquivo));

    // Assert
    Assert.True(criada);
    Assert.True(Directory.Exists(nova));
    Assert.False(existente);
    Assert.Equal("Media.Video.OutputDirectoryNotEmpty", naoVazia.Message);
    Assert.Equal("Media.Video.PathInvalid", virouArquivo.Message);
  }

  // O tipo de cada arquivo gerado, pela extensão que o pacote escolhe
  [Theory]
  [InlineData("hls/master.m3u8", "application/vnd.apple.mpegurl")]
  [InlineData("hls/720p/segment_00001.m4s", "video/iso.segment")]
  [InlineData("hls/720p/init_0.mp4", "video/mp4")]
  [InlineData("720p.mp4", "video/mp4")]
  [InlineData("poster.webp", "image/webp")]
  [InlineData("poster.jpg", "image/jpeg")]
  public void ContentType_ShouldFollowTheExtension(string arquivo, string tipo)
  {
    Assert.Equal(tipo, VideoProcessor.ContentType(arquivo));
  }

  // O pôster sai de 10% da duração, ou do pedido, sem passar do último meio segundo
  [Theory]
  [InlineData(null, 20.0, 2.0)]
  [InlineData(5.0, 20.0, 5.0)]
  [InlineData(30.0, 20.0, 19.5)]
  [InlineData(null, null, 0.0)]
  [InlineData(3.0, null, 3.0)]
  [InlineData(null, 0.2, 0.0)]
  public void PosterPosition_ShouldStayInsideTheVideo(double? pedido, double? duracao, double esperado)
  {
    // Act
    var momento = VideoProcessor.PosterPosition(
      pedido is null ? null : TimeSpan.FromSeconds(pedido.Value),
      duracao is null ? null : TimeSpan.FromSeconds(duracao.Value));

    // Assert
    Assert.Equal(esperado, momento.TotalSeconds, 3);
  }

  // A conferência no startup falha sem o ffmpeg, com a mensagem do Tooark
  [Fact]
  public async Task StartupCheck_ShouldFail_WithoutTheBinary()
  {
    // Arrange
    using var provedor = new ServiceCollection().AddTooarkMediaVideo(options => options.FFmpegPath = Ausente).BuildServiceProvider();
    var conferencia = Assert.Single(provedor.GetServices<IHostedService>());

    // Act
    var excecao = await Assert.ThrowsAsync<InternalServerErrorException>(() => conferencia.StartAsync(Token));

    // Assert
    Assert.Equal("Media.Video.BinaryNotFound;ffmpeg", excecao.Message);
  }

  // O progresso sai das linhas out_time_us do ffmpeg, com o percentual quando a duração é conhecida
  [Fact]
  public void ReportEncoding_ShouldParseTheProgressLines()
  {
    // Arrange
    var recebidos = new List<VideoProgress>();
    var progresso = new ProgressoSincrono(recebidos.Add);

    // Act
    Relatar("frame=30", TimeSpan.FromSeconds(10), progresso);
    Relatar("out_time_us=N/A", TimeSpan.FromSeconds(10), progresso);
    Relatar("out_time_us=2500000", TimeSpan.FromSeconds(10), progresso);
    Relatar("out_time_us=12000000", TimeSpan.FromSeconds(10), progresso);
    Relatar("out_time_us=1000000", null, progresso);

    // Assert
    Assert.Equal(3, recebidos.Count);
    Assert.Equal((EVideoStage.Encoding, 25.0, TimeSpan.FromSeconds(2.5)), (recebidos[0].Stage, recebidos[0].Percent!.Value, recebidos[0].Position));
    Assert.Equal(100.0, recebidos[1].Percent);
    Assert.Null(recebidos[2].Percent);
  }

  // Com várias saídas, o ffmpeg informa posições fora de ordem: o progresso de uma execução nunca volta
  [Fact]
  public void ReportEncoding_ShouldNeverGoBackwards()
  {
    // Arrange
    var recebidos = new List<VideoProgress>();
    var progresso = new ProgressoSincrono(recebidos.Add);
    var adiantada = TimeSpan.Zero;

    // Act
    foreach (var posicao in new[] { 8_000_000, 9_000_000, 7_500_000, 9_000_000, 10_000_000 })
    {
      VideoProcessor.ReportEncoding($"out_time_us={posicao}", TimeSpan.FromSeconds(10), progresso, 1, 2, ref adiantada);
    }

    // Assert
    Assert.Equal([90.0, 95.0, 95.0, 100.0], recebidos.Select(item => item.Percent!.Value));
    Assert.Equal(TimeSpan.FromSeconds(10), adiantada);
  }

  // A pasta de trabalho livre é apagada, e a que já não existe não é erro
  [Fact]
  public async Task RemoveWorkFolderAsync_ShouldRemoveTheFolder()
  {
    // Arrange
    var trabalho = Path.Combine(_pasta, VideoProcessor.WorkFolder);
    Directory.CreateDirectory(trabalho);
    File.WriteAllText(Path.Combine(trabalho, "720p.mp4"), "conteúdo");

    // Act
    await VideoProcessor.RemoveWorkFolderAsync(trabalho);
    await VideoProcessor.RemoveWorkFolderAsync(trabalho);

    // Assert
    Assert.False(Directory.Exists(trabalho));
  }

  // Com um arquivo da pasta de trabalho em uso (antivírus, indexador), a remoção não falha: o resultado já está pronto
  [Fact]
  public async Task RemoveWorkFolderAsync_ShouldNotThrow_WhenAFileIsInUse()
  {
    // Arrange
    var trabalho = Path.Combine(_pasta, VideoProcessor.WorkFolder);
    Directory.CreateDirectory(trabalho);
    var arquivo = Path.Combine(trabalho, "720p.mp4");
    File.WriteAllText(arquivo, "conteúdo");

    // Act
    Exception? excecao;

    using (new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.None))
    {
      excecao = await Record.ExceptionAsync(() => VideoProcessor.RemoveWorkFolderAsync(trabalho));
    }

    // Assert: no Windows o arquivo em uso segura a pasta; nos demais sistemas ela sai mesmo assim
    Assert.Null(excecao);
    Assert.Equal(OperatingSystem.IsWindows(), Directory.Exists(trabalho));
  }

  // O progresso é informativo: uma falha de quem o recebe não interrompe o processamento
  [Fact]
  public void ReportEncoding_ShouldIgnoreAFailingProgress()
  {
    // Arrange
    var progresso = new ProgressoSincrono(_ => throw new InvalidOperationException("banco fora do ar"));

    // Act
    var excecao = Record.Exception(() =>
    {
      Relatar("out_time_us=5000000", TimeSpan.FromSeconds(10), progresso);
      VideoProcessor.Notify(progresso, new VideoProgress(EVideoStage.Completed, 100, TimeSpan.Zero));
    });

    // Assert
    Assert.Null(excecao);
  }

  // Com a série HDR, cada execução ocupa a sua metade do percentual
  [Fact]
  public void ReportEncoding_ShouldSplitThePercent_BetweenThePasses()
  {
    // Arrange
    var recebidos = new List<VideoProgress>();
    var progresso = new ProgressoSincrono(recebidos.Add);

    // Act
    Relatar("out_time_us=5000000", TimeSpan.FromSeconds(10), progresso, 0, 2);
    Relatar("out_time_us=5000000", TimeSpan.FromSeconds(10), progresso, 1, 2);
    Relatar("out_time_us=12000000", TimeSpan.FromSeconds(10), progresso, 1, 2);

    // Assert
    Assert.Equal([25.0, 75.0, 100.0], recebidos.Select(item => item.Percent!.Value));
  }

  // Testa se o MimeType do arquivo gerado é o mesmo ContentType, com o nome usado pelo Image e pela Utils
  [Theory]
  [InlineData("master.m3u8", "application/vnd.apple.mpegurl")]
  [InlineData("720p.mp4", "video/mp4")]
  [InlineData("poster.webp", "image/webp")]
  public void VideoOutputFile_MimeType_ShouldBeTheContentType(string caminho, string tipo)
  {
    // Arrange
    var arquivo = new VideoOutputFile { Path = caminho, ContentType = tipo, Length = 1 };

    // Act
    var mime = arquivo.MimeType;

    // Assert
    Assert.Equal(tipo, mime);
  }

  // Progresso que chama o receptor na hora, sem o contexto de sincronização do Progress<T>
  internal sealed class ProgressoSincrono(Action<VideoProgress> receptor) : IProgress<VideoProgress>
  {
    public void Report(VideoProgress value) => receptor(value);
  }
}
