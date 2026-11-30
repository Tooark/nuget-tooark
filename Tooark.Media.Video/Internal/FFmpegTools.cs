using System.Text.RegularExpressions;
using Tooark.Exceptions;
using Tooark.Media.Video.Options;

namespace Tooark.Media.Video.Internal;

/// <summary>
/// Os binários do FFmpeg já localizados e conferidos, com os codificadores disponíveis.
/// </summary>
/// <param name="FFmpeg">Caminho completo do ffmpeg.</param>
/// <param name="FFprobe">Caminho completo do ffprobe.</param>
/// <param name="Encoders">Codificadores do ffmpeg.</param>
internal sealed record FFmpegToolSet(string FFmpeg, string FFprobe, IReadOnlySet<string> Encoders)
{
  /// <summary>
  /// Exige um codificador do ffmpeg.
  /// </summary>
  /// <param name="encoder">O nome do codificador, como <c>libwebp</c>.</param>
  /// <exception cref="InternalServerErrorException">Quando o ffmpeg instalado não tem o codificador.</exception>
  internal void Require(string encoder)
  {
    if (!Encoders.Contains(encoder))
    {
      throw new InternalServerErrorException($"Media.Video.EncoderNotAvailable;{encoder}");
    }
  }
}

/// <summary>
/// Localiza e confere o ffmpeg e o ffprobe uma vez, no primeiro uso.
/// </summary>
/// <remarks>
/// Os binários são resolvidos para o caminho completo (o configurado, ou o primeiro encontrado no <c>PATH</c>) e
/// executados uma vez: o ffmpeg lista os codificadores, e o ffprobe mostra a versão. Só o sucesso fica guardado: um
/// FFmpeg instalado depois da falha é encontrado na chamada seguinte, sem reiniciar a aplicação.
/// </remarks>
/// <param name="options">As opções, com os caminhos.</param>
/// <param name="runner">O executor dos processos.</param>
internal sealed partial class FFmpegTools(MediaVideoOptions options, ProcessRunner runner)
{
  #region Constants

  /// <summary>
  /// Codificadores que toda versão usa.
  /// </summary>
  internal static readonly string[] RequiredEncoders = ["libx264", "aac"];

  /// <summary>
  /// Tempo máximo das execuções de conferência.
  /// </summary>
  private static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(30);

  #endregion

  #region Private Fields

  /// <summary>
  /// Trava da conferência, para que chamadas simultâneas não executem os binários mais de uma vez.
  /// </summary>
  private readonly SemaphoreSlim _gate = new(1, 1);

  /// <summary>
  /// Os binários conferidos, depois do primeiro sucesso.
  /// </summary>
  private FFmpegToolSet? _tools;

  #endregion

  #region Internal Methods

  /// <summary>
  /// Obtém os binários conferidos, conferindo no primeiro uso.
  /// </summary>
  /// <param name="cancellationToken">Token de cancelamento.</param>
  /// <returns>Os binários e os codificadores.</returns>
  /// <exception cref="InternalServerErrorException">Quando um binário não existe ou não executa, ou falta um codificador obrigatório.</exception>
  internal async Task<FFmpegToolSet> GetAsync(CancellationToken cancellationToken)
  {
    if (_tools is not null)
    {
      return _tools;
    }

    await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

    try
    {
      if (_tools is not null)
      {
        return _tools;
      }

      var ffmpeg = Locate(options.FFmpegPath, "ffmpeg");
      var ffprobe = Locate(options.FFprobePath, "ffprobe");

      var encoders = new HashSet<string>(StringComparer.Ordinal);

      await RunCheckAsync(ffmpeg, "ffmpeg", FFmpegArguments.Encoders(), line => AddEncoder(encoders, line), cancellationToken).ConfigureAwait(false);
      await RunCheckAsync(ffprobe, "ffprobe", FFmpegArguments.Version(), null, cancellationToken).ConfigureAwait(false);

      var tools = new FFmpegToolSet(ffmpeg, ffprobe, encoders);

      foreach (var encoder in RequiredEncoders)
      {
        tools.Require(encoder);
      }

      return _tools = tools;
    }
    finally
    {
      _gate.Release();
    }
  }

  /// <summary>
  /// Resolve o caminho completo de um binário: o configurado, ou o primeiro encontrado no <c>PATH</c>.
  /// </summary>
  /// <param name="configured">O caminho configurado, ou nulo.</param>
  /// <param name="name">O nome do binário, sem extensão.</param>
  /// <returns>O caminho completo.</returns>
  /// <exception cref="InternalServerErrorException">Quando o binário não é encontrado.</exception>
  internal static string Locate(string? configured, string name)
  {
    if (configured is not null)
    {
      return File.Exists(configured) ? configured : throw new InternalServerErrorException($"Media.Video.BinaryNotFound;{name}");
    }

    var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
    string[] candidates = OperatingSystem.IsWindows() ? [$"{name}.exe", name] : [name];

    foreach (var directory in path.Split(System.IO.Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
    {
      // Uma entrada relativa do PATH dependeria da pasta atual do processo: fica de fora
      var folder = directory.Trim('"');

      if (!System.IO.Path.IsPathFullyQualified(folder))
      {
        continue;
      }

      foreach (var candidate in candidates)
      {
        var full = System.IO.Path.Combine(folder, candidate);

        if (File.Exists(full))
        {
          return full;
        }
      }
    }

    throw new InternalServerErrorException($"Media.Video.BinaryNotFound;{name}");
  }

  /// <summary>
  /// Lê o nome do codificador de uma linha do <c>ffmpeg -encoders</c>, como <c> V....D libx264  libx264 H.264</c>.
  /// </summary>
  /// <param name="encoders">Onde guardar o nome.</param>
  /// <param name="line">A linha.</param>
  internal static void AddEncoder(ISet<string> encoders, string line)
  {
    var match = EncoderLine().Match(line);

    if (match.Success)
    {
      encoders.Add(match.Groups[1].Value);
    }
  }

  #endregion

  #region Private Methods

  /// <summary>
  /// Executa um binário para conferi-lo, convertendo as falhas na chave de mensagem.
  /// </summary>
  /// <param name="fileName">O caminho completo.</param>
  /// <param name="name">O nome do binário, para a mensagem.</param>
  /// <param name="arguments">Os argumentos.</param>
  /// <param name="onLine">Recebe cada linha da saída padrão.</param>
  /// <param name="cancellationToken">Token de cancelamento.</param>
  private async Task RunCheckAsync(string fileName, string name, IReadOnlyList<string> arguments, Action<string>? onLine, CancellationToken cancellationToken)
  {
    try
    {
      await runner.RunAsync(fileName, arguments, null, CheckTimeout, onLine, cancellationToken).ConfigureAwait(false);
    }
    catch (Exception exception) when (exception is FFmpegStartException or FFmpegProcessException or FFmpegTimeoutException)
    {
      throw new InternalServerErrorException($"Media.Video.BinaryNotFound;{name}", exception);
    }
  }

  /// <summary>
  /// Linha de um codificador: seis caracteres de capacidades, começando pelo tipo (V, A ou S), e o nome.
  /// </summary>
  [GeneratedRegex(@"^\s*[VAS][A-Z.]{5}\s+(\S+)", RegexOptions.None, matchTimeoutMilliseconds: 250)]
  private static partial Regex EncoderLine();

  #endregion
}
