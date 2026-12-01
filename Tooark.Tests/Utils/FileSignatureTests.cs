using System.Text;
using Tooark.Utils;
using Tooark.Utils.Enums;

namespace Tooark.Tests.Utils;

public class FileSignatureTests
{
  // Converte uma sequência hexadecimal ("FF D8 FF") em bytes, completando com zeros até o tamanho pedido
  internal static byte[] Hex(string hex, int padTo = 0)
  {
    var bytes = Convert.FromHexString(hex.Replace(" ", string.Empty, StringComparison.Ordinal));

    return bytes.Length >= padTo ? bytes : [.. bytes, .. new byte[padTo - bytes.Length]];
  }

  // Monta o início de um contêiner ISO: a caixa ftyp com a marca principal e as compatíveis, e uma caixa a seguir
  internal static byte[] Ftyp(string major, params string[] compatible)
  {
    var size = 16 + (4 * compatible.Length);
    var box = new List<byte>();

    box.AddRange([(byte)(size >> 24), (byte)(size >> 16), (byte)(size >> 8), (byte)size]);
    box.AddRange("ftyp"u8.ToArray());
    box.AddRange(Encoding.ASCII.GetBytes(major));
    box.AddRange([0, 0, 0, 0]);

    foreach (var brand in compatible)
    {
      box.AddRange(Encoding.ASCII.GetBytes(brand));
    }

    // A caixa seguinte (meta ou moov) só para o conteúdo não terminar na ftyp
    box.AddRange([0, 0, 0, 8]);
    box.AddRange("meta"u8.ToArray());

    return [.. box];
  }

  // Monta o cabeçalho EBML com o DocType informado, como o de um WebM ou de um Matroska
  internal static byte[] Ebml(string docType)
  {
    var type = Encoding.ASCII.GetBytes(docType);

    // EBMLVersion (0x4286) = 1, EBMLReadVersion (0x42F7) = 1 e DocType (0x4282)
    byte[] children = [0x42, 0x86, 0x81, 0x01, 0x42, 0xF7, 0x81, 0x01, 0x42, 0x82, (byte)(0x80 | type.Length), .. type];

    return [0x1A, 0x45, 0xDF, 0xA3, (byte)(0x80 | children.Length), .. children, 0x18, 0x53, 0x80, 0x67];
  }

  // Cada assinatura binária reconhecida no início do conteúdo
  [Theory]
  [InlineData("FF D8 FF E0 00 10 4A 46 49 46", EFileFormat.Jpeg)]
  [InlineData("FF D8 FF E1 00 10 45 78 69 66", EFileFormat.Jpeg)]
  [InlineData("89 50 4E 47 0D 0A 1A 0A 00 00 00 0D 49 48 44 52", EFileFormat.Png)]
  [InlineData("47 49 46 38 39 61 01 00 01 00", EFileFormat.Gif)]
  [InlineData("47 49 46 38 37 61 01 00 01 00", EFileFormat.Gif)]
  [InlineData("52 49 46 46 24 00 00 00 57 45 42 50 56 50 38 20", EFileFormat.WebP)]
  [InlineData("52 49 46 46 24 00 00 00 41 56 49 20 4C 49 53 54", EFileFormat.Avi)]
  [InlineData("52 49 46 46 24 00 00 00 57 41 56 45 66 6D 74 20", EFileFormat.Unknown)]
  [InlineData("49 49 2A 00 08 00 00 00", EFileFormat.Tiff)]
  [InlineData("4D 4D 00 2A 00 00 00 08", EFileFormat.Tiff)]
  [InlineData("49 49 2B 00 08 00 00 00", EFileFormat.Tiff)]
  [InlineData("42 4D 3A 00 00 00 00 00 00 00 36 00 00 00 28 00 00 00", EFileFormat.Bmp)]
  [InlineData("42 4D 3A 00 00 00 00 00 00 00 7A 00 00 00 6C 00 00 00", EFileFormat.Bmp)]
  [InlineData("25 50 44 46 2D 31 2E 37 0A", EFileFormat.Pdf)]
  [InlineData("25 21 50 53 2D 41 64 6F 62 65 2D 33 2E 30", EFileFormat.PostScript)]
  [InlineData("C5 D0 D3 C6 1E 00 00 00", EFileFormat.PostScript)]
  [InlineData("50 4B 03 04 14 00 06 00", EFileFormat.Zip)]
  [InlineData("50 4B 05 06 00 00 00 00", EFileFormat.Zip)]
  [InlineData("D0 CF 11 E0 A1 B1 1A E1 00 00", EFileFormat.CompoundFile)]
  [InlineData("30 26 B2 75 8E 66 CF 11 A6 D9 00 AA 00 62 CE 6C", EFileFormat.Asf)]
  [InlineData("00 00 01 BA 44 00 04 00 04 01", EFileFormat.Mpeg)]
  [InlineData("00 00 01 B3 14 00 F0 13", EFileFormat.Mpeg)]
  [InlineData("00 00 00 08 77 69 64 65 00 00 00 10 6D 64 61 74", EFileFormat.QuickTime)]
  [InlineData("00 00 01 00 6D 6F 6F 76 00 00 00 6C 6D 76 68 64", EFileFormat.QuickTime)]
  public void Detect_ShouldRecognizeBinarySignatures(string hex, EFileFormat expected)
  {
    // Arrange
    var header = Hex(hex, 32);

    // Act
    var result = FileSignature.Detect(header);

    // Assert
    Assert.Equal(expected, result);
  }

