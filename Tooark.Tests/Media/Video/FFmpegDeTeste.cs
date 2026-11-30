using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Tooark.Tests.Media.Video;

/// <summary>
/// O FFmpeg da máquina de testes: se está disponível, e os vídeos gerados na hora para os testes que o usam.
/// </summary>
/// <remarks>
/// <para>
/// O pacote não distribui o FFmpeg, e o runner do CI pode não tê-lo, ou ter um muito antigo. Os testes que executam o
/// ffmpeg só rodam com o ffmpeg e o ffprobe no <c>PATH</c>, na versão 6.1 ou mais nova (a do Ubuntu 24.04), com os
/// codificadores <c>libx264</c>, <c>libx265</c>, <c>aac</c> e <c>libwebp</c> e os filtros <c>zscale</c> e
/// <c>tonemap</c>; sem isso, aparecem como ignorados, com o motivo. Os argumentos, o plano das versões e a leitura do
/// ffprobe têm testes próprios, sem os binários.
/// </para>
/// <para>
/// Os vídeos de entrada são gerados na hora com as fontes sintéticas do FFmpeg (<c>testsrc</c> e <c>sine</c>),
/// pequenos e curtos, em vez de arquivos guardados no repositório.
/// </para>
/// </remarks>
internal static partial class FFmpegDeTeste
{
  /// <summary>
  /// Motivo de os testes com o FFmpeg aparecerem como ignorados.
  /// </summary>
  internal const string Motivo = "Precisa do ffmpeg e do ffprobe 6.1 ou mais novos no PATH, com libx264, libx265, aac, libwebp, zscale e tonemap.";

  /// <summary>
  /// Conferência feita uma vez por execução.
  /// </summary>
  private static readonly Lazy<bool> Conferencia = new(Conferir);

  /// <summary>
  /// Indica se o FFmpeg da máquina serve para os testes.
  /// </summary>
  public static bool Disponivel => Conferencia.Value;

  /// <summary>
  /// Executa o ffmpeg com os argumentos e devolve a saída padrão, falhando o teste se ele falhar.
  /// </summary>
  /// <param name="argumentos">Os argumentos.</param>
  /// <returns>A saída padrão.</returns>
  internal static string Executar(params string[] argumentos) => ExecutarBinario("ffmpeg", argumentos);

  /// <summary>
  /// Executa o ffprobe com os argumentos e devolve a saída padrão.
  /// </summary>
  /// <param name="argumentos">Os argumentos.</param>
  /// <returns>A saída padrão.</returns>
  internal static string Analisar(params string[] argumentos) => ExecutarBinario("ffprobe", argumentos);

  /// <summary>
  /// Gera um vídeo de teste em H.264, com ou sem áudio, e com a localização gravada nos metadados.
  /// </summary>
  /// <param name="caminho">Caminho completo do arquivo, com a extensão do contêiner.</param>
  /// <param name="largura">Largura.</param>
  /// <param name="altura">Altura.</param>
  /// <param name="segundos">Duração.</param>
  /// <param name="audio">Se o vídeo tem áudio.</param>
  internal static void GerarVideo(string caminho, int largura, int altura, double segundos, bool audio = true)
  {
    var tempo = segundos.ToString(CultureInfo.InvariantCulture);
    var argumentos = new List<string>
    {
      "-hide_banner", "-nostdin", "-loglevel", "error", "-y",
      "-f", "lavfi", "-i", $"testsrc=size={largura}x{altura}:rate=30",
    };

    if (audio)
    {
      argumentos.AddRange(["-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000"]);
    }

    argumentos.AddRange(["-t", tempo, "-c:v", "libx264", "-preset", "ultrafast", "-pix_fmt", "yuv420p"]);

    if (audio)
    {
      argumentos.AddRange(["-c:a", "aac", "-shortest"]);
    }

    // A localização que os celulares gravam: as versões precisam sair sem ela
    argumentos.AddRange(["-metadata", "location=-23.5505-046.6333/", caminho]);

    Executar([.. argumentos]);
  }

  /// <summary>
  /// Gera um vídeo de teste em HDR, em HEVC de 10 bits com BT.2020 e a transferência pedida, com áudio, como o de um
  /// celular.
  /// </summary>
  /// <param name="caminho">Caminho completo do arquivo, com a extensão do contêiner.</param>
  /// <param name="transferencia">A transferência: <c>smpte2084</c> (PQ) ou <c>arib-std-b67</c> (HLG).</param>
  /// <param name="segundos">Duração.</param>
  internal static void GerarHdr(string caminho, string transferencia, double segundos)
  {
    Executar(
      "-hide_banner", "-nostdin", "-loglevel", "error", "-y",
      "-f", "lavfi", "-i", "testsrc2=size=320x240:rate=30",
      "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000",
      "-t", segundos.ToString(CultureInfo.InvariantCulture),
      "-vf", $"zscale=tin=bt709:pin=bt709:min=bt709:rin=tv:t={transferencia}:p=bt2020:m=bt2020nc:r=tv:npl=100,format=yuv420p10le",
      "-c:v", "libx265", "-preset", "ultrafast", "-x265-params", "log-level=error",
      "-color_primaries", "bt2020", "-color_trc", transferencia, "-colorspace", "bt2020nc", "-tag:v", "hvc1",
      "-c:a", "aac", "-shortest", caminho);
  }

