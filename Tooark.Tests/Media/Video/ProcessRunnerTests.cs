using System.Text;
using Tooark.Media.Video.Internal;

namespace Tooark.Tests.Media.Video;

/// <summary>
/// Testes do executor dos processos com programas do próprio sistema, sem o FFmpeg: tempo máximo e cancelamento que
/// encerram o processo, código de saída e a saída de erro guardada só no fim.
/// </summary>
public class ProcessRunnerTests
{
  // Token de cancelamento do teste
  private static CancellationToken Token => TestContext.Current.CancellationToken;

  // Um programa que fica rodando por 30 segundos, em cada sistema
  private static (string Programa, string[] Argumentos) Demorado() => OperatingSystem.IsWindows()
    ? (Path.Combine(Environment.SystemDirectory, "PING.EXE"), ["-n", "30", "127.0.0.1"])
    : ("/bin/sleep", ["30"]);

  // Um programa que escreve na saída de erro e termina com o código informado, em cada sistema
  private static (string Programa, string[] Argumentos) Falha(string texto, int codigo) => OperatingSystem.IsWindows()
    ? (Environment.GetEnvironmentVariable("ComSpec") ?? Path.Combine(Environment.SystemDirectory, "cmd.exe"), ["/c", $"echo {texto} 1>&2 & exit {codigo}"])
    : ("/bin/sh", ["-c", $"echo {texto} >&2; exit {codigo}"]);

  // Um programa que escreve linhas na saída padrão e termina bem
  private static (string Programa, string[] Argumentos) Linhas() => OperatingSystem.IsWindows()
    ? (Environment.GetEnvironmentVariable("ComSpec") ?? Path.Combine(Environment.SystemDirectory, "cmd.exe"), ["/c", "echo out_time_us=1& echo progress=end"])
    : ("/bin/sh", ["-c", "echo out_time_us=1; echo progress=end"]);

  // Um programa que escreve uma linha e fica rodando por 15 segundos
  private static (string Programa, string[] Argumentos) LinhaEDemora() => OperatingSystem.IsWindows()
    ? (Environment.GetEnvironmentVariable("ComSpec") ?? Path.Combine(Environment.SystemDirectory, "cmd.exe"), ["/c", "echo out_time_us=1& ping -n 15 127.0.0.1 >nul"])
    : ("/bin/sh", ["-c", "echo out_time_us=1; sleep 15"]);

  // Um programa que termina logo e deixa um filho rodando por 15 segundos com a saída aberta
  private static (string Programa, string[] Argumentos) FilhoComASaida() => OperatingSystem.IsWindows()
    ? (Environment.GetEnvironmentVariable("ComSpec") ?? Path.Combine(Environment.SystemDirectory, "cmd.exe"), ["/c", "start /b ping -n 15 127.0.0.1"])
    : ("/bin/sh", ["-c", "sleep 15 & echo out_time_us=1"]);

  // Passado o tempo máximo, o processo é encerrado e a falha diz que foi o tempo
  [Fact]
  public async Task RunAsync_ShouldKillTheProcess_WhenTheTimeoutExpires()
  {
    // Arrange
    var (programa, argumentos) = Demorado();
    var relogio = System.Diagnostics.Stopwatch.StartNew();

    // Act
    await Assert.ThrowsAsync<FFmpegTimeoutException>(
      () => new ProcessRunner().RunAsync(programa, argumentos, null, TimeSpan.FromMilliseconds(500), null, Token));

    // Assert: não esperou os 30 segundos do programa
    Assert.True(relogio.Elapsed < TimeSpan.FromSeconds(20), relogio.Elapsed.ToString());
  }

  // O cancelamento encerra o processo e chega como cancelamento, e não como tempo esgotado
  [Fact]
  public async Task RunAsync_ShouldKillTheProcess_WhenCanceled()
  {
    // Arrange
    var (programa, argumentos) = Demorado();
    using var cancelamento = CancellationTokenSource.CreateLinkedTokenSource(Token);
    cancelamento.CancelAfter(TimeSpan.FromMilliseconds(500));
    var relogio = System.Diagnostics.Stopwatch.StartNew();

    // Act
    await Assert.ThrowsAnyAsync<OperationCanceledException>(
      () => new ProcessRunner().RunAsync(programa, argumentos, null, TimeSpan.FromMinutes(5), null, cancelamento.Token));

    // Assert
    Assert.True(relogio.Elapsed < TimeSpan.FromSeconds(20), relogio.Elapsed.ToString());
  }

