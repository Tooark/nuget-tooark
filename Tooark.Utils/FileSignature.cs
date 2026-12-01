using System.Buffers.Binary;
using Tooark.Utils.Enums;

namespace Tooark.Utils;

/// <summary>
/// Classe estática que reconhece o formato real de um arquivo pelos primeiros bytes do conteúdo (a assinatura, ou
/// "magic bytes"), sem confiar no nome nem no tipo declarado por quem enviou.
/// </summary>
/// <remarks>
/// <para>
/// A extensão e o <c>Content-Type</c> vêm de quem envia o arquivo e podem ser qualquer coisa: um <c>foto.jpg</c> pode
/// ser um SVG com script, um HTML ou um PDF. Um decodificador que adivinha o formato pelo conteúdo (o ImageMagick, o
/// FFmpeg, um navegador sem <c>X-Content-Type-Options: nosniff</c>) interpreta o que os bytes são, e não o que o nome
/// diz. Conferir a assinatura antes de decodificar fecha essa porta.
/// </para>
/// <para>
/// Só os primeiros <see cref="HeaderLength"/> bytes são lidos. A assinatura confirma o formato, e não que o arquivo
/// está íntegro: um arquivo truncado ou malformado com a assinatura certa continua sendo reconhecido, e só o
/// decodificador descobre o defeito.
/// </para>
/// </remarks>
public static class FileSignature
{
  #region Constants

  /// <summary>
  /// Quantidade de bytes do início do conteúdo que a detecção examina: 512.
  /// </summary>
  /// <remarks>
  /// Cabe a caixa <c>ftyp</c> dos contêineres ISO com a lista de marcas, o cabeçalho EBML do WebM e do Matroska e o
  /// prólogo de um SVG. Um <c>&lt;svg</c> que só aparece depois disso não é reconhecido: com um prólogo XML, o
  /// conteúdo sai como <see cref="EFileFormat.Xml"/>.
  /// </remarks>
  public const int HeaderLength = 512;

  #endregion

  #region Methods

  /// <summary>
  /// Reconhece o formato pelos primeiros bytes do conteúdo.
  /// </summary>
  /// <remarks>
  /// Bytes além de <see cref="HeaderLength"/> são ignorados. Com menos bytes, a detecção usa o que houver: um conteúdo
  /// cortado no meio da assinatura sai como <see cref="EFileFormat.Unknown"/>.
  /// </remarks>
  /// <param name="header">O início do conteúdo.</param>
  /// <returns>O formato reconhecido, ou <see cref="EFileFormat.Unknown"/> quando nenhuma assinatura confere ou o conteúdo está vazio.</returns>
  public static EFileFormat Detect(ReadOnlySpan<byte> header)
  {
    return InternalFileSignature.Detect(header);
  }

  /// <summary>
  /// Reconhece o formato pelos primeiros bytes de um fluxo, sem consumi-lo.
  /// </summary>
  /// <remarks>
  /// Lê até <see cref="HeaderLength"/> bytes a partir da posição atual e volta o fluxo para ela, então quem chamou
  /// continua a leitura do mesmo ponto. O fluxo precisa permitir leitura e busca: o corpo de uma requisição não permite
  /// busca, e precisa antes ser copiado, por exemplo com <see cref="FileConvert.CopyToMemoryStream(Stream?, long)"/>, que
  /// também limita o tamanho.
  /// </remarks>
  /// <param name="stream">O fluxo do conteúdo. Não é fechado.</param>
  /// <returns>O formato reconhecido, ou <see cref="EFileFormat.Unknown"/> quando nenhuma assinatura confere ou não há conteúdo a partir da posição atual.</returns>
  /// <exception cref="ArgumentNullException">Quando o fluxo é nulo.</exception>
  /// <exception cref="ArgumentException">Quando o fluxo não permite leitura ou busca.</exception>
  public static EFileFormat Detect(Stream stream)
  {
    return InternalFileSignature.Detect(stream);
  }

  /// <summary>
  /// Reconhece o formato pelos primeiros bytes de um fluxo, de forma assíncrona e sem consumi-lo.
  /// </summary>
  /// <remarks>Faz o mesmo que <see cref="Detect(Stream)"/>, com a leitura assíncrona.</remarks>
  /// <param name="stream">O fluxo do conteúdo. Não é fechado.</param>
  /// <param name="cancellationToken">Token de cancelamento.</param>
  /// <returns>O formato reconhecido, ou <see cref="EFileFormat.Unknown"/> quando nenhuma assinatura confere ou não há conteúdo a partir da posição atual.</returns>
  /// <exception cref="ArgumentNullException">Quando o fluxo é nulo.</exception>
  /// <exception cref="ArgumentException">Quando o fluxo não permite leitura ou busca.</exception>
  public static Task<EFileFormat> DetectAsync(Stream stream, CancellationToken cancellationToken = default)
  {
    return InternalFileSignature.DetectAsync(stream, cancellationToken);
  }