  /// <summary>
  /// Copia um vídeo gravando uma rotação de exibição, como um celular em pé.
  /// </summary>
  /// <param name="origem">O vídeo de origem.</param>
  /// <param name="destino">O vídeo com rotação.</param>
  /// <param name="graus">A rotação, no sentido anti-horário.</param>
  internal static void Girar(string origem, string destino, int graus)
  {
    Executar("-hide_banner", "-nostdin", "-loglevel", "error", "-y", "-display_rotation", graus.ToString(CultureInfo.InvariantCulture), "-i", origem, "-c", "copy", destino);
  }

  /// <summary>
  /// Cria uma pasta temporária só do teste.
  /// </summary>
  /// <returns>O caminho completo da pasta.</returns>
  internal static string Pasta()
  {
    var pasta = Path.Combine(Path.GetTempPath(), "tooark-tests-video", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(pasta);

    return pasta;
  }

  /// <summary>
  /// Apaga a pasta temporária do teste.
  /// </summary>
  /// <param name="pasta">A pasta.</param>
  internal static void Apagar(string pasta)
  {
    try
    {
      Directory.Delete(pasta, recursive: true);
    }
    catch (IOException)
    {
      // Um processo encerrado ainda segurando um arquivo: a pasta temporária fica para o sistema
    }
  }

  // Confere os binários, a versão e os codificadores
  private static bool Conferir()
  {
    try
    {
      var versao = VersaoRegex().Match(ExecutarBinario("ffmpeg", ["-hide_banner", "-version"]));
      ExecutarBinario("ffprobe", ["-hide_banner", "-version"]);

      // Uma versão que não se lê (build de desenvolvimento, "N-12345-g...") é recente
      if (versao.Success)
      {
        var principal = int.Parse(versao.Groups[1].Value, CultureInfo.InvariantCulture);
        var secundaria = int.Parse(versao.Groups[2].Value, CultureInfo.InvariantCulture);

        if (principal < 6 || (principal == 6 && secundaria < 1))
        {
          return false;
        }
      }

      var codificadores = ExecutarBinario("ffmpeg", ["-hide_banner", "-encoders"]);
      var filtros = ExecutarBinario("ffmpeg", ["-hide_banner", "-filters"]);

      return new[] { " libx264 ", " libx265 ", " aac ", " libwebp " }.All(nome => codificadores.Contains(nome, StringComparison.Ordinal))
        && new[] { " zscale ", " tonemap " }.All(nome => filtros.Contains(nome, StringComparison.Ordinal));
    }
    catch (Exception excecao) when (excecao is System.ComponentModel.Win32Exception or InvalidOperationException)
    {
      return false;
    }
  }

  // Executa um binário do PATH e devolve a saída padrão
  private static string ExecutarBinario(string binario, string[] argumentos)
  {
    var inicio = new ProcessStartInfo(binario)
    {
      UseShellExecute = false,
      RedirectStandardOutput = true,
      RedirectStandardError = true,
      CreateNoWindow = true,
    };

    foreach (var argumento in argumentos)
    {
      inicio.ArgumentList.Add(argumento);
    }

    using var processo = Process.Start(inicio)!;
    var saida = processo.StandardOutput.ReadToEndAsync();
    var erro = processo.StandardError.ReadToEndAsync();

    if (!processo.WaitForExit(TimeSpan.FromMinutes(2)))
    {
      processo.Kill(entireProcessTree: true);

      throw new InvalidOperationException($"{binario} passou de dois minutos.");
    }

    if (processo.ExitCode != 0)
    {
      throw new InvalidOperationException($"{binario} falhou ({processo.ExitCode}): {erro.Result}");
    }

    return saida.Result;
  }

  [GeneratedRegex(@"version\s+n?(\d+)\.(\d+)", RegexOptions.None, matchTimeoutMilliseconds: 250)]
  private static partial Regex VersaoRegex();
}

/// <summary>
/// Coleção dos testes que executam o FFmpeg, sem paralelismo: a codificação ocupa a CPU, e testes de tempo sob carga
/// ficariam instáveis.
/// </summary>
[CollectionDefinition("FFmpeg", DisableParallelization = true)]
public class FFmpegCollection;
