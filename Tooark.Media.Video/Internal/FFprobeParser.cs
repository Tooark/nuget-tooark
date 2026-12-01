using System.Globalization;
using System.Text.Json;
using Tooark.Media.Video.Enums;

namespace Tooark.Media.Video.Internal;

/// <summary>
/// O que interessa da saída do ffprobe.
/// </summary>
/// <param name="Width">Largura guardada do vídeo.</param>
/// <param name="Height">Altura guardada do vídeo.</param>
/// <param name="Rotation">Rotação de exibição, em graus: 0, 90, 180 ou 270.</param>
/// <param name="VideoCodec">Codec do vídeo.</param>
/// <param name="AudioCodec">Codec do áudio, ou nulo sem áudio.</param>
/// <param name="Duration">Duração declarada, ou nula.</param>
/// <param name="FrameRate">Quadros por segundo, ou nulo.</param>
/// <param name="Bitrate">Taxa de bits total, ou nula.</param>
/// <param name="Color">As cores do fluxo de vídeo.</param>
/// <param name="VideoIndex">Índice do fluxo de vídeo no arquivo, ou nulo quando o ffprobe não o informa.</param>
/// <param name="PixelAspect">Proporção do pixel (largura sobre altura): 1 no pixel quadrado.</param>
internal sealed record ProbeData(
  int Width,
  int Height,
  int Rotation,
  string VideoCodec,
  string? AudioCodec,
  TimeSpan? Duration,
  double? FrameRate,
  long? Bitrate,
  VideoColor? Color = null,
  int? VideoIndex = null,
  double PixelAspect = 1
)
{
  /// <summary>
  /// Fluxo de vídeo para o ffmpeg: o que a análise escolheu, pelo índice, e não o primeiro vídeo do arquivo, que pode
  /// ser uma capa embutida.
  /// </summary>
  internal string VideoStream => VideoIndex is { } index ? $"0:{index.ToString(CultureInfo.InvariantCulture)}" : "0:v:0";

  /// <summary>
  /// Largura do quadro com o pixel quadrado: a guardada vezes a proporção do pixel.
  /// </summary>
  /// <remarks>Um 1440x1080 com pixel 4:3 (HDV) é exibido como 1920x1080.</remarks>
  internal int SquareWidth => Math.Max(1, (int)Math.Round(Width * PixelAspect, MidpointRounding.AwayFromZero));

  /// <summary>
  /// Indica se a rotação troca a largura pela altura.
  /// </summary>
  internal bool Swaps => Rotation is 90 or 270;

  /// <summary>
  /// Largura de exibição.
  /// </summary>
  internal int DisplayWidth => Swaps ? Height : SquareWidth;

  /// <summary>
  /// Altura de exibição.
  /// </summary>
  internal int DisplayHeight => Swaps ? SquareWidth : Height;
}

/// <summary>
/// As cores do fluxo de vídeo, já reduzidas aos nomes que o pacote passa ao FFmpeg.
/// </summary>
/// <remarks>
/// Os valores vêm do arquivo: nenhum texto dele vai para os argumentos, só um nome de uma lista fixa, escolhido pelo
/// que o ffprobe informou, com o padrão do BT.2020 para o que falta. A conversão do HDR e a série HDR usam estes nomes.
/// </remarks>
/// <param name="DynamicRange">A faixa dinâmica, pela transferência.</param>
/// <param name="Primaries">As primárias: <c>bt2020</c>, <c>bt709</c> ou <c>smpte432</c> (P3).</param>
/// <param name="Matrix">A matriz: <c>bt2020nc</c>, <c>bt2020c</c> ou <c>bt709</c>.</param>
/// <param name="FullRange">Indica se a faixa é a completa (<c>pc</c>), e não a de TV.</param>
internal sealed record VideoColor(EVideoDynamicRange DynamicRange, string Primaries, string Matrix, bool FullRange)
{
  /// <summary>
  /// As cores de um vídeo SDR sem nada declarado.
  /// </summary>
  internal static VideoColor Sdr { get; } = new(EVideoDynamicRange.Sdr, "bt709", "bt709", false);

  /// <summary>
  /// Nome da transferência no FFmpeg: <c>smpte2084</c> no PQ, <c>arib-std-b67</c> no HLG e <c>bt709</c> no SDR.
  /// </summary>
  internal string Transfer => DynamicRange switch
  {
    EVideoDynamicRange.Pq => "smpte2084",
    EVideoDynamicRange.Hlg => "arib-std-b67",
    _ => "bt709",
  };