  // O código diferente de zero vira falha, com a saída de erro na mensagem da exceção interna
  [Fact]
  public async Task RunAsync_ShouldReportTheExitCodeAndTheErrorOutput()
  {
    // Arrange
    var (programa, argumentos) = Falha("arquivo-danificado", 3);

    // Act
    var excecao = await Assert.ThrowsAsync<FFmpegProcessException>(
      () => new ProcessRunner().RunAsync(programa, argumentos, null, TimeSpan.FromMinutes(1), null, Token));

    // Assert
    Assert.Contains("code 3", excecao.Message, StringComparison.Ordinal);
    Assert.Contains("arquivo-danificado", excecao.Message, StringComparison.Ordinal);
  }

  // Cada linha da saída padrão chega a quem pediu
  [Fact]
  public async Task RunAsync_ShouldDeliverEveryOutputLine()
  {
    // Arrange
    var (programa, argumentos) = Linhas();
    var linhas = new List<string>();

    // Act
    await new ProcessRunner().RunAsync(programa, argumentos, null, TimeSpan.FromMinutes(1), linha => linhas.Add(linha.Trim()), Token);

    // Assert
    Assert.Equal(["out_time_us=1", "progress=end"], linhas);
  }

  // Quem recebe as linhas pode falhar: a leitura continua até o processo terminar, e a falha aparece no fim, sem
  // deixar o processo bloqueado na saída até o tempo máximo
  [Fact]
  public async Task RunAsync_ShouldKeepReading_WhenTheLineCallbackThrows()
  {
    // Arrange
    var (programa, argumentos) = Linhas();
    var chamadas = 0;
    var relogio = System.Diagnostics.Stopwatch.StartNew();

    // Act
    var excecao = await Assert.ThrowsAsync<InvalidOperationException>(() => new ProcessRunner().RunAsync(
      programa, argumentos, null, TimeSpan.FromMinutes(1), _ => { chamadas++; throw new InvalidOperationException("falha de quem recebe"); }, Token));

    // Assert: uma chamada só, e sem esperar o tempo máximo
    Assert.Equal("falha de quem recebe", excecao.Message);
    Assert.Equal(1, chamadas);
    Assert.True(relogio.Elapsed < TimeSpan.FromSeconds(30));
  }

  // Com quem recebe as linhas já em falha, o tempo esgotado continua chegando como tempo esgotado
  [Fact]
  public async Task RunAsync_ShouldReportTheTimeout_EvenWhenTheLineCallbackThrew()
  {
    // Arrange
    var (programa, argumentos) = LinhaEDemora();

    // Act
    var excecao = await Assert.ThrowsAsync<FFmpegTimeoutException>(() => new ProcessRunner().RunAsync(
      programa, argumentos, null, TimeSpan.FromSeconds(2), _ => throw new InvalidOperationException("falha de quem recebe"), Token));

    // Assert
    Assert.Contains("exceeded 2 seconds", excecao.Message);
  }

