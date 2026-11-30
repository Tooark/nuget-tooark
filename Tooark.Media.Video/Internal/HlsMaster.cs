using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Tooark.Media.Video.Enums;

namespace Tooark.Media.Video.Internal;

/// <summary>
/// Completa a playlist principal do HLS com o que o FFmpeg não escreve: a faixa dinâmica de cada versão e o codec das
/// versões em HEVC.
/// </summary>
/// <remarks>
/// O player escolhe a versão pelos atributos da playlist principal. Sem o <c>CODECS</c>, um player que não toca HEVC
/// pode escolher uma versão da série HDR e falhar; sem o <c>VIDEO-RANGE</c>, os aparelhos da Apple tratam a versão HDR
/// como SDR. Cada <c>#EXT-X-STREAM-INF</c> recebe o <c>VIDEO-RANGE</c> (<c>SDR</c>, <c>PQ</c> ou <c>HLG</c>), e o das
/// versões em HEVC recebe também o <c>CODECS</c> com o codec lido do próprio MP4.
/// </remarks>
internal static partial class HlsMaster
{
  #region Constants

  /// <summary>
  /// Codec do áudio AAC-LC das versões, no formato do atributo <c>CODECS</c>.
  /// </summary>
  internal const string AudioCodec = "mp4a.40.2";

  /// <summary>
  /// Maior caixa <c>moov</c> lida para achar o codec: a de um vídeo de horas tem poucos MB.
  /// </summary>
  private const long MaxMovieBox = 64 * 1024 * 1024;

  #endregion

  #region Internal Methods

  /// <summary>
  /// Acrescenta os atributos às versões da playlist principal.
  /// </summary>
  /// <param name="master">O texto da playlist principal escrita pelo FFmpeg.</param>
  /// <param name="ranges">A faixa dinâmica de cada versão, pelo nome.</param>
  /// <param name="codecs">O <c>CODECS</c> completo das versões em HEVC, pelo nome.</param>
  /// <returns>A playlist com os atributos.</returns>
  internal static string Annotate(string master, IReadOnlyDictionary<string, EVideoDynamicRange> ranges, IReadOnlyDictionary<string, string> codecs)
  {
    var lines = master.Split('\n');

    for (var index = 0; index < lines.Length; index++)
    {
      if (!lines[index].StartsWith("#EXT-X-STREAM-INF:", StringComparison.Ordinal))
      {
        continue;
      }

      // A URI vem na próxima linha que não é comentário nem vazia: {versão}/index.m3u8
      var uri = lines.Skip(index + 1).Select(line => line.TrimEnd('\r')).FirstOrDefault(line => line.Length > 0 && !line.StartsWith('#'));
      var name = uri?.Split('/')[0];

      if (name is null || !ranges.TryGetValue(name, out var range))
      {
        continue;
      }

      var carriage = lines[index].EndsWith('\r') ? "\r" : string.Empty;
      var attributes = lines[index].TrimEnd('\r');

      if (codecs.TryGetValue(name, out var codec))
      {
        attributes = CodecsAttribute().Replace(attributes, string.Empty) + $",CODECS=\"{codec}\"";
      }

      lines[index] = $"{attributes},VIDEO-RANGE={RangeName(range)}{carriage}";
    }

    return string.Join('\n', lines);
  }

  /// <summary>
  /// Monta o <c>CODECS</c> de uma versão em HEVC: o codec do vídeo, lido do MP4, e o do áudio, quando há.
  /// </summary>
  /// <param name="mp4">O MP4 da versão.</param>
  /// <param name="hasAudio">Se o vídeo tem áudio.</param>
  /// <returns>O valor do atributo, como <c>hvc1.2.4.L123.90,mp4a.40.2</c>.</returns>
  /// <exception cref="InvalidDataException">Quando o MP4 não tem a configuração do HEVC.</exception>
  internal static string HevcCodecs(string mp4, bool hasAudio)
  {
    var video = HevcCodec(ReadHevcConfiguration(mp4));

    return hasAudio ? $"{video},{AudioCodec}" : video;
  }