  /// <summary>
  /// Reduz as cores informadas pelo ffprobe aos nomes da lista fixa.
  /// </summary>
  /// <param name="transfer">O <c>color_transfer</c>.</param>
  /// <param name="primaries">O <c>color_primaries</c>.</param>
  /// <param name="matrix">O <c>color_space</c>.</param>
  /// <param name="range">O <c>color_range</c>.</param>
  /// <returns>As cores.</returns>
  internal static VideoColor From(string? transfer, string? primaries, string? matrix, string? range)
  {
    var dynamicRange = transfer switch
    {
      "smpte2084" => EVideoDynamicRange.Pq,
      "arib-std-b67" => EVideoDynamicRange.Hlg,
      _ => EVideoDynamicRange.Sdr,
    };

    // Sem primárias ou matriz declaradas, o HDR é BT.2020
    var fallback = dynamicRange == EVideoDynamicRange.Sdr ? "bt709" : "bt2020";

    return new VideoColor(
      dynamicRange,
      primaries is "bt2020" or "bt709" or "smpte432" ? primaries : fallback,
      matrix is "bt2020nc" or "bt2020c" or "bt709" ? matrix : (dynamicRange == EVideoDynamicRange.Sdr ? "bt709" : "bt2020nc"),
      range == "pc"
    );
  }
}

/// <summary>
/// Resultado da leitura da saída do ffprobe.
/// </summary>
internal enum ProbeOutcome
{
  /// <summary>
  /// A saída é ilegível, ou o fluxo de vídeo não tem dimensões.
  /// </summary>
  Unreadable,

  /// <summary>
  /// A saída é legível, mas não traz fluxo de vídeo (um áudio, por exemplo).
  /// </summary>
  NoVideo,

  /// <summary>
  /// A saída traz um fluxo de vídeo.
  /// </summary>
  Video,
}

