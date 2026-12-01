using System.Text.RegularExpressions;

namespace Tooark.Media.Video.Internal;

/// <summary>
/// Os codecs aceitos na entrada e os decodificadores do FFmpeg que podem abrir o arquivo.
/// </summary>
/// <remarks>
/// <para>
/// O ffprobe informa o codec pelo nome do codec (<c>mp3</c>, <c>av1</c>), mas o <c>-codec_whitelist</c> do FFmpeg
/// confere o nome do decodificador (<c>mp3float</c>, <c>libdav1d</c>). Cada codec aceito libera os decodificadores que o
/// FFmpeg escolhe para ele nas distribuições comuns, e nenhum outro.
/// </para>
/// <para>
/// A lista vai para toda entrada do ffprobe e do ffmpeg: um decodificador fora dela não abre, nem na análise. O ffprobe
/// abre o decodificador de todos os fluxos do arquivo, e por isso um fluxo fora da lista (legenda, capa embutida, um
/// segundo áudio em outro codec) faz a análise falhar, com o decodificador na saída de erro.
/// </para>
/// </remarks>
internal sealed partial class CodecPolicy
{
  #region Constants

  /// <summary>
  /// Decodificadores de cada codec de vídeo suportado.
  /// </summary>
  internal static readonly IReadOnlyDictionary<string, string[]> VideoDecoders = new Dictionary<string, string[]>(StringComparer.Ordinal)
  {
    ["h264"] = ["h264"],
    ["hevc"] = ["hevc"],
    ["vp8"] = ["vp8"],
    ["vp9"] = ["vp9"],
    // O decodificador nativo do AV1 só funciona com aceleração de hardware: o FFmpeg usa o dav1d ou o libaom
    ["av1"] = ["libdav1d", "libaom-av1", "av1"],
    ["mpeg4"] = ["mpeg4"],
    ["prores"] = ["prores"],
  };

  /// <summary>
  /// Codecs de PCM sem compressão aceitos sob o nome <c>pcm</c>: inteiros de 8 a 32 bits e ponto flutuante, nas duas
  /// ordens de bytes.
  /// </summary>
  internal static readonly string[] PcmCodecs =
  [
    "pcm_s16le", "pcm_s16be", "pcm_s24le", "pcm_s24be", "pcm_s32le", "pcm_s32be",
    "pcm_f32le", "pcm_f32be", "pcm_f64le", "pcm_f64be", "pcm_u8", "pcm_s8",
  ];

  /// <summary>
  /// Decodificadores de cada codec de áudio suportado.
  /// </summary>
  internal static readonly IReadOnlyDictionary<string, string[]> AudioDecoders = new Dictionary<string, string[]>(StringComparer.Ordinal)
  {
    ["aac"] = ["aac", "aac_fixed"],
    ["mp3"] = ["mp3float", "mp3"],
    ["opus"] = ["opus", "libopus"],
    ["vorbis"] = ["vorbis", "libvorbis"],
    ["flac"] = ["flac"],
    ["alac"] = ["alac"],
    ["ac3"] = ["ac3", "ac3_fixed"],
    ["eac3"] = ["eac3"],
    ["pcm"] = PcmCodecs,
  };

  #endregion

  #region Private Fields

  /// <summary>
  /// Codecs de vídeo aceitos.
  /// </summary>
  private readonly IReadOnlySet<string> _video;

  /// <summary>
  /// Codecs de áudio aceitos, com <c>pcm</c> para os PCM.
  /// </summary>
  private readonly IReadOnlySet<string> _audio;

  #endregion

  #region Constructors

  /// <summary>
  /// Cria a política com os codecs aceitos, já conferidos.
  /// </summary>
  /// <param name="video">Codecs de vídeo aceitos.</param>
  /// <param name="audio">Codecs de áudio aceitos.</param>
  internal CodecPolicy(IReadOnlySet<string> video, IReadOnlySet<string> audio)
  {
    _video = video;
    _audio = audio;
    Whitelist = string.Join(',', video.SelectMany(codec => VideoDecoders[codec]).Concat(audio.SelectMany(codec => AudioDecoders[codec])));
  }

  #endregion

  #region Properties

  /// <summary>
  /// Os decodificadores liberados, separados por vírgula, para o <c>-codec_whitelist</c>.
  /// </summary>
  internal string Whitelist { get; }

  #endregion

  #region Internal Methods

  /// <summary>
  /// Indica se o codec de vídeo informado pelo ffprobe é aceito.
  /// </summary>
  /// <param name="codec">O nome do codec.</param>
  /// <returns>Verdadeiro quando o codec é aceito.</returns>
  internal bool AllowsVideo(string codec) => _video.Contains(codec);

  /// <summary>
  /// Indica se o codec de áudio informado pelo ffprobe é aceito.
  /// </summary>
  /// <param name="codec">O nome do codec, como <c>aac</c> ou <c>pcm_s16le</c>.</param>
  /// <returns>Verdadeiro quando o codec é aceito.</returns>
  internal bool AllowsAudio(string codec) => _audio.Contains(PcmCodecs.Contains(codec, StringComparer.Ordinal) ? "pcm" : codec);

  /// <summary>
  /// Lê, da saída de erro do ffprobe, o decodificador recusado pela lista, e o devolve pelo nome do codec quando ele é
  /// conhecido (<c>mp3float</c> vira <c>mp3</c>).
  /// </summary>
  /// <param name="errorOutput">A saída de erro.</param>
  /// <returns>O codec recusado, ou nulo quando a falha foi outra.</returns>
  internal static string? Refused(string errorOutput)
  {
    var match = NotOnWhitelist().Match(errorOutput);

    if (!match.Success)
    {
      return null;
    }

    var decoder = match.Groups[1].Value;

    foreach (var (codec, decoders) in VideoDecoders.Concat(AudioDecoders))
    {
      if (decoders.Contains(decoder, StringComparer.Ordinal))
      {
        return codec == "pcm" ? decoder : codec;
      }
    }

    return decoder;
  }

  #endregion

  #region Private Methods

  /// <summary>
  /// Mensagem do FFmpeg para um decodificador fora da lista: <c>Codec (srt) not on whitelist 'h264,...'</c>.
  /// </summary>
  [GeneratedRegex(@"Codec \(([A-Za-z0-9_\-]{1,64})\) not on whitelist", RegexOptions.None, matchTimeoutMilliseconds: 250)]
  private static partial Regex NotOnWhitelist();

  #endregion
}