  /// <summary>
  /// Obtém o tipo MIME de um formato, para o <c>Content-Type</c> de quem serve o arquivo.
  /// </summary>
  /// <param name="format">O formato reconhecido.</param>
  /// <returns>O tipo MIME, como <c>image/jpeg</c>, ou nulo para <see cref="EFileFormat.Unknown"/>.</returns>
  public static string? GetMimeType(EFileFormat format)
  {
    return InternalFileSignature.GetMimeType(format);
  }

  /// <summary>
  /// Obtém a extensão usual de um formato, com o ponto inicial e em minúsculas.
  /// </summary>
  /// <remarks>
  /// Serve para nomear o arquivo guardado pelo formato real, e não pelo nome enviado: <c>.jpg</c>, <c>.webp</c>,
  /// <c>.mp4</c>. Para <see cref="EFileFormat.Zip"/> e <see cref="EFileFormat.CompoundFile"/>, que são contêineres de
  /// vários tipos de documento, a extensão é a do contêiner (<c>.zip</c> e <c>.cfb</c>).
  /// </remarks>
  /// <param name="format">O formato reconhecido.</param>
  /// <returns>A extensão, ou nulo para <see cref="EFileFormat.Unknown"/>.</returns>
  public static string? GetExtension(EFileFormat format)
  {
    return InternalFileSignature.GetExtension(format);
  }

  /// <summary>
  /// Indica se a extensão do nome do arquivo é uma das usadas pelo formato.
  /// </summary>
  /// <remarks>
  /// A comparação não diferencia maiúsculas de minúsculas. <c>.docx</c>, <c>.xlsx</c>, <c>.pptx</c> e as extensões do
  /// OpenDocument valem para <see cref="EFileFormat.Zip"/>; <c>.doc</c>, <c>.xls</c>, <c>.ppt</c> e <c>.msg</c>, para
  /// <see cref="EFileFormat.CompoundFile"/>; <c>.heic</c> e <c>.heif</c>, para <see cref="EFileFormat.Heic"/> e
  /// <see cref="EFileFormat.Heif"/>.
  /// </remarks>
  /// <param name="format">O formato reconhecido pelo conteúdo.</param>
  /// <param name="fileName">O nome do arquivo, de onde sai a extensão.</param>
  /// <returns>Verdadeiro quando a extensão pertence ao formato; falso sem extensão ou para <see cref="EFileFormat.Unknown"/>.</returns>
  public static bool MatchesExtension(EFileFormat format, string? fileName)
  {
    return InternalFileSignature.MatchesExtension(format, fileName);
  }

  #endregion
}

/// <summary>
/// Classe estática interna com a detecção do formato pela assinatura.
/// </summary>
internal static class InternalFileSignature
{
  #region Private Static Fields

  /// <summary>
  /// Marcas da caixa <c>ftyp</c> que identificam o AVIF.
  /// </summary>
  private static readonly string[] AvifBrands = ["avif", "avis"];

  /// <summary>
  /// Marcas da caixa <c>ftyp</c> que identificam o HEIC (HEIF com HEVC).
  /// </summary>
  private static readonly string[] HeicBrands = ["heic", "heix", "heim", "heis", "hevc", "hevx", "hevm", "hevs"];

  /// <summary>
  /// Marcas da caixa <c>ftyp</c> do HEIF genérico.
  /// </summary>
  private static readonly string[] HeifBrands = ["mif1", "msf1"];

  /// <summary>
  /// Marcas da caixa <c>ftyp</c> que identificam o MP4 (ISO Base Media e as variantes de fabricantes).
  /// </summary>
  private static readonly string[] Mp4Brands =
  [
    "isom", "iso2", "iso3", "iso4", "iso5", "iso6", "iso7", "iso8", "iso9", "mp41", "mp42", "mp71", "avc1", "dash",
    "M4V ", "M4VH", "M4VP", "M4A ", "M4B ", "M4P ", "f4v ", "mmp4", "MSNV", "XAVC", "NDAS", "NDSC", "NDSH", "NDSM",
    "NDSP", "NDSS", "NDXC", "NDXH", "NDXM", "NDXP", "NDXS",
  ];