  // As marcas da caixa ftyp separam HEIC, HEIF, AVIF, MP4, MOV e 3GP, primeiro pela principal e depois pelas compatíveis
  [Theory]
  [InlineData("heic", "mif1,heic", EFileFormat.Heic)]
  [InlineData("heix", "mif1,heix", EFileFormat.Heic)]
  [InlineData("hevc", "msf1,hevc", EFileFormat.Heic)]
  [InlineData("mif1", "heic", EFileFormat.Heic)]
  [InlineData("avif", "mif1,miaf", EFileFormat.Avif)]
  [InlineData("avis", "msf1,miaf", EFileFormat.Avif)]
  [InlineData("mif1", "avif,miaf", EFileFormat.Avif)]
  [InlineData("mif1", "miaf", EFileFormat.Heif)]
  [InlineData("msf1", "", EFileFormat.Heif)]
  [InlineData("isom", "isom,iso2,avc1,mp41", EFileFormat.Mp4)]
  [InlineData("mp42", "", EFileFormat.Mp4)]
  [InlineData("M4V ", "M4V ,mp42,isom", EFileFormat.Mp4)]
  [InlineData("dash", "iso6,mp41", EFileFormat.Mp4)]
  [InlineData("qt  ", "qt  ", EFileFormat.QuickTime)]
  [InlineData("3gp5", "3gp5,isom", EFileFormat.ThreeGpp)]
  [InlineData("3g2a", "", EFileFormat.ThreeGpp)]
  [InlineData("XYZW", "isom", EFileFormat.Mp4)]
  [InlineData("XYZW", "qt  ", EFileFormat.QuickTime)]
  [InlineData("XYZW", "", EFileFormat.Unknown)]
  [InlineData("crx ", "crx ,isom", EFileFormat.Unknown)]
  public void Detect_ShouldSeparateIsoContainersByBrand(string major, string compatible, EFileFormat expected)
  {
    // Arrange
    var brands = compatible.Length == 0 ? [] : compatible.Split(',');
    var header = Ftyp(major, brands);

    // Act
    var result = FileSignature.Detect(header);

    // Assert
    Assert.Equal(expected, result);
  }

  // A caixa ftyp com tamanho declarado maior do que o lido usa só as marcas que couberam
  [Fact]
  public void Detect_ShouldReadTheBrandsThatFit_WhenFtypIsTruncated()
  {
    // Arrange: a caixa declara 64 bytes, e o conteúdo traz só a principal e uma compatível
    byte[] header = [0, 0, 0, 64, .. "ftyp"u8.ToArray(), .. "mif1"u8.ToArray(), 0, 0, 0, 0, .. "avif"u8.ToArray()];

    // Act
    var result = FileSignature.Detect(header);

    // Assert
    Assert.Equal(EFileFormat.Avif, result);
  }

  // O DocType do cabeçalho EBML separa o WebM do Matroska
  [Theory]
  [InlineData("webm", EFileFormat.WebM)]
  [InlineData("matroska", EFileFormat.Matroska)]
  [InlineData("outro", EFileFormat.Unknown)]
  public void Detect_ShouldSeparateEbmlByDocType(string docType, EFileFormat expected)
  {
    // Act
    var result = FileSignature.Detect(Ebml(docType));

    // Assert
    Assert.Equal(expected, result);
  }

  // Um cabeçalho EBML cortado antes do DocType não é WebM nem Matroska
  [Fact]
  public void Detect_ShouldReturnUnknown_WhenEbmlHeaderIsTruncated()
  {
    // Arrange
    byte[] header = [0x1A, 0x45, 0xDF, 0xA3, 0x9F, 0x42, 0x86, 0x81];

    // Act
    var result = FileSignature.Detect(header);

    // Assert
    Assert.Equal(EFileFormat.Unknown, result);
  }

