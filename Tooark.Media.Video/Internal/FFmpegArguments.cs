using System.Globalization;
using System.Text;
using Tooark.Media.Video.Enums;
using Tooark.Media.Video.Options;

namespace Tooark.Media.Video.Internal;

/// <summary>
/// Montagem dos argumentos do ffprobe e do ffmpeg.
/// </summary>
/// <remarks>
/// <para>
/// Os argumentos vão para o <c>ProcessStartInfo.ArgumentList</c>, um por item, sem shell: nenhum texto passa por um
/// interpretador de comandos. Nenhum texto do usuário entra nos argumentos: a entrada é um caminho completo já
/// conferido, com o prefixo <c>file:</c> (o protocolo de arquivo, e nunca outro), e as saídas são nomes fixos do
/// pacote, relativos à pasta de trabalho do processo, para que um <c>%</c> no caminho da pasta nunca vire um marcador
/// do muxer de HLS.
/// </para>
/// <para>
/// Toda entrada leva <c>-protocol_whitelist file</c>, <c>-format_whitelist</c> e <c>-f</c> com o demuxer escolhido pela
/// assinatura: o ffmpeg não sonda o formato, não abre outro demuxer (playlist HLS, lista de concatenação, sequência
/// de imagens) e não abre rede nem outro protocolo, nem a partir de uma referência dentro do arquivo.
/// </para>
/// </remarks>
internal static class FFmpegArguments
{
  #region Constants

  /// <summary>
  /// Taxa de bits do áudio AAC, em kbit/s.
  /// </summary>
  internal const int AudioBitrateKbps = 128;

  /// <summary>
  /// Qualidade do pôster em WebP, de 0 a 100.
  /// </summary>
  internal const int PosterWebPQuality = 80;

  /// <summary>
  /// Qualidade do pôster em JPEG, na escala do mjpeg (2 é a melhor).
  /// </summary>
  internal const int PosterJpegQuality = 3;

  #endregion

  #region Internal Methods

  /// <summary>
  /// Demuxer do FFmpeg para o contêiner.
  /// </summary>
  /// <param name="container">O contêiner reconhecido pela assinatura.</param>
  /// <returns><c>mov</c> para MP4 e MOV; <c>matroska</c> para WebM e MKV.</returns>
  internal static string Demuxer(EVideoContainer container) =>
    container is EVideoContainer.Mp4 or EVideoContainer.QuickTime ? "mov" : "matroska";

  /// <summary>
  /// Argumentos da análise com o ffprobe, em JSON.
  /// </summary>
  /// <param name="input">Caminho completo da entrada.</param>
  /// <param name="container">O contêiner reconhecido pela assinatura.</param>
  /// <returns>Os argumentos.</returns>
  internal static IReadOnlyList<string> Probe(string input, EVideoContainer container)
  {
    return
    [
      "-hide_banner", "-loglevel", "error",
      .. Input(input, container),
      "-print_format", "json", "-show_format", "-show_streams",
    ];
  }

  /// <summary>
  /// Argumentos da lista de codificadores do ffmpeg, para conferir os que o pacote usa.
  /// </summary>
  /// <returns>Os argumentos.</returns>
  internal static IReadOnlyList<string> Encoders() => ["-hide_banner", "-loglevel", "error", "-encoders"];

  /// <summary>
  /// Argumentos da versão, para conferir que o binário executa.
  /// </summary>
  /// <returns>Os argumentos.</returns>
  internal static IReadOnlyList<string> Version() => ["-hide_banner", "-loglevel", "error", "-version"];