  /// <summary>
  /// Prefixos das marcas da caixa <c>ftyp</c> do 3GPP e do 3GPP2.
  /// </summary>
  private static readonly string[] ThreeGppPrefixes = ["3gp", "3ge", "3gg", "3g2"];

  /// <summary>
  /// Caixas com que um QuickTime antigo, sem <c>ftyp</c>, começa.
  /// </summary>
  private static readonly string[] QuickTimeAtoms = ["moov", "mdat", "wide", "pnot"];

  /// <summary>
  /// Tamanhos conhecidos do cabeçalho DIB do BMP (do <c>BITMAPCOREHEADER</c> ao <c>BITMAPV5HEADER</c>).
  /// </summary>
  private static readonly uint[] BmpHeaderSizes = [12, 40, 52, 56, 64, 108, 124];

  /// <summary>
  /// Marcas com que os navegadores reconhecem HTML (algoritmo de MIME sniffing do WHATWG), sem o <c>&lt;</c>.
  /// </summary>
  private static readonly string[] HtmlMarkers =
  [
    "!DOCTYPE HTML", "HTML", "HEAD", "SCRIPT", "IFRAME", "H1", "DIV", "FONT", "TABLE", "A", "STYLE", "TITLE", "B",
    "BODY", "BR", "P", "!--",
  ];

  /// <summary>
  /// Extensões de cada formato, em minúsculas e com o ponto inicial. A primeira é a usual.
  /// </summary>
  private static readonly Dictionary<EFileFormat, string[]> Extensions = new()
  {
    [EFileFormat.Jpeg] = [".jpg", ".jpeg", ".jpe", ".jfif"],
    [EFileFormat.Png] = [".png"],
    [EFileFormat.Gif] = [".gif"],
    [EFileFormat.WebP] = [".webp"],
    [EFileFormat.Bmp] = [".bmp", ".dib"],
    [EFileFormat.Tiff] = [".tif", ".tiff"],
    [EFileFormat.Heic] = [".heic", ".heif"],
    [EFileFormat.Heif] = [".heif", ".heic"],
    [EFileFormat.Avif] = [".avif"],
    [EFileFormat.Pdf] = [".pdf"],
    [EFileFormat.PostScript] = [".ps", ".eps", ".ai"],
    [EFileFormat.Svg] = [".svg"],
    [EFileFormat.Xml] = [".xml"],
    [EFileFormat.Html] = [".html", ".htm"],
    [EFileFormat.Zip] = [".zip", ".docx", ".xlsx", ".pptx", ".odt", ".ods", ".odp"],
    [EFileFormat.CompoundFile] = [".cfb", ".doc", ".xls", ".ppt", ".msg"],
    [EFileFormat.Text] = [".txt", ".csv", ".tsv", ".log"],
    [EFileFormat.Mp4] = [".mp4", ".m4v", ".m4a"],
    [EFileFormat.QuickTime] = [".mov", ".qt"],
    [EFileFormat.ThreeGpp] = [".3gp", ".3g2"],
    [EFileFormat.WebM] = [".webm"],
    [EFileFormat.Matroska] = [".mkv", ".mka"],
    [EFileFormat.Avi] = [".avi"],
    [EFileFormat.Mpeg] = [".mpg", ".mpeg", ".mpe", ".m1v", ".m2v"],
    [EFileFormat.Asf] = [".wmv", ".wma", ".asf"],
  };

  /// <summary>
  /// Tipo MIME de cada formato.
  /// </summary>
  private static readonly Dictionary<EFileFormat, string> MimeTypes = new()
  {
    [EFileFormat.Jpeg] = "image/jpeg",
    [EFileFormat.Png] = "image/png",
    [EFileFormat.Gif] = "image/gif",
    [EFileFormat.WebP] = "image/webp",
    [EFileFormat.Bmp] = "image/bmp",
    [EFileFormat.Tiff] = "image/tiff",
    [EFileFormat.Heic] = "image/heic",
    [EFileFormat.Heif] = "image/heif",
    [EFileFormat.Avif] = "image/avif",
    [EFileFormat.Pdf] = "application/pdf",
    [EFileFormat.PostScript] = "application/postscript",
    [EFileFormat.Svg] = "image/svg+xml",
    [EFileFormat.Xml] = "application/xml",
    [EFileFormat.Html] = "text/html",
    [EFileFormat.Zip] = "application/zip",
    [EFileFormat.CompoundFile] = "application/x-ole-storage",
    [EFileFormat.Text] = "text/plain",
    [EFileFormat.Mp4] = "video/mp4",
    [EFileFormat.QuickTime] = "video/quicktime",
    [EFileFormat.ThreeGpp] = "video/3gpp",
    [EFileFormat.WebM] = "video/webm",
    [EFileFormat.Matroska] = "video/x-matroska",
    [EFileFormat.Avi] = "video/x-msvideo",
    [EFileFormat.Mpeg] = "video/mpeg",
    [EFileFormat.Asf] = "video/x-ms-asf",
  };

