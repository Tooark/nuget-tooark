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
/// de imagens) e não abre rede nem outro protocolo, nem a partir de uma referência dentro do arquivo. Leva também
/// <c>-codec_whitelist</c> com os decodificadores dos codecs aceitos: nenhum outro decodificador abre o arquivo.
/// </para>
/// <para>
/// As cores do original entram como nomes de uma lista fixa (<see cref="VideoColor"/>), e nunca como o texto que o
/// arquivo declara.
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

  /// <summary>
  /// Decodificadores do empacotamento, que só lê os MP4 gerados pelo próprio pacote.
  /// </summary>
  internal const string PackageWhitelist = "h264,hevc,aac,aac_fixed";

  /// <summary>
  /// Parâmetros do libx265 na série HDR: segmentos independentes (GOP fechado, quadro-chave forçado como IDR, sem
  /// quadro-chave por troca de cena) e o tier principal, que os aparelhos tocam, sem o log do x265 na saída de erro.
  /// </summary>
  internal const string HevcParameters = "log-level=error:open-gop=0:scenecut=0:forced-idr=1:high-tier=0";

  /// <summary>
  /// O que a análise pede ao ffprobe: só os campos que o <see cref="FFprobeParser"/> lê. Os outros, como os textos que o
  /// arquivo traz, podem ter o tamanho do arquivo.
  /// </summary>
  /// <remarks>
  /// A rotação é pedida com a lista inteira dos dados laterais, que é curta. O nome que pede só ela
  /// (<c>stream_side_data=rotation</c>) não existe antes do FFmpeg 5.1, e o ffprobe recusa todo vídeo quando não conhece um
  /// dos nomes.
  /// </remarks>
  internal const string ProbeEntries =
    "format=duration,bit_rate" +
    ":stream=index,codec_type,codec_name,width,height,sample_aspect_ratio,avg_frame_rate,r_frame_rate,duration," +
    "color_range,color_space,color_transfer,color_primaries" +
    ":stream_disposition=attached_pic:stream_side_data_list:stream_tags=rotate";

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
  /// <param name="whitelist">Os decodificadores liberados, separados por vírgula.</param>
  /// <returns>Os argumentos.</returns>
  internal static IReadOnlyList<string> Probe(string input, EVideoContainer container, string whitelist)
  {
    return
    [
      "-hide_banner", "-loglevel", "error",
      .. Input(input, container, whitelist),
      "-print_format", "json", "-show_entries", ProbeEntries,
    ];
  }

  /// <summary>
  /// Argumentos da lista de codificadores do ffmpeg, para conferir os que o pacote usa.
  /// </summary>
  /// <returns>Os argumentos.</returns>
  internal static IReadOnlyList<string> Encoders() => ["-hide_banner", "-loglevel", "error", "-encoders"];

  /// <summary>
  /// Argumentos da lista de filtros do ffmpeg, para conferir os da conversão do HDR.
  /// </summary>
  /// <returns>Os argumentos.</returns>
  internal static IReadOnlyList<string> Filters() => ["-hide_banner", "-loglevel", "error", "-filters"];

  /// <summary>
  /// Argumentos da versão, para conferir que o binário executa.
  /// </summary>
  /// <returns>Os argumentos.</returns>
  internal static IReadOnlyList<string> Version() => ["-hide_banner", "-loglevel", "error", "-version"];

  /// <summary>
  /// Argumentos da codificação de uma série de versões (todas SDR ou todas HDR) num processo só, cada uma num MP4.
  /// </summary>
  /// <remarks>
  /// <para>
  /// A entrada é decodificada uma vez e dividida (<c>split</c>) para cada versão. Os quadros-chave são forçados a cada
  /// <see cref="MediaVideoOptions.SegmentDurationSeconds"/> em todas as versões, sem quadro-chave por troca de cena, para
  /// que os segmentos do HLS comecem no mesmo instante em todas e o player troque de versão no limite de um segmento. O
  /// áudio é opcional (<c>0:a:0?</c>), e os metadados e capítulos saem (o GPS que os celulares gravam no vídeo).
  /// </para>
  /// <para>
  /// A série SDR sai em H.264 de 8 bits; de um original em HDR, com os tons convertidos para BT.709
  /// (<see cref="ToneMap"/>) e marcada como BT.709. A série HDR sai em HEVC Main 10 com a tag <c>hvc1</c>, a
  /// transferência, as primárias e a matriz do original, e os mesmos quadros-chave da SDR. Cada série roda num processo
  /// próprio: os codificadores das duas no mesmo processo disputam os núcleos e levam mais que a soma.
  /// </para>
  /// </remarks>
  /// <param name="input">Caminho completo da entrada.</param>
  /// <param name="container">O contêiner reconhecido pela assinatura.</param>
  /// <param name="plans">As versões da série, todas com a mesma faixa dinâmica.</param>
  /// <param name="outputs">Caminho relativo do MP4 de cada versão, na mesma ordem.</param>
  /// <param name="options">As opções.</param>
  /// <param name="limit">Duração máxima da saída.</param>
  /// <param name="whitelist">Os decodificadores liberados, separados por vírgula.</param>
  /// <param name="source">As cores do original.</param>
  /// <param name="stream">O fluxo de vídeo escolhido pela análise, como <c>0:1</c>.</param>
  /// <returns>Os argumentos.</returns>
  internal static IReadOnlyList<string> Encode(
    string input,
    EVideoContainer container,
    IReadOnlyList<RenditionPlan> plans,
    IReadOnlyList<string> outputs,
    MediaVideoOptions options,
    TimeSpan limit,
    string whitelist,
    VideoColor source,
    string stream
  )
  {
    var arguments = new List<string> { "-hide_banner", "-nostdin", "-loglevel", "error", "-y" };

    if (options.Threads > 0)
    {
      arguments.AddRange(["-threads", Number(options.Threads)]);
    }

    var hdr = plans[0].Hdr;
    var toneMap = !hdr && source.DynamicRange != EVideoDynamicRange.Sdr ? ToneMap(source) : null;

    arguments.AddRange(Input(input, container, whitelist));
    arguments.AddRange(["-filter_complex", FilterGraph(plans, toneMap, stream)]);

    var keyframes = $"expr:gte(t,n_forced*{Number(options.SegmentDurationSeconds)})";

    for (var index = 0; index < plans.Count; index++)
    {
      var plan = plans[index];

      arguments.AddRange(["-map", $"[v{index}]", "-map", "0:a:0?"]);
      arguments.AddRange(hdr ? Hevc(options, source) : H264(options, toneMap is not null));
      arguments.AddRange(
      [
        "-maxrate", $"{Number(plan.MaxBitrateKbps)}k", "-bufsize", $"{Number(plan.MaxBitrateKbps * 2)}k",
        "-force_key_frames", keyframes,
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
      arguments.AddRange(
      [
        "-codec_whitelist", PackageWhitelist, "-protocol_whitelist", "file", "-format_whitelist", "mov", "-f", "mov",
        "-i", $"file:{input}",
      ]);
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
  /// <param name="whitelist">Os decodificadores liberados, separados por vírgula.</param>
  /// <param name="source">As cores do original: de um original em HDR, o pôster tem os tons convertidos para SDR.</param>
  /// <param name="stream">O fluxo de vídeo escolhido pela análise, como <c>0:1</c>.</param>
  /// <returns>Os argumentos.</returns>
  internal static IReadOnlyList<string> Poster(
    string input,
    EVideoContainer container,
    TimeSpan position,
    int width,
    int height,
    EVideoPoster format,
    string output,
    string whitelist,
    VideoColor source,
    string stream
  )
  {
    var arguments = new List<string> { "-hide_banner", "-nostdin", "-loglevel", "error", "-y", "-ss", Seconds(position) };
    var scale = $"scale={Number(width)}:{Number(height)}";

    arguments.AddRange(Input(input, container, whitelist));
    arguments.AddRange(
    [
      "-map", stream, "-frames:v", "1",
      "-vf", source.DynamicRange == EVideoDynamicRange.Sdr ? $"{scale},setsar=1" : $"{scale},{ToneMap(source)},setsar=1",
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
  /// <remarks>
  /// Com a conversão do HDR, a entrada é reduzida para a maior versão antes dela, que trabalha em ponto flutuante e
  /// custaria quatro vezes mais num 4K. Na série HDR, cada versão fica em 10 bits.
  /// </remarks>
  /// <param name="plans">As versões, todas com a mesma faixa dinâmica.</param>
  /// <param name="toneMap">A conversão do HDR para SDR, ou nula.</param>
  /// <param name="stream">O fluxo de vídeo escolhido pela análise, como <c>0:1</c>.</param>
  /// <returns>O grafo, como <c>[0:v:0]split=2[s0][s1];[s0]scale=1280:720,setsar=1[v0];...</c>.</returns>
  internal static string FilterGraph(IReadOnlyList<RenditionPlan> plans, string? toneMap, string stream)
  {
    var tenBits = plans[0].Hdr ? ",format=yuv420p10le" : string.Empty;
    var head = toneMap is null ? $"[{stream}]" : $"[{stream}]scale={Number(plans[0].Width)}:{Number(plans[0].Height)},{toneMap},";

    if (plans.Count == 1)
    {
      // Com a conversão, a entrada já está no tamanho da versão
      var scale = toneMap is null ? $"scale={Number(plans[0].Width)}:{Number(plans[0].Height)}," : string.Empty;

      return $"{head}{scale}setsar=1{tenBits}[v0]";
    }

    var graph = new StringBuilder();

    graph.Append(CultureInfo.InvariantCulture, $"{head}split={plans.Count}");

    for (var index = 0; index < plans.Count; index++)
    {
      graph.Append(CultureInfo.InvariantCulture, $"[s{index}]");
    }

    for (var index = 0; index < plans.Count; index++)
    {
      graph.Append(CultureInfo.InvariantCulture, $";[s{index}]scale={plans[index].Width}:{plans[index].Height},setsar=1{tenBits}[v{index}]");
    }

    return graph.ToString();
  }

  /// <summary>
  /// Conversão dos tons de um original em HDR para SDR em BT.709.
  /// </summary>
  /// <remarks>
  /// O <c>zscale</c> (da biblioteca zimg) leva o vídeo para luz linear com a transferência, as primárias, a matriz e a
  /// faixa do original, troca as primárias para BT.709, o <c>tonemap</c> comprime os realces com a curva Hable sem
  /// dessaturar, e o <c>zscale</c> volta para BT.709 em 8 bits. Sem isso, o H.264 de 8 bits mostraria o sinal PQ ou HLG
  /// como se fosse BT.709, com as cores lavadas.
  /// </remarks>
  /// <param name="source">As cores do original, em HDR.</param>
  /// <returns>A cadeia de filtros.</returns>
  internal static string ToneMap(VideoColor source)
  {
    var range = source.FullRange ? "pc" : "tv";

    return $"zscale=tin={source.Transfer}:pin={source.Primaries}:min={source.Matrix}:rin={range}:t=linear:npl=100,"
      + "format=gbrpf32le,zscale=p=bt709,tonemap=tonemap=hable:desat=0,zscale=t=bt709:m=bt709:r=tv,format=yuv420p";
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
  /// Argumentos de uma entrada: só os decodificadores liberados, só o protocolo de arquivo, só o demuxer escolhido, e o
  /// caminho com <c>file:</c>.
  /// </summary>
  /// <param name="input">Caminho completo da entrada.</param>
  /// <param name="container">O contêiner reconhecido pela assinatura.</param>
  /// <param name="whitelist">Os decodificadores liberados, separados por vírgula.</param>
  /// <returns>Os argumentos.</returns>
  private static string[] Input(string input, EVideoContainer container, string whitelist)
  {
    var demuxer = Demuxer(container);

    return
    [
      "-codec_whitelist", whitelist,
      "-protocol_whitelist", "file", "-format_whitelist", demuxer, "-f", demuxer, "-i", $"file:{input}",
    ];
  }

  /// <summary>
  /// Codificação de uma versão SDR: H.264 High de 8 bits, marcada como BT.709 quando os tons foram convertidos.
  /// </summary>
  /// <param name="options">As opções.</param>
  /// <param name="toneMapped">Se os tons do original em HDR foram convertidos.</param>
  /// <returns>Os argumentos.</returns>
  private static string[] H264(MediaVideoOptions options, bool toneMapped)
  {
    string[] codec =
    [
      "-c:v", "libx264", "-preset", options.ResolvePreset(), "-crf", Number(options.Crf),
      "-profile:v", "high", "-pix_fmt", "yuv420p", "-sc_threshold", "0",
    ];

    return toneMapped ? [.. codec, "-color_primaries", "bt709", "-color_trc", "bt709", "-colorspace", "bt709"] : codec;
  }

  /// <summary>
  /// Codificação de uma versão HDR: HEVC Main 10 com a tag <c>hvc1</c> (a que o Safari e os aparelhos da Apple tocam) e
  /// as cores do original.
  /// </summary>
  /// <param name="options">As opções.</param>
  /// <param name="source">As cores do original.</param>
  /// <returns>Os argumentos.</returns>
  private static string[] Hevc(MediaVideoOptions options, VideoColor source)
  {
    return
    [
      "-c:v", "libx265", "-preset", options.ResolvePreset(), "-crf", Number(options.HdrCrf),
      "-profile:v", "main10", "-pix_fmt", "yuv420p10le", "-tag:v", "hvc1",
      "-color_primaries", source.Primaries, "-color_trc", source.Transfer, "-colorspace", source.Matrix,
      "-x265-params", HevcParameters,
    ];
  }

  /// <summary>
  /// Formata um inteiro sem separador de milhar, em qualquer cultura.
  /// </summary>
  /// <param name="value">O número.</param>
  /// <returns>O texto.</returns>
  private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

  #endregion
}
