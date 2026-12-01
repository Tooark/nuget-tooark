using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Text;

namespace Tooark.Media.Video.Internal;

/// <summary>
/// Falha de um processo do FFmpeg: o código de saída e o fim da saída de erro.
/// </summary>
/// <remarks>
/// Fica só como exceção interna de uma exceção do Tooark, para diagnóstico: a saída de erro pode citar caminhos do
/// servidor e detalhes do arquivo, e nunca vai para a mensagem que chega a quem chamou a API.
/// </remarks>
/// <param name="message">Descrição da falha, com o código de saída e o fim da saída de erro.</param>
internal sealed class FFmpegProcessException(string message) : Exception(message);

/// <summary>
/// O processo passou do tempo máximo e foi encerrado.
/// </summary>
/// <param name="message">Descrição, com o binário e o tempo.</param>
internal sealed class FFmpegTimeoutException(string message) : Exception(message);

/// <summary>
/// O binário não pôde ser executado: não existe, não tem permissão de execução ou não é um executável.
/// </summary>
/// <param name="message">Descrição.</param>
/// <param name="inner">A falha original do sistema operacional.</param>
internal sealed class FFmpegStartException(string message, Exception inner) : Exception(message, inner);

/// <summary>
/// Executa o ffmpeg e o ffprobe sem shell, com tempo máximo, cancelamento que encerra o processo e a saída de erro
/// guardada só no fim.
/// </summary>
internal sealed class ProcessRunner
{
  #region Constants

  /// <summary>
  /// Quantos caracteres do fim da saída de erro são guardados para o diagnóstico.
  /// </summary>
  internal const int StderrTailLength = 8_192;

  #endregion

  #region Properties

  /// <summary>
  /// Maior espera pelo fim das leituras depois de o processo ser encerrado.
  /// </summary>
  internal TimeSpan DrainTimeout { get; init; } = TimeSpan.FromSeconds(10);

  #endregion

  #region Internal Methods

  /// <summary>
  /// Executa um processo até o fim.
  /// </summary>
  /// <param name="fileName">Caminho completo do executável.</param>
  /// <param name="arguments">Os argumentos, um por item, sem shell.</param>
  /// <param name="workingDirectory">A pasta de trabalho, ou nula para a atual.</param>
  /// <param name="timeout">O tempo máximo.</param>
  /// <param name="onOutputLine">Recebe cada linha da saída padrão, ou nulo para descartá-la.</param>
  /// <param name="cancellationToken">Token de cancelamento: cancelado, o processo é encerrado com os filhos.</param>
  /// <returns>Uma tarefa concluída quando o processo termina com sucesso.</returns>
  /// <exception cref="FFmpegStartException">Quando o binário não pode ser executado.</exception>
  /// <exception cref="FFmpegProcessException">Quando o processo termina com código diferente de zero.</exception>
  /// <exception cref="FFmpegTimeoutException">Quando o processo passa do tempo máximo.</exception>
  /// <exception cref="OperationCanceledException">Quando o token é cancelado.</exception>
  internal async Task RunAsync(
    string fileName,
    IReadOnlyList<string> arguments,
    string? workingDirectory,
    TimeSpan timeout,
    Action<string>? onOutputLine,
    CancellationToken cancellationToken
  )
  {
    cancellationToken.ThrowIfCancellationRequested();

    var startInfo = new ProcessStartInfo(fileName)
    {
      UseShellExecute = false,
      CreateNoWindow = true,
      RedirectStandardInput = true,
      RedirectStandardOutput = true,
      RedirectStandardError = true,
      StandardOutputEncoding = Encoding.UTF8,
      StandardErrorEncoding = Encoding.UTF8,
      WorkingDirectory = workingDirectory ?? string.Empty,
    };

    // Um argumento por item: o .NET faz a citação certa em cada sistema, e nada passa por um shell
    foreach (var argument in arguments)
    {
      startInfo.ArgumentList.Add(argument);
    }

    // O FFREPORT herdado faria o ffmpeg gravar um relatório em arquivo; as cores sujariam a saída de erro
    startInfo.Environment.Remove("FFREPORT");
    startInfo.Environment["AV_LOG_FORCE_NOCOLOR"] = "1";

    using var process = new Process { StartInfo = startInfo };

    try
    {
      process.Start();
    }
    catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or FileNotFoundException)
    {
      throw new FFmpegStartException($"The process {Path.GetFileName(fileName)} could not be started.", exception);
    }

    // Sem entrada: o ffmpeg que tentasse ler do teclado recebe o fim do arquivo
    try
    {
      process.StandardInput.Close();
    }
    catch (IOException)
    {
      // O processo já terminou e fechou a ponta dele
    }

    var stderr = new StringBuilder();
    var outputTask = ReadOutputAsync(process.StandardOutput, onOutputLine);
    var errorTask = ReadErrorAsync(process.StandardError, stderr);