  // Com quem recebe as linhas já em falha, o cancelamento continua chegando como cancelamento
  [Fact]
  public async Task RunAsync_ShouldReportTheCancellation_EvenWhenTheLineCallbackThrew()
  {
    // Arrange
    var (programa, argumentos) = LinhaEDemora();
    using var cancelamento = CancellationTokenSource.CreateLinkedTokenSource(Token);
    cancelamento.CancelAfter(TimeSpan.FromSeconds(2));

    // Act e Assert
    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new ProcessRunner().RunAsync(
      programa, argumentos, null, TimeSpan.FromMinutes(5), _ => throw new InvalidOperationException("falha de quem recebe"), cancelamento.Token));
  }

  // Um filho que fica com a saída aberta depois de o processo terminar não segura o trabalho além do tempo máximo
  [Fact]
  public async Task RunAsync_ShouldNotWaitForever_WhenAChildKeepsTheOutputOpen()
  {
    // Arrange
    var (programa, argumentos) = FilhoComASaida();
    var executor = new ProcessRunner { DrainTimeout = TimeSpan.FromSeconds(1) };
    var relogio = System.Diagnostics.Stopwatch.StartNew();

    // Act
    await Assert.ThrowsAsync<FFmpegTimeoutException>(() => executor.RunAsync(programa, argumentos, null, TimeSpan.FromSeconds(1), null, Token));

    // Assert: bem antes dos 15 segundos do filho
    Assert.True(relogio.Elapsed < TimeSpan.FromSeconds(12), relogio.Elapsed.ToString());
  }

  // A espera pelas leituras tem limite e não repassa a falha delas
  [Fact]
  public async Task SettleAsync_ShouldReturn_WhenTheReadersNeverEndOrFail()
  {
    // Arrange
    var semFim = new TaskCompletionSource();
    var relogio = System.Diagnostics.Stopwatch.StartNew();

    // Act
    await ProcessRunner.SettleAsync(semFim.Task, TimeSpan.FromMilliseconds(200));
    await ProcessRunner.SettleAsync(Task.FromException(new InvalidOperationException("falha de quem recebe")), TimeSpan.FromSeconds(5));

    // Assert
    Assert.True(relogio.Elapsed < TimeSpan.FromSeconds(4), relogio.Elapsed.ToString());
  }

  // Um executável que não existe falha ao iniciar
  [Fact]
  public async Task RunAsync_ShouldFailToStart_WhenTheBinaryIsMissing()
  {
    // Arrange
    var ausente = Path.Combine(Path.GetTempPath(), "tooark-nao-existe", "ffmpeg");

    // Act & Assert
    await Assert.ThrowsAsync<FFmpegStartException>(
      () => new ProcessRunner().RunAsync(ausente, [], null, TimeSpan.FromMinutes(1), null, Token));
  }

  // Só o fim da saída de erro fica, sem caracteres de controle
  [Fact]
  public void Tail_ShouldKeepOnlyTheEndWithoutControlCharacters()
  {
    // Arrange
    var saida = new StringBuilder();
    saida.Append('x', ProcessRunner.StderrTailLength);
    saida.Append("fim\u001b[31m\r\n");

    // Act
    var fim = ProcessRunner.Tail(saida);

    // Assert
    Assert.True(fim.Length <= ProcessRunner.StderrTailLength);
    Assert.EndsWith("fim [31m", fim, StringComparison.Ordinal);
    Assert.DoesNotContain('\u001b', fim);
  }

  // O nome do codificador sai de cada linha da lista do ffmpeg
  [Fact]
  public void AddEncoder_ShouldReadTheEncoderName()
  {
    // Arrange
    var codificadores = new HashSet<string>();

    // Act
    FFmpegTools.AddEncoder(codificadores, " V....D libx264              libx264 H.264 / AVC / MPEG-4 AVC");
    FFmpegTools.AddEncoder(codificadores, " A....D aac                  AAC (Advanced Audio Coding)");
    FFmpegTools.AddEncoder(codificadores, " VFS..D mjpeg                MJPEG (Motion JPEG)");
    FFmpegTools.AddEncoder(codificadores, "Encoders:");
    FFmpegTools.AddEncoder(codificadores, " ------");

    // Assert
    Assert.Equal(new HashSet<string> { "libx264", "aac", "mjpeg" }, codificadores);
  }

  // O nome do filtro sai de cada linha da lista do ffmpeg, nas versões com duas ou três capacidades, sem a legenda
  [Fact]
  public void AddFilter_ShouldReadTheFilterName()
  {
    // Arrange
    var filtros = new HashSet<string>();

    // Act
    FFmpegTools.AddFilter(filtros, "Filters:");
    FFmpegTools.AddFilter(filtros, "  T.. = Timeline support");
    FFmpegTools.AddFilter(filtros, "  | = Source or sink filter");
    FFmpegTools.AddFilter(filtros, "  ------");
    FFmpegTools.AddFilter(filtros, " .S zscale            V->V       Apply resizing, colorspace and bit depth conversion.");
    FFmpegTools.AddFilter(filtros, " .S tonemap           V->V       Conversion to/from different dynamic ranges.");
    FFmpegTools.AddFilter(filtros, " TSC colorspace       V->V       Convert between colorspaces.");
    FFmpegTools.AddFilter(filtros, " .. color             |->V       Provide an uniformly colored input.");

    // Assert
    Assert.Equal(new HashSet<string> { "zscale", "tonemap", "colorspace", "color" }, filtros);
  }

  // O caminho configurado que existe é usado como está; o que não existe falha com o nome do binário
  [Fact]
  public void Locate_ShouldUseTheConfiguredPath()
  {
    // Arrange
    var arquivo = Path.GetTempFileName();

    try
    {
      // Act
      var encontrado = FFmpegTools.Locate(arquivo, "ffmpeg");
      var excecao = Assert.Throws<Tooark.Exceptions.InternalServerErrorException>(() => FFmpegTools.Locate(arquivo + ".nao", "ffprobe"));

      // Assert
      Assert.Equal(arquivo, encontrado);
      Assert.Equal("Media.Video.BinaryNotFound;ffprobe", excecao.Message);
    }
    finally
    {
      File.Delete(arquivo);
    }
  }
}
