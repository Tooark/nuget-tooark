using Microsoft.AspNetCore.Http;
using Moq;
using Tooark.Utils;

namespace Tooark.Tests.Utils;

public class FileConvertTests
{
  // Teste para o método ToMemoryStream(string) com uma string base64 válida.
  [Fact]
  public void ToMemoryStream_ValidBase64String_ReturnsMemoryStream()
  {
    // Arrange
    string base64String = "data:application/pdf;base64,JVBERi0xLjMKJcfs"; // Example base64 string

    // Act
    MemoryStream? result = FileConvert.ToMemoryStream(base64String);

    // Assert
    Assert.NotNull(result);
    Assert.True(result.Length > 0);
  }

  // Teste para o método ToMemoryStream(string) com uma string base64 inválida.
  [Fact]
  public void ToMemoryStream_InvalidBase64String_ReturnsNull()
  {
    // Arrange
    string invalidBase64String = "invalid base64, string";

    // Act
    MemoryStream? result = FileConvert.ToMemoryStream(invalidBase64String);

    // Assert
    Assert.Null(result);
  }

  // Teste para o método ToMemoryStream(string) com uma string vazia.
  [Fact]
  public void ToMemoryStream_EmptyString_ReturnsNull()
  {
    // Arrange
    string emptyString = "";

    // Act
    MemoryStream? result = FileConvert.ToMemoryStream(emptyString);

    // Assert
    Assert.Null(result);
  }

  // Teste para o método ToMemoryStream(IFormFile) com um IFormFile válido.
  [Fact]
  public void ToMemoryStream_FromIFormFile_ReturnsMemoryStream()
  {
    // Arrange
    var mockFile = new Mock<IFormFile>();
    var content = "data:application/pdf;base64,JVBERi0xLjMKJcfs";
    var fileName = "test.pdf";
    var ms = new MemoryStream();
    var writer = new StreamWriter(ms);
    writer.Write(content);
    writer.Flush();
    ms.Position = 0;
    mockFile.Setup(_ => _.OpenReadStream()).Returns(ms);
    mockFile.Setup(_ => _.FileName).Returns(fileName);
    mockFile.Setup(_ => _.Length).Returns(ms.Length);

    // Act
    MemoryStream? result = FileConvert.ToMemoryStream(mockFile.Object);

    // Assert
    Assert.NotNull(result);
    Assert.True(result.Length > 0);
  }

  // Teste para o método ToMemoryStream(IFormFile) com um IFormFile nulo.
  [Fact]
  public void ToMemoryStream_NullIFormFile_ReturnsNull()
  {
    // Arrange
    IFormFile? nullFile = null;

    // Act
    MemoryStream? result = FileConvert.ToMemoryStream(nullFile!);

    // Assert
    Assert.Null(result);
  }

  // Teste para o método Extension(string) com uma string base64 válida.
  [Fact]
  public void Extension_ValidBase64String_ReturnsExtension()
  {
    // Arrange
    string base64String = "data:application/pdf;base64,JVBERi0xLjMKJcfs"; // Example base64 string

    // Act
    string? result = FileConvert.Extension(base64String);

    // Assert
    Assert.Equal("PDF", result);
  }