  /// <summary>
  /// Monta o codec do HEVC a partir da configuração (<c>hvcC</c>), como a ISO/IEC 14496-15 (anexo E) define.
  /// </summary>
  /// <remarks>
  /// <c>hvc1.</c>, o espaço do perfil (nada, A, B ou C) com o perfil, as flags de compatibilidade com os bits na ordem
  /// inversa em hexadecimal, o tier (<c>L</c> principal, <c>H</c> alto) com o nível, e os bytes de restrição até o último
  /// diferente de zero.
  /// </remarks>
  /// <param name="configuration">A caixa <c>hvcC</c>, a partir do primeiro byte depois do tipo.</param>
  /// <returns>O codec, como <c>hvc1.2.4.L123.90</c>.</returns>
  /// <exception cref="InvalidDataException">Quando a configuração é curta demais.</exception>
  internal static string HevcCodec(ReadOnlySpan<byte> configuration)
  {
    if (configuration.Length < 13)
    {
      throw new InvalidDataException("The hvcC box is too short.");
    }

    var space = configuration[1] >> 6;
    var tier = (configuration[1] >> 5) & 1;
    var profile = configuration[1] & 0x1F;
    var compatibility = ReverseBits(BinaryPrimitives.ReadUInt32BigEndian(configuration[2..6]));
    var constraints = configuration[6..12];
    var level = configuration[12];

    var codec = new StringBuilder("hvc1.");

    if (space > 0)
    {
      codec.Append((char)('A' + space - 1));
    }

    codec.Append(CultureInfo.InvariantCulture, $"{profile}.{compatibility:X}.{(tier == 1 ? 'H' : 'L')}{level}");

    var last = constraints.LastIndexOfAnyExcept((byte)0);

    for (var index = 0; index <= last; index++)
    {
      codec.Append(CultureInfo.InvariantCulture, $".{constraints[index]:X2}");
    }

    return codec.ToString();
  }

  #endregion

  #region Private Methods

  /// <summary>
  /// Lê a configuração do HEVC (<c>hvcC</c>) de um MP4 gerado pelo pacote.
  /// </summary>
  /// <remarks>
  /// Percorre as caixas do topo, sem ler o <c>mdat</c>, até a <c>moov</c>, e procura o <c>hvcC</c> dentro dela. A
  /// <c>moov</c> foi escrita pelo FFmpeg, sem os metadados do original, e não traz texto vindo do arquivo enviado.
  /// </remarks>
  /// <param name="mp4">O caminho do MP4.</param>
  /// <returns>A configuração, a partir do primeiro byte depois do tipo.</returns>
  /// <exception cref="InvalidDataException">Quando o MP4 não tem a configuração do HEVC.</exception>
  private static byte[] ReadHevcConfiguration(string mp4)
  {
    using var stream = new FileStream(mp4, FileMode.Open, FileAccess.Read, FileShare.Read, 4_096, FileOptions.None);
    Span<byte> header = stackalloc byte[16];

    while (stream.Position + 8 <= stream.Length)
    {
      var start = stream.Position;
      stream.ReadExactly(header[..8]);

      long size = BinaryPrimitives.ReadUInt32BigEndian(header[..4]);
      var type = Encoding.ASCII.GetString(header[4..8]);
      var headerLength = 8;

      if (size == 1)
      {
        stream.ReadExactly(header[8..16]);
        size = (long)BinaryPrimitives.ReadUInt64BigEndian(header[8..16]);
        headerLength = 16;
      }
      else if (size == 0)
      {
        size = stream.Length - start;
      }

      if (size < headerLength || start + size > stream.Length)
      {
        break;
      }

      if (type == "moov")
      {
        if (size > MaxMovieBox)
        {
          break;
        }

        var movie = new byte[size - headerLength];
        stream.ReadExactly(movie);

        var at = movie.AsSpan().IndexOf("hvcC"u8);

        if (at >= 0)
        {
          return movie[(at + 4)..];
        }

        break;
      }

      stream.Position = start + size;
    }

    throw new InvalidDataException("The MP4 has no hvcC box.");
  }

  /// <summary>
  /// Inverte a ordem dos 32 bits.
  /// </summary>
  private static uint ReverseBits(uint value)
  {
    var reversed = 0u;

    for (var bit = 0; bit < 32; bit++)
    {
      reversed = (reversed << 1) | ((value >> bit) & 1);
    }

    return reversed;
  }

  /// <summary>
  /// Nome da faixa dinâmica no atributo <c>VIDEO-RANGE</c>.
  /// </summary>
  private static string RangeName(EVideoDynamicRange range) => range switch
  {
    EVideoDynamicRange.Pq => "PQ",
    EVideoDynamicRange.Hlg => "HLG",
    _ => "SDR",
  };

  /// <summary>
  /// Atributo <c>CODECS</c> já escrito pelo FFmpeg, com a vírgula antes dele.
  /// </summary>
  [GeneratedRegex(@",CODECS=""[^""]*""", RegexOptions.None, matchTimeoutMilliseconds: 250)]
  private static partial Regex CodecsAttribute();

  #endregion
}