/// <summary>
/// Leitura da saída JSON do ffprobe (<c>-show_format -show_streams</c>).
/// </summary>
internal static class FFprobeParser
{
  /// <summary>
  /// Lê a saída do ffprobe.
  /// </summary>
  /// <param name="json">A saída, em JSON.</param>
  /// <param name="data">O que foi lido, quando há um fluxo de vídeo.</param>
  /// <returns>Se a saída é ilegível, legível sem vídeo, ou traz um fluxo de vídeo.</returns>
  internal static ProbeOutcome Parse(string json, out ProbeData? data)
  {
    data = null;

    JsonDocument document;

    try
    {
      document = JsonDocument.Parse(json);
    }
    catch (JsonException)
    {
      return ProbeOutcome.Unreadable;
    }

    using (document)
    {
      var root = document.RootElement;

      if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("streams", out var streams) || streams.ValueKind != JsonValueKind.Array)
      {
        return ProbeOutcome.Unreadable;
      }

      // O primeiro vídeo de verdade: a capa embutida (attached_pic) de um áudio não é vídeo
      var video = streams.EnumerateArray().FirstOrDefault(stream => Type(stream) == "video" && !IsAttachedPicture(stream));
      var audio = streams.EnumerateArray().FirstOrDefault(stream => Type(stream) == "audio");

      if (video.ValueKind != JsonValueKind.Object)
      {
        return ProbeOutcome.NoVideo;
      }

      var width = Integer(video, "width");
      var height = Integer(video, "height");

      // Um vídeo sem dimensões não tem o que codificar
      if (width is not > 0 || height is not > 0)
      {
        return ProbeOutcome.Unreadable;
      }

      root.TryGetProperty("format", out var format);

      data = new ProbeData(
        width.Value,
        height.Value,
        Rotation(video),
        Text(video, "codec_name") ?? "unknown",
        audio.ValueKind == JsonValueKind.Object ? Text(audio, "codec_name") ?? "unknown" : null,
        Seconds(format, "duration") ?? Seconds(video, "duration"),
        Rate(video, "avg_frame_rate") ?? Rate(video, "r_frame_rate"),
        Long(format, "bit_rate"),
        VideoColor.From(Text(video, "color_transfer"), Text(video, "color_primaries"), Text(video, "color_space"), Text(video, "color_range")),
        Integer(video, "index") is >= 0 and var index ? index : null,
        PixelAspectRatio(Text(video, "sample_aspect_ratio"))
      );

      return ProbeOutcome.Video;
    }
  }

  /// <summary>
  /// Normaliza a rotação de exibição para 0, 90, 180 ou 270.
  /// </summary>
  /// <remarks>
  /// O ffprobe atual informa a rotação na matriz de exibição (<c>side_data_list</c>), em graus no sentido anti-horário
  /// e às vezes negativa (o iPhone em pé grava -90); as versões antigas, na tag <c>rotate</c>. Para as dimensões, só
  /// importa se o quadro deita.
  /// </remarks>
  /// <param name="degrees">A rotação informada.</param>
  /// <returns>A rotação normalizada.</returns>
  internal static int NormalizeRotation(double degrees)
  {
    var quarter = (int)Math.Round(degrees / 90, MidpointRounding.AwayFromZero);

    return ((quarter % 4) + 4) % 4 * 90;
  }

  /// <summary>
  /// Lê a proporção do pixel do ffprobe, como <c>4:3</c>; ausente, <c>N/A</c>, <c>0:1</c> ou fora do razoável vale 1.
  /// </summary>
  /// <remarks>
  /// O valor vem do arquivo: só uma proporção entre 1:10 e 10:1 é aceita, e as dimensões de exibição ainda passam pelos
  /// limites das opções.
  /// </remarks>
  /// <param name="text">O <c>sample_aspect_ratio</c>.</param>
  /// <returns>A largura do pixel sobre a altura.</returns>
  internal static double PixelAspectRatio(string? text)
  {
    var parts = text?.Split(':');

    if (parts is not { Length: 2 }
      || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var numerator)
      || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var denominator)
      || numerator <= 0 || denominator <= 0)
    {
      return 1;
    }

    var ratio = (double)numerator / denominator;

    return ratio is >= 0.1 and <= 10 ? ratio : 1;
  }

  /// <summary>
  /// Tipo do fluxo.
  /// </summary>
  private static string? Type(JsonElement stream) => Text(stream, "codec_type");

  /// <summary>
  /// Indica se o fluxo de vídeo é uma capa embutida.
  /// </summary>
  private static bool IsAttachedPicture(JsonElement stream) =>
    stream.TryGetProperty("disposition", out var disposition) && Integer(disposition, "attached_pic") == 1;

  /// <summary>
  /// Rotação do fluxo de vídeo, pela matriz de exibição ou pela tag antiga.
  /// </summary>
  private static int Rotation(JsonElement video)
  {
    if (video.TryGetProperty("side_data_list", out var sideData) && sideData.ValueKind == JsonValueKind.Array)
    {
      foreach (var item in sideData.EnumerateArray())
      {
        if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("rotation", out var rotation) && rotation.TryGetDouble(out var degrees))
        {
          return NormalizeRotation(degrees);
        }
      }
    }

    if (video.TryGetProperty("tags", out var tags) && Seconds(tags, "rotate") is { } legacy)
    {
      return NormalizeRotation(legacy.TotalSeconds);
    }

    return 0;
  }

  /// <summary>
  /// Texto de uma propriedade.
  /// </summary>
  private static string? Text(JsonElement element, string name) =>
    element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
      ? value.GetString()
      : null;

  /// <summary>
  /// Inteiro de uma propriedade, em número ou em texto.
  /// </summary>
  private static int? Integer(JsonElement element, string name)
  {
    if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value))
    {
      return null;
    }

    return value.ValueKind switch
    {
      JsonValueKind.Number when value.TryGetInt32(out var number) => number,
      JsonValueKind.String when int.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) => parsed,
      _ => null,
    };
  }

  /// <summary>
  /// Inteiro longo de uma propriedade em texto, como o <c>bit_rate</c>.
  /// </summary>
  private static long? Long(JsonElement element, string name) =>
    long.TryParse(Text(element, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value > 0 ? value : null;

  /// <summary>
  /// Segundos de uma propriedade em texto, como a <c>duration</c> (<c>"12.345000"</c>); <c>N/A</c> fica nulo.
  /// </summary>
  private static TimeSpan? Seconds(JsonElement element, string name)
  {
    var text = Text(element, name);

    return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)
      && double.IsFinite(seconds) && Math.Abs(seconds) < TimeSpan.MaxValue.TotalSeconds
      ? TimeSpan.FromSeconds(seconds)
      : null;
  }

  /// <summary>
  /// Quadros por segundo de uma fração em texto, como <c>"30000/1001"</c>; <c>0/0</c> fica nulo.
  /// </summary>
  private static double? Rate(JsonElement element, string name)
  {
    var parts = Text(element, name)?.Split('/');

    if (parts is not { Length: 2 }
      || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var numerator)
      || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var denominator)
      || denominator <= 0 || numerator <= 0)
    {
      return null;
    }

    return numerator / denominator;
  }
}