    using var timeoutSource = new CancellationTokenSource(timeout);
    using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);

    try
    {
      await process.WaitForExitAsync(linkedSource.Token).ConfigureAwait(false);

      // O processo terminou, mas um filho com a saída aberta ainda seguraria as leituras: o tempo máximo e o
      // cancelamento continuam valendo até elas terminarem
      await Task.WhenAll(outputTask, errorTask).WaitAsync(linkedSource.Token).ConfigureAwait(false);
    }
    catch (OperationCanceledException) when (linkedSource.IsCancellationRequested)
    {
      Kill(process);

      // As leituras terminam com o processo encerrado. A espera tem limite, para um filho que escapou do encerramento
      // com a saída aberta não segurar o trabalho, e a falha de quem recebe as linhas não toma o lugar do cancelamento
      // nem do tempo esgotado
      await SettleAsync(Task.WhenAll(outputTask, errorTask), DrainTimeout).ConfigureAwait(false);

      cancellationToken.ThrowIfCancellationRequested();

      throw new FFmpegTimeoutException($"The process {Path.GetFileName(fileName)} exceeded {timeout.TotalSeconds:0} seconds and was stopped.");
    }

    if (process.ExitCode != 0)
    {
      throw new FFmpegProcessException(
        $"The process {Path.GetFileName(fileName)} exited with code {process.ExitCode}.{Environment.NewLine}{Tail(stderr)}"
      );
    }
  }

  /// <summary>
  /// Espera as leituras terminarem, por um tempo limitado e sem repassar a falha delas.
  /// </summary>
  /// <param name="readers">As leituras da saída padrão e da saída de erro.</param>
  /// <param name="limit">A maior espera.</param>
  internal static async Task SettleAsync(Task readers, TimeSpan limit)
  {
    try
    {
      await readers.WaitAsync(limit).ConfigureAwait(false);
    }
    catch (Exception)
    {
      // Passou do limite, ou quem recebe as linhas falhou: quem chamou já vai lançar o cancelamento ou o tempo
      // esgotado. A falha que chegar depois fica observada, para não virar exceção de tarefa esquecida
      _ = readers.ContinueWith(
        static task => _ = task.Exception,
        CancellationToken.None,
        TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
        TaskScheduler.Default);
    }
  }

  #endregion

  #region Private Methods

  /// <summary>
  /// Encerra o processo e os filhos, sem falhar se ele já terminou.
  /// </summary>
  /// <param name="process">O processo.</param>
  private static void Kill(Process process)
  {
    try
    {
      process.Kill(entireProcessTree: true);
      process.WaitForExit(TimeSpan.FromSeconds(10));
    }
    catch (InvalidOperationException)
    {
      // Já tinha terminado
    }
    catch (Win32Exception)
    {
      // Terminando, ou sem permissão sobre um filho: o processo principal já recebeu o sinal
    }
  }

  /// <summary>
  /// Lê a saída padrão linha a linha.
  /// </summary>
  /// <param name="reader">A saída padrão.</param>
  /// <param name="onLine">Recebe cada linha, ou nulo para descartá-la.</param>
  /// <returns>A tarefa da leitura.</returns>
  private static async Task ReadOutputAsync(StreamReader reader, Action<string>? onLine)
  {
    string? line;
    ExceptionDispatchInfo? failure = null;

    while ((line = await reader.ReadLineAsync().ConfigureAwait(false)) is not null)
    {
      if (failure is not null)
      {
        continue;
      }

      try
      {
        onLine?.Invoke(line);
      }
      catch (Exception exception)
      {
        // A leitura continua até o fim: com a saída parada, o processo bloquearia ao escrever, até o tempo máximo. A
        // falha de quem recebe as linhas aparece quando o processo termina
        failure = ExceptionDispatchInfo.Capture(exception);
      }
    }

    failure?.Throw();
  }

  /// <summary>
  /// Lê a saída de erro, guardando só o fim, para que um processo falante não ocupe memória sem limite.
  /// </summary>
  /// <param name="reader">A saída de erro.</param>
  /// <param name="tail">Onde guardar o fim.</param>
  /// <returns>A tarefa da leitura.</returns>
  private static async Task ReadErrorAsync(StreamReader reader, StringBuilder tail)
  {
    var buffer = new char[4_096];
    int read;

    while ((read = await reader.ReadAsync(buffer).ConfigureAwait(false)) > 0)
    {
      lock (tail)
      {
        tail.Append(buffer, 0, read);

        if (tail.Length > StderrTailLength * 2)
        {
          tail.Remove(0, tail.Length - StderrTailLength);
        }
      }
    }
  }

  /// <summary>
  /// O fim da saída de erro, sem caracteres de controle além da quebra de linha.
  /// </summary>
  /// <param name="stderr">A saída de erro guardada.</param>
  /// <returns>O fim, com no máximo <see cref="StderrTailLength"/> caracteres.</returns>
  internal static string Tail(StringBuilder stderr)
  {
    string text;

    lock (stderr)
    {
      text = stderr.Length > StderrTailLength ? stderr.ToString(stderr.Length - StderrTailLength, StderrTailLength) : stderr.ToString();
    }

    return new string([.. text.Select(character => char.IsControl(character) && character != '\n' ? ' ' : character)]).Trim();
  }

  #endregion
}