  // Teste para o método Extension(string) com tipos que têm ponto, hífen, mais ou sublinhado no nome.
  [Theory]
  [InlineData("image/svg+xml", "SVG+XML")]
  [InlineData("image/x-icon", "X-ICON")]
  [InlineData("application/vnd.ms-excel", "VND.MS-EXCEL")]
  [InlineData("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "VND.OPENXMLFORMATS-OFFICEDOCUMENT.SPREADSHEETML.SHEET")]
  [InlineData("application/x_custom", "X_CUSTOM")]
  [InlineData("text/plain;charset=utf-8", "PLAIN")]
  [InlineData("video/mp4", "MP4")]
  public void Extension_ValidMimeSubtype_ReturnsSubtype(string type, string expected)
  {
    // Arrange & Act
    string? result = FileConvert.Extension($"data:{type};base64,JVBERi0xLjMKJcfs");

    // Assert
    Assert.Equal(expected, result);
  }

  // Teste para o método Extension(string) com um tipo que não pode virar nome de arquivo.
  [Theory]
  [InlineData(@"image/..\..\shell.aspx")] // Travessia de diretório com barra invertida
  [InlineData("image/../../shell.aspx")] // Travessia de diretório com barra
  [InlineData("image/png/../../x")] // Barra depois de um tipo válido
  [InlineData("image/c:x")] // Unidade de disco
  [InlineData("image/<script>")] // Marcação
  [InlineData("image/p ng")] // Espaço no meio
  [InlineData("image/png ")] // Espaço no fim
  [InlineData("image/png.")] // Ponto no fim
  [InlineData("image/.png")] // Ponto no início
  [InlineData("image/png\0")] // Caractere nulo
  [InlineData("image/png\r\n")] // Quebra de linha
  [InlineData("image/pñg")] // Letra fora do ASCII
  [InlineData("image/")] // Tipo sem nome
  [InlineData("image")] // Tipo sem barra
  public void Extension_UnsafeMimeSubtype_ReturnsNull(string type)
  {
    // Arrange & Act
    string? result = FileConvert.Extension($"data:{type};base64,JVBERi0xLjMKJcfs");

    // Assert
    Assert.Null(result);
  }

  // Teste para o método Extension(string) no limite de tamanho do tipo.
  [Theory]
  [InlineData(127, true)]
  [InlineData(128, false)]
  public void Extension_LongMimeSubtype_IsLimited(int length, bool accepted)
  {
    // Arrange
    string subtype = new('a', length);

    // Act
    string? result = FileConvert.Extension($"data:image/{subtype};base64,JVBERi0xLjMKJcfs");

    // Assert
    Assert.Equal(accepted ? subtype.ToUpperInvariant() : null, result);
  }

  // Teste para o método Extension(string) com uma string base64 inválida.
  [Fact]
  public void Extension_InvalidBase64String_ReturnsNull()
  {
    // Arrange
    string invalidBase64String = "invalid base64, string";

    // Act
    string? result = FileConvert.Extension(invalidBase64String);

    // Assert
    Assert.Null(result);
  }

  // Teste para o método Extension(string) com uma string vazia.
  [Fact]
  public void Extension_EmptyString_ReturnsNull()
  {
    // Arrange
    string emptyString = "";

    // Act
    string? result = FileConvert.Extension(emptyString);

    // Assert
    Assert.Null(result);
  }

  // Teste para o método Extension(IFormFile) com um IFormFile válido.
  [Fact]
  public void Extension_FromIFormFile_ReturnsExtension()
  {
    // Arrange
    var mockFile = new Mock<IFormFile>();
    var content = "data:application/pdf;base64,JVBERi0xLjMKJcfs";
    var fileName = "test.pdf";
    var ms = new MemoryStream();
    var writer = new StreamWriter(ms);
    writer.Write(content);
    writer.Flush();
    ms.Position = 0;
    mockFile.Setup(_ => _.OpenReadStream()).Returns(ms);
    mockFile.Setup(_ => _.FileName).Returns(fileName);
    mockFile.Setup(_ => _.Length).Returns(ms.Length);

    // Act
    string? result = FileConvert.Extension(mockFile.Object);

    // Assert
    Assert.Equal("PDF", result);
  }

  // Teste para o método Extension(IFormFile) com uma extensão que não pode virar nome de arquivo.
  [Theory]
  [InlineData("foto.png ")] // Espaço no fim
  [InlineData("foto.p ng")] // Espaço no meio
  [InlineData("foto.png\0")] // Caractere nulo
  [InlineData("foto.<script>")] // Marcação
  [InlineData("foto.png%00")] // Caractere codificado
  [InlineData("foto.png;x")] // Ponto e vírgula
  [InlineData(@"foto.\shell")] // Barra invertida, que não é separador de diretório no Linux
  [InlineData("foto.")] // Extensão vazia
  public void Extension_IFormFileWithUnsafeExtension_ReturnsNull(string fileName)
  {
    // Arrange
    var mockFile = new Mock<IFormFile>();
    mockFile.Setup(_ => _.FileName).Returns(fileName);

    // Act
    string? result = FileConvert.Extension(mockFile.Object);

    // Assert
    Assert.Null(result);
  }

  // Teste para o método Extension(IFormFile) com um IFormFile nulo.
  [Fact]
  public void Extension_NullIFormFile_ReturnsNull()
  {
    // Arrange
    IFormFile? nullFile = null;

    // Act
    string? result = FileConvert.Extension(nullFile!);

    // Assert
    Assert.Null(result);
  }

  // Teste para o método Extension(IFormFile) com um IFormFile sem extensão.
  [Fact]
  public void Extension_IFormFileWithoutExtension_ReturnsNull()
  {
    // Arrange
    var mockFile = new Mock<IFormFile>();
    var fileName = "testfile"; // No extension
    mockFile.Setup(_ => _.FileName).Returns(fileName);

    // Act
    string? result = FileConvert.Extension(mockFile.Object);

    // Assert
    Assert.Null(result);
  }
}