  #endregion

  #region Internal Methods

  /// <summary>
  /// Reconhece o formato pelos primeiros bytes do conteúdo.
  /// </summary>
  /// <param name="header">O início do conteúdo.</param>
  /// <returns>O formato reconhecido.</returns>
  internal static EFileFormat Detect(ReadOnlySpan<byte> header)
  {
    // Sem conteúdo não há o que reconhecer
    if (header.IsEmpty)
    {
      return EFileFormat.Unknown;
    }

    // Só o início importa, e limitar aqui deixa o custo constante para qualquer tamanho
    if (header.Length > FileSignature.HeaderLength)
    {
      header = header[..FileSignature.HeaderLength];
    }

    // As assinaturas binárias vêm primeiro: são exatas e decidem sozinhas, inclusive como desconhecido
    var binary = DetectBinary(header);

    if (binary is not null)
    {
      return binary.Value;
    }

    // Depois as marcações (HTML, SVG, XML), que também são texto e precisam sair antes dele
    return DetectMarkup(header) ?? DetectText(header);
  }

  /// <summary>
  /// Reconhece o formato pelos primeiros bytes de um fluxo, sem consumi-lo.
  /// </summary>
  /// <param name="stream">O fluxo do conteúdo.</param>
  /// <returns>O formato reconhecido.</returns>
  internal static EFileFormat Detect(Stream stream)
  {
    EnsureReadable(stream);

    var start = stream.Position;
    Span<byte> buffer = stackalloc byte[FileSignature.HeaderLength];
    var total = 0;

    try
    {
      int read;

      // Um fluxo pode devolver menos bytes do que o pedido sem ter acabado
      while (total < buffer.Length && (read = stream.Read(buffer[total..])) > 0)
      {
        total += read;
      }
    }
    finally
    {
      // Quem chamou continua a leitura do mesmo ponto
      stream.Position = start;
    }

    return Detect(buffer[..total]);
  }

  /// <summary>
  /// Reconhece o formato pelos primeiros bytes de um fluxo, de forma assíncrona e sem consumi-lo.
  /// </summary>
  /// <param name="stream">O fluxo do conteúdo.</param>
  /// <param name="cancellationToken">Token de cancelamento.</param>
  /// <returns>O formato reconhecido.</returns>
  internal static async Task<EFileFormat> DetectAsync(Stream stream, CancellationToken cancellationToken)
  {
    EnsureReadable(stream);

    var start = stream.Position;
    var buffer = new byte[FileSignature.HeaderLength];
    var total = 0;

    try
    {
      int read;

      while (total < buffer.Length
        && (read = await stream.ReadAsync(buffer.AsMemory(total), cancellationToken).ConfigureAwait(false)) > 0)
      {
        total += read;
      }
    }
    finally
    {
      stream.Position = start;
    }

    return Detect(buffer.AsSpan(0, total));
  }

  /// <summary>
  /// Obtém o tipo MIME de um formato.
  /// </summary>
  /// <param name="format">O formato.</param>
  /// <returns>O tipo MIME, ou nulo para o desconhecido.</returns>
  internal static string? GetMimeType(EFileFormat format) => MimeTypes.GetValueOrDefault(format);

  /// <summary>
  /// Obtém a extensão usual de um formato.
  /// </summary>
  /// <param name="format">O formato.</param>
  /// <returns>A extensão, ou nulo para o desconhecido.</returns>
  internal static string? GetExtension(EFileFormat format) => Extensions.TryGetValue(format, out var list) ? list[0] : null;

  /// <summary>
  /// Indica se a extensão do nome pertence ao formato.
  /// </summary>
  /// <param name="format">O formato.</param>
  /// <param name="fileName">O nome do arquivo.</param>
  /// <returns>Verdadeiro quando a extensão pertence ao formato.</returns>
  internal static bool MatchesExtension(EFileFormat format, string? fileName)
  {
    var extension = Path.GetExtension(fileName ?? string.Empty);

    if (string.IsNullOrEmpty(extension) || !Extensions.TryGetValue(format, out var list))
    {
      return false;
    }

    return list.Contains(extension, StringComparer.OrdinalIgnoreCase);
  }