  /// <summary>
  /// Argumentos da codificação de todas as versões num processo só, cada uma num MP4.
  /// </summary>
  /// <remarks>
  /// A entrada é decodificada uma vez e dividida (<c>split</c>) para cada versão. Os quadros-chave são forçados a cada
  /// <see cref="MediaVideoOptions.SegmentDurationSeconds"/> em todas as versões, sem quadro-chave por troca de cena, para
  /// que os segmentos do HLS comecem no mesmo instante em todas e o player troque de versão no limite de um segmento. O
  /// áudio é opcional (<c>0:a:0?</c>), e os metadados e capítulos saem (o GPS que os celulares gravam no vídeo).
  /// </remarks>
  /// <param name="input">Caminho completo da entrada.</param>
  /// <param name="container">O contêiner reconhecido pela assinatura.</param>
  /// <param name="plans">As versões.</param>
  /// <param name="outputs">Caminho relativo do MP4 de cada versão, na mesma ordem.</param>
  /// <param name="options">As opções.</param>
  /// <param name="limit">Duração máxima da saída.</param>
  /// <returns>Os argumentos.</returns>
  internal static IReadOnlyList<string> Encode(
    string input,
    EVideoContainer container,
    IReadOnlyList<RenditionPlan> plans,
    IReadOnlyList<string> outputs,
    MediaVideoOptions options,
    TimeSpan limit
  )
  {
    var arguments = new List<string> { "-hide_banner", "-nostdin", "-loglevel", "error", "-y" };

    if (options.Threads > 0)
    {
      arguments.AddRange(["-threads", Number(options.Threads)]);
    }

    arguments.AddRange(Input(input, container));
    arguments.AddRange(["-filter_complex", FilterGraph(plans)]);

    var keyframes = $"expr:gte(t,n_forced*{Number(options.SegmentDurationSeconds)})";

    for (var index = 0; index < plans.Count; index++)
    {
      var plan = plans[index];

      arguments.AddRange(
      [
        "-map", $"[v{index}]", "-map", "0:a:0?",
        "-c:v", "libx264", "-preset", options.Preset.Trim(), "-crf", Number(options.Crf),
        "-maxrate", $"{Number(plan.MaxBitrateKbps)}k", "-bufsize", $"{Number(plan.MaxBitrateKbps * 2)}k",
        "-profile:v", "high", "-pix_fmt", "yuv420p",
        "-force_key_frames", keyframes, "-sc_threshold", "0",
        "-fpsmax", Number(options.MaxFrameRate),
        "-c:a", "aac", "-b:a", $"{Number(AudioBitrateKbps)}k", "-ac", "2",
        "-map_metadata", "-1", "-map_chapters", "-1", "-sn", "-dn",
        "-t", Seconds(limit),
      ]);

      if (options.Threads > 0)
      {
        arguments.AddRange(["-threads", Number(options.Threads)]);
      }

      arguments.AddRange(["-movflags", "+faststart", "-f", "mp4", $"file:{outputs[index]}"]);
    }

    // O progresso sai na saída padrão, uma chave por linha; as estatísticas da saída de erro ficam desligadas
    arguments.AddRange(["-progress", "pipe:1", "-nostats"]);

    return arguments;
  }

  /// <summary>
  /// Argumentos do empacotamento em HLS com segmentos CMAF (fMP4), por cópia dos MP4 já codificados.
  /// </summary>
  /// <remarks>
  /// Roda com a pasta de trabalho em <c>hls/</c>: a playlist principal sai em <c>master.m3u8</c>, e cada versão numa
  /// pasta com o nome dela, com a playlist (<c>index.m3u8</c>), o segmento de inicialização e os segmentos. Nada é
  /// codificado de novo: leva segundos.
  /// </remarks>
  /// <param name="plans">As versões.</param>
  /// <param name="inputs">Caminho relativo do MP4 de cada versão, a partir de <c>hls/</c>, na mesma ordem.</param>
  /// <param name="hasAudio">Se o vídeo tem áudio.</param>
  /// <param name="segmentSeconds">Duração dos segmentos.</param>
  /// <returns>Os argumentos.</returns>
  internal static IReadOnlyList<string> Package(IReadOnlyList<RenditionPlan> plans, IReadOnlyList<string> inputs, bool hasAudio, int segmentSeconds)
  {
    var arguments = new List<string> { "-hide_banner", "-nostdin", "-loglevel", "error", "-y" };

    foreach (var input in inputs)
    {
      arguments.AddRange(["-protocol_whitelist", "file", "-format_whitelist", "mov", "-f", "mov", "-i", $"file:{input}"]);
    }

    var streams = new List<string>();

    for (var index = 0; index < plans.Count; index++)
    {
      arguments.AddRange(["-map", $"{Number(index)}:v:0"]);

      if (hasAudio)
      {
        arguments.AddRange(["-map", $"{Number(index)}:a:0"]);
      }

      streams.Add(hasAudio ? $"v:{index},a:{index},name:{plans[index].Name}" : $"v:{index},name:{plans[index].Name}");
    }

    arguments.AddRange(
    [
      "-c", "copy",
      "-f", "hls",
      "-hls_time", Number(segmentSeconds),
      "-hls_playlist_type", "vod",
      "-hls_segment_type", "fmp4",
      "-hls_flags", "independent_segments",
      "-hls_fmp4_init_filename", "init.mp4",
      "-hls_segment_filename", "%v/segment_%05d.m4s",
      "-master_pl_name", "master.m3u8",
      "-var_stream_map", string.Join(' ', streams),
      "%v/index.m3u8",
    ]);

    return arguments;
  }

