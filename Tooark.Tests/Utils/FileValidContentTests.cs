using System.Text;
using Tooark.Utils;
using Tooark.Utils.Enums;
using static Tooark.Tests.Utils.FileSignatureTests;

namespace Tooark.Tests.Utils;

public class FileValidContentTests
{
  // Conteúdos mínimos de cada formato, só com a assinatura e alguns bytes a mais
  private static readonly byte[] Png = Hex("89 50 4E 47 0D 0A 1A 0A 00 00 00 0D 49 48 44 52", 64);
  private static readonly byte[] Jpeg = Hex("FF D8 FF E0 00 10 4A 46 49 46", 64);
  private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\n%âãÏÓ\n1 0 obj\n<<>>\nendobj\n");
  private static readonly byte[] Zip = Hex("50 4B 03 04 14 00 06 00", 64);
  private static readonly byte[] CompoundFile = Hex("D0 CF 11 E0 A1 B1 1A E1", 64);
  private static readonly byte[] Svg = Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>");
  private static readonly byte[] Html = Encoding.UTF8.GetBytes("<html><script>alert(1)</script></html>");

  // Abre o conteúdo como um fluxo com busca, como o de um arquivo enviado
  private static MemoryStream Fluxo(byte[] content) => new(content);

  // A imagem passa quando o conteúdo é de uma das imagens e a extensão é a do formato encontrado
  [Theory]
  [InlineData("foto.png", "png", true)]
  [InlineData("foto.PNG", "png", true)]
  [InlineData("foto.jpeg", "jpeg", true)]
  [InlineData("foto.jpg", "png", false)]
  [InlineData("foto.png", "svg", false)]
  [InlineData("foto.jpg", "html", false)]
  [InlineData("foto.svg", "svg", false)]
  [InlineData("foto.png", "pdf", false)]
  public void IsImageFile_ShouldCheckTheContent(string fileName, string content, bool expected)
  {
    // Arrange
    using var stream = Fluxo(Conteudo(content));

    // Act
    var result = FileValid.IsImageFile(fileName, stream);

    // Assert
    Assert.Equal(expected, result);
  }

  // As regras do nome e do tamanho continuam valendo, e o tamanho é o que resta do fluxo
  [Fact]
  public void IsImageFile_ShouldApplyTheSizeLimit()
  {
    // Arrange
    using var stream = Fluxo(Png);

    // Act & Assert
    Assert.True(FileValid.IsImageFile("foto.png", stream, Png.Length));
    Assert.False(FileValid.IsImageFile("foto.png", stream, Png.Length - 1));
    Assert.False(FileValid.IsImageFile("foto.png", Fluxo([])));
  }

  // A conferência lê o início do conteúdo sem mudar a posição do fluxo
  [Fact]
  public void IsImageFile_ShouldKeepTheStreamPosition()
  {
    // Arrange
    using var stream = Fluxo([0, 0, .. Png]);
    stream.Position = 2;

    // Act
    var result = FileValid.IsImageFile("foto.png", stream);

    // Assert
    Assert.True(result);
    Assert.Equal(2, stream.Position);
  }

  // Um fluxo sem busca, ou nulo, é erro de quem chamou
  [Fact]
  public void IsImageFile_ShouldRejectStreamsWithoutSeek()
  {
    // Arrange
    using var stream = new FluxoSemBusca(Png);

    // Act & Assert
    Assert.Throws<ArgumentException>(() => FileValid.IsImageFile("foto.png", stream));
    Assert.Throws<ArgumentNullException>(() => FileValid.IsImageFile("foto.png", (Stream)null!));
  }

  // O documento passa pelo PDF, pelos contêineres do Office e pelo texto puro, cada um com as extensões dele
  [Theory]
  [InlineData("contrato.pdf", "pdf", true)]
  [InlineData("planilha.xlsx", "zip", true)]
  [InlineData("contrato.doc", "cfb", true)]
  [InlineData("dados.csv", "text", true)]
  [InlineData("contrato.pdf", "zip", false)]
  [InlineData("planilha.xlsx", "cfb", false)]
  [InlineData("notas.txt", "html", false)]
  [InlineData("notas.txt", "svg", false)]
  [InlineData("notas.txt", "html-utf16", false)]
  [InlineData("foto.png", "png", false)]
  public void IsDocumentFile_ShouldCheckTheContent(string fileName, string content, bool expected)
  {
    // Arrange
    using var stream = Fluxo(Conteudo(content));

    // Act
    var result = FileValid.IsDocumentFile(fileName, stream);

    // Assert
    Assert.Equal(expected, result);
  }