  #endregion

  #region Private Methods

  /// <summary>
  /// Garante que o fluxo pode ser lido e voltado para a posição original.
  /// </summary>
  /// <param name="stream">O fluxo.</param>
  private static void EnsureReadable(Stream stream)
  {
    ArgumentNullException.ThrowIfNull(stream);

    // Sem busca, a leitura consumiria o início do conteúdo, e quem chamou perderia esses bytes
    if (!stream.CanRead || !stream.CanSeek)
    {
      throw new ArgumentException("The stream must allow reading and seeking.", nameof(stream));
    }
  }

  /// <summary>
  /// Reconhece as assinaturas binárias, todas no início do conteúdo.
  /// </summary>
  /// <param name="data">O início do conteúdo.</param>
  /// <returns>O formato, <see cref="EFileFormat.Unknown"/> para um contêiner conhecido com conteúdo desconhecido, ou nulo quando nenhuma assinatura binária confere.</returns>
  private static EFileFormat? DetectBinary(ReadOnlySpan<byte> data)
  {
    if (data.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]))
    {
      return EFileFormat.Jpeg;
    }

    if (data.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
    {
      return EFileFormat.Png;
    }

    if (data.StartsWith("GIF87a"u8) || data.StartsWith("GIF89a"u8))
    {
      return EFileFormat.Gif;
    }

    // RIFF é um contêiner: os bytes 8 a 11 dizem o que vai dentro (WebP, AVI, WAV...)
    if (data.Length >= 12 && data.StartsWith("RIFF"u8))
    {
      var kind = data.Slice(8, 4);

      return kind.SequenceEqual("WEBP"u8) ? EFileFormat.WebP
        : kind.SequenceEqual("AVI "u8) ? EFileFormat.Avi
        : EFileFormat.Unknown;
    }

    if (data.StartsWith("II*\0"u8) || data.StartsWith("MM\0*"u8) || data.StartsWith("II+\0"u8) || data.StartsWith("MM\0+"u8))
    {
      return EFileFormat.Tiff;
    }

    if (IsBmp(data))
    {
      return EFileFormat.Bmp;
    }

    if (data.StartsWith("%PDF-"u8))
    {
      return EFileFormat.Pdf;
    }

    // PostScript em texto ("%!PS-Adobe") ou o cabeçalho binário do EPS com prévia
    if (data.StartsWith("%!"u8) || data.StartsWith((ReadOnlySpan<byte>)[0xC5, 0xD0, 0xD3, 0xC6]))
    {
      return EFileFormat.PostScript;
    }

    if (data.StartsWith("PK\u0003\u0004"u8) || data.StartsWith("PK\u0005\u0006"u8) || data.StartsWith("PK\u0007\u0008"u8))
    {
      return EFileFormat.Zip;
    }

    if (data.StartsWith((ReadOnlySpan<byte>)[0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1]))
    {
      return EFileFormat.CompoundFile;
    }

    // EBML é o contêiner do WebM e do Matroska: o DocType do cabeçalho separa os dois
    if (data.StartsWith((ReadOnlySpan<byte>)[0x1A, 0x45, 0xDF, 0xA3]))
    {
      return DetectEbml(data);
    }

    if (data.StartsWith((ReadOnlySpan<byte>)[0x30, 0x26, 0xB2, 0x75, 0x8E, 0x66, 0xCF, 0x11]))
    {
      return EFileFormat.Asf;
    }

    // Program stream (pack header) ou elementary stream (sequence header) do MPEG-1/2
    if (data.StartsWith((ReadOnlySpan<byte>)[0x00, 0x00, 0x01, 0xBA]) || data.StartsWith((ReadOnlySpan<byte>)[0x00, 0x00, 0x01, 0xB3]))
    {
      return EFileFormat.Mpeg;
    }

    // Contêineres ISO (MP4, MOV, 3GP, HEIF, AVIF): a caixa ftyp logo no início lista as marcas
    if (data.Length >= 12 && data.Slice(4, 4).SequenceEqual("ftyp"u8))
    {
      return DetectFtyp(data);
    }

    // QuickTime antigo, que começa direto por uma caixa de conteúdo, sem ftyp. Um texto também pode ter "wide" ou
    // "moov" nos bytes 4 a 7 ("The wide road"): a caixa só vale quando o início não é texto puro, e o de um vídeo
    // tem os bytes nulos do tamanho da caixa e do conteúdo
    if (data.Length >= 8 && QuickTimeAtoms.Contains(Ascii(data.Slice(4, 4))) && DetectText(data) == EFileFormat.Unknown)
    {
      return EFileFormat.QuickTime;
    }

    return null;
  }

  /// <summary>
  /// Confere o cabeçalho do BMP: a marca, os bytes reservados zerados e um cabeçalho DIB de tamanho conhecido.
  /// </summary>
  /// <remarks>Só a marca <c>BM</c> confundiria com qualquer texto que começa com essas letras.</remarks>
  /// <param name="data">O início do conteúdo.</param>
  /// <returns>Verdadeiro para um BMP.</returns>
  private static bool IsBmp(ReadOnlySpan<byte> data)
  {
    if (data.Length < 18 || !data.StartsWith("BM"u8))
    {
      return false;
    }

    return BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(6, 4)) == 0
      && BmpHeaderSizes.Contains(BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(14, 4)));
  }

  /// <summary>
  /// Separa os formatos ISO pelas marcas da caixa <c>ftyp</c>: primeiro a marca principal, depois as compatíveis.
  /// </summary>
  /// <param name="data">O início do conteúdo, com a caixa ftyp.</param>
  /// <returns>O formato, ou <see cref="EFileFormat.Unknown"/> para marcas desconhecidas.</returns>
  private static EFileFormat DetectFtyp(ReadOnlySpan<byte> data)
  {
    var size = BinaryPrimitives.ReadUInt32BigEndian(data);

    // O tamanho declarado limita a lista de marcas; um valor fora da faixa fica no que foi lido
    var end = size >= 16 && size <= data.Length ? (int)size : data.Length;
    var major = Ascii(data.Slice(8, 4));

    var compatible = new List<string>();

    for (var offset = 16; offset + 4 <= end; offset += 4)
    {
      compatible.Add(Ascii(data.Slice(offset, 4)));
    }

    // A marca principal decide quando é uma das conhecidas
    var byMajor = BrandFormat(major);

    if (byMajor is not null)
    {
      return byMajor.Value;
    }

    // O CR3 da Canon declara isom entre as compatíveis, mas não é vídeo
    if (major == "crx ")
    {
      return EFileFormat.Unknown;
    }

    // Senão, as compatíveis, das imagens para os vídeos: um HEIF que declara mif1 e avif é AVIF
    if (compatible.Any(AvifBrands.Contains))
    {
      return EFileFormat.Avif;
    }

    if (compatible.Any(HeicBrands.Contains))
    {
      return EFileFormat.Heic;
    }

    if (HeifBrands.Contains(major) || compatible.Any(HeifBrands.Contains))
    {
      return EFileFormat.Heif;
    }

    if (compatible.Any(Mp4Brands.Contains))
    {
      return EFileFormat.Mp4;
    }

    return compatible.Contains("qt  ") ? EFileFormat.QuickTime : EFileFormat.Unknown;
  }

  /// <summary>
  /// Formato decidido só pela marca principal da caixa <c>ftyp</c>.
  /// </summary>
  /// <param name="brand">A marca principal.</param>
  /// <returns>O formato, ou nulo quando a marca não decide sozinha.</returns>
  private static EFileFormat? BrandFormat(string brand)
  {
    if (AvifBrands.Contains(brand))
    {
      return EFileFormat.Avif;
    }

    if (HeicBrands.Contains(brand))
    {
      return EFileFormat.Heic;
    }

    if (brand == "qt  ")
    {
      return EFileFormat.QuickTime;
    }

    if (ThreeGppPrefixes.Any(prefix => brand.StartsWith(prefix, StringComparison.Ordinal)))
    {
      return EFileFormat.ThreeGpp;
    }

    return Mp4Brands.Contains(brand) ? EFileFormat.Mp4 : null;
  }

  /// <summary>
  /// Lê o DocType do cabeçalho EBML para separar o WebM do Matroska.
  /// </summary>
  /// <param name="data">O início do conteúdo, com o cabeçalho EBML.</param>
  /// <returns>O formato, ou <see cref="EFileFormat.Unknown"/> sem DocType conhecido.</returns>
  private static EFileFormat DetectEbml(ReadOnlySpan<byte> data)
  {
    var position = 4;

    if (!TryReadVint(data, ref position, out var headerSize))
    {
      return EFileFormat.Unknown;
    }

    // Os elementos do cabeçalho vão até o tamanho declarado, ou até onde foi lido
    var end = headerSize > (ulong)(data.Length - position) ? data.Length : position + (int)headerSize;

    while (position < end)
    {
      if (!TryReadElementId(data, ref position, out var id)
        || !TryReadVint(data, ref position, out var size)
        || size > (ulong)(end - position))
      {
        break;
      }

      // DocType (0x4282): "webm" ou "matroska", às vezes com bytes nulos de preenchimento no fim
      if (id == 0x4282)
      {
        var docType = data.Slice(position, (int)size).TrimEnd((byte)0);

        return docType.SequenceEqual("webm"u8) ? EFileFormat.WebM
          : docType.SequenceEqual("matroska"u8) ? EFileFormat.Matroska
          : EFileFormat.Unknown;
      }

      position += (int)size;
    }

    return EFileFormat.Unknown;
  }

  /// <summary>
  /// Lê um inteiro de tamanho variável do EBML (o tamanho de um elemento), sem o bit marcador.
  /// </summary>
  /// <param name="data">O conteúdo.</param>
  /// <param name="position">A posição de leitura, avançada depois do inteiro.</param>
  /// <param name="value">O valor lido.</param>
  /// <returns>Verdadeiro quando o inteiro coube no que foi lido.</returns>
  private static bool TryReadVint(ReadOnlySpan<byte> data, ref int position, out ulong value)
  {
    value = 0;

    if (position >= data.Length || data[position] == 0)
    {
      return false;
    }

    // O número de zeros à esquerda do primeiro byte diz quantos bytes o inteiro ocupa
    var length = System.Numerics.BitOperations.LeadingZeroCount((uint)data[position]) - 23;

    if (position + length > data.Length)
    {
      return false;
    }

    value = (ulong)(data[position] & (0xFF >> length));

    for (var index = 1; index < length; index++)
    {
      value = (value << 8) | data[position + index];
    }

    position += length;

    return true;
  }

  /// <summary>
  /// Lê o identificador de um elemento EBML, que guarda o bit marcador.
  /// </summary>
  /// <param name="data">O conteúdo.</param>
  /// <param name="position">A posição de leitura, avançada depois do identificador.</param>
  /// <param name="id">O identificador lido.</param>
  /// <returns>Verdadeiro quando o identificador coube no que foi lido.</returns>
  private static bool TryReadElementId(ReadOnlySpan<byte> data, ref int position, out uint id)
  {
    id = 0;

    if (position >= data.Length || data[position] < 0x10)
    {
      return false;
    }

    // Identificadores têm de 1 a 4 bytes
    var length = System.Numerics.BitOperations.LeadingZeroCount((uint)data[position]) - 23;

    if (position + length > data.Length)
    {
      return false;
    }

    for (var index = 0; index < length; index++)
    {
      id = (id << 8) | data[position + index];
    }

    position += length;

    return true;
  }

  /// <summary>
  /// Reconhece HTML, SVG e XML pelo início do texto.
  /// </summary>
  /// <param name="data">O início do conteúdo.</param>
  /// <returns>O formato, ou nulo quando o conteúdo não começa por uma marcação.</returns>
  private static EFileFormat? DetectMarkup(ReadOnlySpan<byte> data)
  {
    // O UTF-16 com marca de ordem também é texto que o navegador lê como marcação: cada caractere ASCII vira um byte,
    // para a mesma conferência
    if (data.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]) || data.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]))
    {
      data = NarrowUtf16(data);
    }

    // A marca de ordem do UTF-8 e os espaços do começo não mudam o que o texto é
    if (data.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
    {
      data = data[3..];
    }

    data = data.TrimStart(" \t\n\r\f"u8);

    if (data.IsEmpty || data[0] != (byte)'<')
    {
      return null;
    }

    // Um prólogo XML, um comentário ou um doctype podem vir antes do elemento svg
    if (StartsWithIgnoreCase(data, "<svg") || StartsWithIgnoreCase(data, "<?xml") || StartsWithIgnoreCase(data, "<!--")
      || StartsWithIgnoreCase(data, "<!DOCTYPE svg"))
    {
      // O doctype do SVG basta, mesmo com o elemento svg depois dos bytes lidos
      if (IndexOfIgnoreCase(data, "<svg") >= 0 || StartsWithIgnoreCase(data, "<!DOCTYPE svg"))
      {
        return EFileFormat.Svg;
      }
    }

    // O comentário é marca de HTML no WHATWG sem o byte que encerra a tag: "<!--x" também é HTML
    if (StartsWithIgnoreCase(data, "<!--"))
    {
      return EFileFormat.Html;
    }

    // As marcas do WHATWG valem quando seguidas de espaço ou de '>' (o "tag-terminating byte")
    foreach (var marker in HtmlMarkers)
    {
      if (data.Length > marker.Length + 1
        && StartsWithIgnoreCase(data[1..], marker)
        && data[marker.Length + 1] is (byte)' ' or (byte)'>')
      {
        return EFileFormat.Html;
      }
    }

    return StartsWithIgnoreCase(data, "<?xml") ? EFileFormat.Xml : null;
  }

  /// <summary>
  /// Converte o UTF-16 com marca de ordem num byte por caractere, para a conferência da marcação.
  /// </summary>
  /// <remarks>
  /// A marcação é ASCII: um caractere fora dele vira <c>?</c>, que não forma nenhuma das marcas conferidas. A marca de
  /// ordem sai, e um último byte sem par fica de fora.
  /// </remarks>
  /// <param name="data">O início do conteúdo, com a marca de ordem do UTF-16.</param>
  /// <returns>Os caracteres, um byte cada.</returns>
  private static byte[] NarrowUtf16(ReadOnlySpan<byte> data)
  {
    var littleEndian = data[0] == 0xFF;
    var narrow = new byte[(data.Length - 2) / 2];

    for (var index = 0; index < narrow.Length; index++)
    {
      var first = data[2 + (index * 2)];
      var second = data[3 + (index * 2)];
      var (low, high) = littleEndian ? (first, second) : (second, first);

      narrow[index] = high == 0 && low < 0x80 ? low : (byte)'?';
    }

    return narrow;
  }

  /// <summary>
  /// Reconhece o texto puro: sem o byte nulo e sem caracteres de controle além dos espaços.
  /// </summary>
  /// <param name="data">O início do conteúdo.</param>
  /// <returns><see cref="EFileFormat.Text"/>, ou <see cref="EFileFormat.Unknown"/> para conteúdo binário.</returns>
  private static EFileFormat DetectText(ReadOnlySpan<byte> data)
  {
    // O UTF-16 tem bytes nulos no meio do texto; a marca de ordem identifica
    if (data.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]) || data.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]))
    {
      return EFileFormat.Text;
    }

    foreach (var value in data)
    {
      // Tabulação, quebra de linha, tabulação vertical, avanço de página e retorno de carro são texto. O escape
      // (0x1B) não é: um arquivo com sequências de cor de terminal não passa como texto puro
      if (value < 0x20 && value is not (0x09 or 0x0A or 0x0B or 0x0C or 0x0D))
      {
        return EFileFormat.Unknown;
      }
    }

    return EFileFormat.Text;
  }

  /// <summary>
  /// Converte quatro bytes ASCII (uma marca ou o nome de uma caixa) em texto.
  /// </summary>
  /// <param name="data">Os bytes.</param>
  /// <returns>O texto, com os bytes fora do ASCII trocados por '?'.</returns>
  private static string Ascii(ReadOnlySpan<byte> data)
  {
    Span<char> chars = stackalloc char[data.Length];

    for (var index = 0; index < data.Length; index++)
    {
      chars[index] = data[index] is >= 0x20 and < 0x7F ? (char)data[index] : '?';
    }

    return new string(chars);
  }

  /// <summary>
  /// Indica se o conteúdo começa com o texto ASCII, sem diferenciar maiúsculas de minúsculas.
  /// </summary>
  /// <param name="data">O conteúdo.</param>
  /// <param name="text">O texto ASCII.</param>
  /// <returns>Verdadeiro quando começa com o texto.</returns>
  private static bool StartsWithIgnoreCase(ReadOnlySpan<byte> data, string text)
  {
    if (data.Length < text.Length)
    {
      return false;
    }

    for (var index = 0; index < text.Length; index++)
    {
      if (char.ToLowerInvariant((char)data[index]) != char.ToLowerInvariant(text[index]))
      {
        return false;
      }
    }

    return true;
  }

  /// <summary>
  /// Procura o texto ASCII no conteúdo, sem diferenciar maiúsculas de minúsculas.
  /// </summary>
  /// <param name="data">O conteúdo.</param>
  /// <param name="text">O texto ASCII.</param>
  /// <returns>A posição do texto, ou -1.</returns>
  private static int IndexOfIgnoreCase(ReadOnlySpan<byte> data, string text)
  {
    for (var index = 0; index + text.Length <= data.Length; index++)
    {
      if (StartsWithIgnoreCase(data[index..], text))
      {
        return index;
      }
    }

    return -1;
  }

  #endregion
}