  /// <summary>
  /// Argumentos do pôster: um quadro, redimensionado para a maior versão.
  /// </summary>
  /// <param name="input">Caminho completo da entrada.</param>
  /// <param name="container">O contêiner reconhecido pela assinatura.</param>
  /// <param name="position">Momento do quadro.</param>
  /// <param name="width">Largura do pôster.</param>
  /// <param name="height">Altura do pôster.</param>
  /// <param name="format">Formato do pôster.</param>
  /// <param name="output">Caminho relativo do pôster.</param>
  /// <returns>Os argumentos.</returns>
  internal static IReadOnlyList<string> Poster(
    string input,
    EVideoContainer container,
    TimeSpan position,
    int width,
    int height,
    EVideoPoster format,
    string output
  )
  {
    var arguments = new List<string> { "-hide_banner", "-nostdin", "-loglevel", "error", "-y", "-ss", Seconds(position) };

    arguments.AddRange(Input(input, container));
    arguments.AddRange(
    [
      "-map", "0:v:0", "-frames:v", "1",
      "-vf", $"scale={Number(width)}:{Number(height)},setsar=1",
      "-map_metadata", "-1",
    ]);

    arguments.AddRange(format == EVideoPoster.Jpeg
      ? ["-c:v", "mjpeg", "-q:v", Number(PosterJpegQuality), "-f", "mjpeg", $"file:{output}"]
      : ["-c:v", "libwebp", "-quality", Number(PosterWebPQuality), "-f", "webp", $"file:{output}"]);

    return arguments;
  }

  /// <summary>
  /// Grafo de filtros da codificação: a entrada dividida e redimensionada para cada versão.
  /// </summary>
  /// <param name="plans">As versões.</param>
  /// <returns>O grafo, como <c>[0:v:0]split=2[s0][s1];[s0]scale=1280:720,setsar=1[v0];...</c>.</returns>
  internal static string FilterGraph(IReadOnlyList<RenditionPlan> plans)
  {
    var graph = new StringBuilder();

    if (plans.Count == 1)
    {
      return $"[0:v:0]scale={Number(plans[0].Width)}:{Number(plans[0].Height)},setsar=1[v0]";
    }

    graph.Append(CultureInfo.InvariantCulture, $"[0:v:0]split={plans.Count}");

    for (var index = 0; index < plans.Count; index++)
    {
      graph.Append(CultureInfo.InvariantCulture, $"[s{index}]");
    }

    for (var index = 0; index < plans.Count; index++)
    {
      graph.Append(CultureInfo.InvariantCulture, $";[s{index}]scale={plans[index].Width}:{plans[index].Height},setsar=1[v{index}]");
    }

    return graph.ToString();
  }

  /// <summary>
  /// Formata uma duração em segundos, com ponto decimal, para <c>-t</c> e <c>-ss</c>.
  /// </summary>
  /// <param name="value">A duração.</param>
  /// <returns>Os segundos, com até três casas.</returns>
  internal static string Seconds(TimeSpan value) =>
    Math.Max(0, value.TotalSeconds).ToString("0.###", CultureInfo.InvariantCulture);

  #endregion

  #region Private Methods

  /// <summary>
  /// Argumentos de uma entrada: só o protocolo de arquivo, só o demuxer escolhido, e o caminho com <c>file:</c>.
  /// </summary>
  /// <param name="input">Caminho completo da entrada.</param>
  /// <param name="container">O contêiner reconhecido pela assinatura.</param>
  /// <returns>Os argumentos.</returns>
  private static string[] Input(string input, EVideoContainer container)
  {
    var demuxer = Demuxer(container);

    return ["-protocol_whitelist", "file", "-format_whitelist", demuxer, "-f", demuxer, "-i", $"file:{input}"];
  }

  /// <summary>
  /// Formata um inteiro sem separador de milhar, em qualquer cultura.
  /// </summary>
  /// <param name="value">O número.</param>
  /// <returns>O texto.</returns>
  private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

  #endregion
}