  // O vídeo passa pelo AVI, MP4, MPEG e ASF; um MOV ou um WebM chamado .mp4 é recusado
  [Theory]
  [InlineData("aula.mp4", "mp4", true)]
  [InlineData("aula.avi", "avi", true)]
  [InlineData("aula.mpg", "mpeg", true)]
  [InlineData("aula.wmv", "asf", true)]
  [InlineData("aula.mp4", "mov", false)]
  [InlineData("aula.mp4", "webm", false)]
  [InlineData("aula.mov", "mov", false)]
  public void IsVideoFile_ShouldCheckTheContent(string fileName, string content, bool expected)
  {
    // Arrange
    using var stream = Fluxo(Conteudo(content));

    // Act
    var result = FileValid.IsVideoFile(fileName, stream);

    // Assert
    Assert.Equal(expected, result);
  }

  // A lista própria aceita só os formatos informados, cada um com as extensões dele
  [Theory]
  [InlineData("IMG_0001.HEIC", "heic", true)]
  [InlineData("foto.avif", "avif", true)]
  [InlineData("IMG_0001.heic", "jpeg", false)]
  [InlineData("foto.jpg", "jpeg", false)]
  [InlineData("aula.mov", "mov", false)]
  public void IsCustomFile_ShouldAcceptOnlyTheListedFormats(string fileName, string content, bool expected)
  {
    // Arrange
    using var stream = Fluxo(Conteudo(content));

    // Act
    var result = FileValid.IsCustomFile(fileName, stream, [EFileFormat.Heic, EFileFormat.Avif]);

    // Assert
    Assert.Equal(expected, result);
  }

  // A lista vazia recusa tudo, o desconhecido na lista não tem efeito, e a lista nula é erro de quem chamou
  [Fact]
  public void IsCustomFile_ShouldHandleEmptyAndUnknownLists()
  {
    // Arrange
    using var stream = Fluxo(Hex("00 01 02 03"));

    // Act & Assert
    Assert.False(FileValid.IsCustomFile("foto.png", Fluxo(Png), []));
    Assert.False(FileValid.IsCustomFile("arquivo.bin", stream, [EFileFormat.Unknown]));
    Assert.False(FileValid.IsCustomFile("foto.png", Fluxo(Png), [EFileFormat.Png], 10));
    Assert.Throws<ArgumentNullException>(() => FileValid.IsCustomFile("foto.png", Fluxo(Png), null!));
  }

  // Conteúdo de cada formato usado nos testes
  private static byte[] Conteudo(string nome) => nome switch
  {
    "png" => Png,
    "jpeg" => Jpeg,
    "pdf" => Pdf,
    "zip" => Zip,
    "cfb" => CompoundFile,
    "svg" => Svg,
    "html" => Html,
    "text" => Encoding.Latin1.GetBytes("nome;cidade\r\nJoão;São Paulo\r\n"),
    "html-utf16" => [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("<html><script>alert(1)</script></html>")],
    "heic" => Ftyp("heic", "mif1", "heic"),
    "avif" => Ftyp("avif", "mif1", "miaf"),
    "mp4" => Ftyp("isom", "isom", "avc1"),
    "mov" => Ftyp("qt  ", "qt  "),
    "webm" => Ebml("webm"),
    "avi" => Hex("52 49 46 46 24 00 00 00 41 56 49 20 4C 49 53 54", 32),
    "mpeg" => Hex("00 00 01 BA 44 00 04 00", 32),
    "asf" => Hex("30 26 B2 75 8E 66 CF 11 A6 D9 00 AA 00 62 CE 6C", 32),
    _ => throw new ArgumentOutOfRangeException(nameof(nome)),
  };
}