  // "BM" no início de um texto não é BMP: os bytes reservados e o tamanho do cabeçalho DIB também são conferidos
  [Fact]
  public void Detect_ShouldNotTakeTextStartingWithBmForBmp()
  {
    // Act
    var result = FileSignature.Detect("BM é o começo deste texto, e não de um bitmap."u8);

    // Assert
    Assert.Equal(EFileFormat.Text, result);
  }

  // Um SVG é reconhecido com ou sem prólogo, comentário, doctype, marca de ordem e espaços no começo
  [Theory]
  [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>")]
  [InlineData("<?xml version=\"1.0\"?>\n<svg xmlns=\"http://www.w3.org/2000/svg\"/>")]
  [InlineData("﻿  \r\n<?xml version=\"1.0\" encoding=\"UTF-8\"?><!-- Gerado por um editor --><svg/>")]
  [InlineData("<!DOCTYPE svg PUBLIC \"-//W3C//DTD SVG 1.1//EN\" \"x\"><svg/>")]
  [InlineData("<!-- comentário --><SVG/>")]
  public void Detect_ShouldRecognizeSvg(string text)
  {
    // Act
    var result = FileSignature.Detect(Encoding.UTF8.GetBytes(text));

    // Assert
    Assert.Equal(EFileFormat.Svg, result);
  }

  // As marcas de HTML do WHATWG valem sem diferenciar maiúsculas, seguidas de espaço ou de '>'
  [Theory]
  [InlineData("<!DOCTYPE html><html><body><svg></svg></body></html>")]
  [InlineData("<html lang=\"pt-BR\">")]
  [InlineData("  <SCRIPT>alert(1)</SCRIPT>")]
  [InlineData("<iframe src=\"https://exemplo.com\">")]
  [InlineData("<p>olá</p>")]
  [InlineData("<!-- só um comentário -->")]
  public void Detect_ShouldRecognizeHtml(string text)
  {
    // Act
    var result = FileSignature.Detect(Encoding.UTF8.GetBytes(text));

    // Assert
    Assert.Equal(EFileFormat.Html, result);
  }

  // A marcação em UTF-16 com marca de ordem é reconhecida como em 8 bits: um HTML chamado notas.txt não passa por texto
  [Theory]
  [InlineData("<html><body><script>alert(1)</script></body></html>", true, EFileFormat.Html)]
  [InlineData("<html><body><script>alert(1)</script></body></html>", false, EFileFormat.Html)]
  [InlineData("  <svg xmlns=\"http://www.w3.org/2000/svg\"/>", true, EFileFormat.Svg)]
  [InlineData("<?xml version=\"1.0\"?><nota/>", false, EFileFormat.Xml)]
  [InlineData("nome;cidade\r\nJoão;São Paulo", true, EFileFormat.Text)]
  public void Detect_ShouldRecognizeMarkupInUtf16(string text, bool littleEndian, EFileFormat expected)
  {
    // Arrange
    var encoding = new UnicodeEncoding(bigEndian: !littleEndian, byteOrderMark: true);
    byte[] content = [.. encoding.GetPreamble(), .. encoding.GetBytes(text)];

    // Act & Assert
    Assert.Equal(expected, FileSignature.Detect(content));
  }

  // O doctype do SVG basta, mesmo com o elemento svg depois dos bytes lidos; um comentário sem svg é HTML, como no WHATWG
  [Theory]
  [InlineData("<!DOCTYPE svg PUBLIC \"-//W3C//DTD SVG 1.1//EN\" \"x\">", EFileFormat.Svg)]
  [InlineData("<!--x", EFileFormat.Html)]
  [InlineData("<!--", EFileFormat.Html)]
  public void Detect_ShouldNotLetLongMarkupPassAsText(string start, EFileFormat expected)
  {
    // Arrange: o começo e um comentário longo empurram o elemento svg para depois dos 512 bytes lidos
    var content = Encoding.UTF8.GetBytes($"{start}<!-- {new string('x', 600)} --><svg xmlns=\"http://www.w3.org/2000/svg\"/>");

    // Act & Assert
    Assert.Equal(expected, FileSignature.Detect(content));
  }

  // Um texto com o nome de uma caixa do QuickTime nos bytes 4 a 7 continua sendo texto
  [Theory]
  [InlineData("The wide road goes on.")]
  [InlineData("Too wide for the page")]
  [InlineData("The moov atom is described below")]
  [InlineData("Old mdat notes")]
  public void Detect_ShouldNotTakeTextForLegacyQuickTime(string text)
  {
    Assert.Equal(EFileFormat.Text, FileSignature.Detect(Encoding.UTF8.GetBytes(text)));
  }

  // O escape (0x1B) é caractere de controle: um log com sequências de cor de terminal não passa como texto puro
  [Fact]
  public void Detect_ShouldNotTakeTextWithTerminalColorsForText()
  {
    // Act
    var colorido = FileSignature.Detect(Encoding.UTF8.GetBytes("\u001b[31mERRO\u001b[0m falha ao gravar o arquivo"));
    var semCor = FileSignature.Detect(Encoding.UTF8.GetBytes("ERRO falha ao gravar o arquivo"));

    // Assert
    Assert.Equal(EFileFormat.Unknown, colorido);
    Assert.Equal(EFileFormat.Text, semCor);
  }

  // Um XML sem o elemento svg é XML; uma tag que não é das marcas de HTML não é HTML
  [Theory]
  [InlineData("<?xml version=\"1.0\"?><nota><para>Ana</para></nota>", EFileFormat.Xml)]
  [InlineData("<pedido id=\"1\"/>", EFileFormat.Text)]
  [InlineData("<pre>texto</pre>", EFileFormat.Text)]
  public void Detect_ShouldNotTakeOtherMarkupForHtml(string text, EFileFormat expected)
  {
    // Act
    var result = FileSignature.Detect(Encoding.UTF8.GetBytes(text));

    // Assert
    Assert.Equal(expected, result);
  }

  // Texto em qualquer codificação de 8 bits é texto, inclusive o Windows-1252 dos CSVs do Excel e o UTF-16 com marca
  [Fact]
  public void Detect_ShouldRecognizePlainText()
  {
    // Arrange
    byte[] utf8 = Encoding.UTF8.GetBytes("nome;cidade\r\nJoão;São Paulo\r\n");
    byte[] windows1252 = [0x6E, 0x6F, 0x6D, 0x65, 0x3B, 0x4A, 0x6F, 0xE3, 0x6F, 0x0D, 0x0A, 0x09, 0x0C];
    byte[] utf16 = [0xFF, 0xFE, 0x6E, 0x00, 0x6F, 0x00];

    // Act & Assert
    Assert.Equal(EFileFormat.Text, FileSignature.Detect(utf8));
    Assert.Equal(EFileFormat.Text, FileSignature.Detect(windows1252));
    Assert.Equal(EFileFormat.Text, FileSignature.Detect(utf16));
  }

  // Conteúdo binário sem assinatura conhecida, ou vazio, é desconhecido
  [Theory]
  [InlineData("")]
  [InlineData("00")]
  [InlineData("7F 45 4C 46 02 01 01 00")]
  [InlineData("4D 5A 90 00 03 00 00 00")]
  [InlineData("41 42 43 00 44")]
  public void Detect_ShouldReturnUnknown_ForBinaryWithoutSignature(string hex)
  {
    // Act
    var result = FileSignature.Detect(Hex(hex));

    // Assert
    Assert.Equal(EFileFormat.Unknown, result);
  }

  // Só o início é examinado: o que vem depois de HeaderLength não muda o resultado
  [Fact]
  public void Detect_ShouldOnlyLookAtTheHeader()
  {
    // Arrange: texto até o fim do cabeçalho, e um byte nulo logo depois
    var content = Enumerable.Repeat((byte)'a', FileSignature.HeaderLength + 100).ToArray();
    content[FileSignature.HeaderLength + 10] = 0;

    // Act
    var result = FileSignature.Detect(content);

    // Assert
    Assert.Equal(EFileFormat.Text, result);
  }

  // A detecção pelo fluxo começa na posição atual e devolve o fluxo para ela
  [Fact]
  public void Detect_ShouldNotConsumeTheStream()
  {
    // Arrange
    byte[] content = [1, 2, 3, .. Hex("89 50 4E 47 0D 0A 1A 0A", 40)];
    using var stream = new MemoryStream(content) { Position = 3 };

    // Act
    var result = FileSignature.Detect(stream);

    // Assert
    Assert.Equal(EFileFormat.Png, result);
    Assert.Equal(3, stream.Position);
  }

  // A versão assíncrona faz o mesmo
  [Fact]
  public async Task DetectAsync_ShouldNotConsumeTheStream()
  {
    // Arrange
    using var stream = new MemoryStream(Ebml("webm"));

    // Act
    var result = await FileSignature.DetectAsync(stream, TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal(EFileFormat.WebM, result);
    Assert.Equal(0, stream.Position);
  }

  // Um fluxo que entrega poucos bytes por leitura ainda tem o cabeçalho inteiro lido
  [Fact]
  public void Detect_ShouldReadUntilTheHeaderIsComplete()
  {
    // Arrange
    using var stream = new FluxoAosPoucos(Ftyp("mif1", "miaf", "heic"));

    // Act
    var result = FileSignature.Detect(stream);

    // Assert
    Assert.Equal(EFileFormat.Heic, result);
    Assert.Equal(0, stream.Position);
  }

  // Sem busca, a leitura consumiria o conteúdo de quem chamou: o fluxo é recusado
  [Fact]
  public async Task Detect_ShouldRejectStreamsWithoutSeek()
  {
    // Arrange
    using var stream = new FluxoSemBusca([0xFF, 0xD8, 0xFF]);

    // Act & Assert
    Assert.Throws<ArgumentException>(() => FileSignature.Detect(stream));
    await Assert.ThrowsAsync<ArgumentException>(() => FileSignature.DetectAsync(stream, TestContext.Current.CancellationToken));
    Assert.Throws<ArgumentNullException>(() => FileSignature.Detect((Stream)null!));
  }

  // Todo formato reconhecido tem tipo MIME e extensão; o desconhecido não tem nenhum dos dois
  [Fact]
  public void GetMimeTypeAndExtension_ShouldCoverEveryFormat()
  {
    foreach (var format in Enum.GetValues<EFileFormat>().Where(f => f != EFileFormat.Unknown))
    {
      Assert.False(string.IsNullOrWhiteSpace(FileSignature.GetMimeType(format)), format.ToString());
      Assert.StartsWith(".", FileSignature.GetExtension(format), StringComparison.Ordinal);
      Assert.True(FileSignature.MatchesExtension(format, $"arquivo{FileSignature.GetExtension(format)}"), format.ToString());
    }

    Assert.Null(FileSignature.GetMimeType(EFileFormat.Unknown));
    Assert.Null(FileSignature.GetExtension(EFileFormat.Unknown));
  }

  // Alguns tipos MIME e extensões usuais
  [Theory]
  [InlineData(EFileFormat.Jpeg, "image/jpeg", ".jpg")]
  [InlineData(EFileFormat.Heic, "image/heic", ".heic")]
  [InlineData(EFileFormat.Avif, "image/avif", ".avif")]
  [InlineData(EFileFormat.Svg, "image/svg+xml", ".svg")]
  [InlineData(EFileFormat.QuickTime, "video/quicktime", ".mov")]
  [InlineData(EFileFormat.Matroska, "video/x-matroska", ".mkv")]
  public void GetMimeTypeAndExtension_ShouldReturnTheUsualValues(EFileFormat format, string mimeType, string extension)
  {
    // Act & Assert
    Assert.Equal(mimeType, FileSignature.GetMimeType(format));
    Assert.Equal(extension, FileSignature.GetExtension(format));
  }

  // A extensão do nome é comparada sem diferenciar maiúsculas, e os contêineres valem para os documentos deles
  [Theory]
  [InlineData(EFileFormat.Jpeg, "foto.JPEG", true)]
  [InlineData(EFileFormat.Jpeg, "foto.png", false)]
  [InlineData(EFileFormat.Heic, "IMG_0001.HEIC", true)]
  [InlineData(EFileFormat.Heif, "IMG_0001.heic", true)]
  [InlineData(EFileFormat.Zip, "planilha.xlsx", true)]
  [InlineData(EFileFormat.CompoundFile, "contrato.doc", true)]
  [InlineData(EFileFormat.Text, "dados.csv", true)]
  [InlineData(EFileFormat.Mp4, "aula.mov", false)]
  [InlineData(EFileFormat.Asf, "aula.wmv", true)]
  [InlineData(EFileFormat.Png, "sem-extensao", false)]
  [InlineData(EFileFormat.Png, null, false)]
  [InlineData(EFileFormat.Unknown, "arquivo.bin", false)]
  public void MatchesExtension_ShouldCompareTheNameExtension(EFileFormat format, string? fileName, bool expected)
  {
    // Act
    var result = FileSignature.MatchesExtension(format, fileName);

    // Assert
    Assert.Equal(expected, result);
  }

  // Fluxo que entrega no máximo três bytes por leitura, como um fluxo de rede
  private sealed class FluxoAosPoucos(byte[] content) : MemoryStream(content)
  {
    public override int Read(Span<byte> buffer) => base.Read(buffer[..Math.Min(3, buffer.Length)]);
  }

  // Fluxo que não permite busca, como o corpo de uma requisição
  internal sealed class FluxoSemBusca(byte[] content) : MemoryStream(content)
  {
    public override bool CanSeek => false;
  }
}
