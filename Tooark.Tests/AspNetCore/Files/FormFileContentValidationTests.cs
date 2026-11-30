using System.Text;
using Microsoft.AspNetCore.Http;
using Moq;
using Tooark.AspNetCore.Files;
using Tooark.Utils.Enums;
using static Tooark.Tests.Utils.FileSignatureTests;

namespace Tooark.Tests.AspNetCore.Files;

public class FormFileContentValidationTests
{
  // Conteúdos mínimos de cada formato, só com a assinatura e alguns bytes a mais
  private static readonly byte[] Png = Hex("89 50 4E 47 0D 0A 1A 0A 00 00 00 0D 49 48 44 52", 64);
  private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\n%âãÏÓ\n1 0 obj\n<<>>\nendobj\n");
  private static readonly byte[] Svg = Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>");
  private static readonly byte[] Html = Encoding.UTF8.GetBytes("<html><script>alert(1)</script></html>");

  // Monta um arquivo de formulário como o ASP.NET Core entrega, sobre um fluxo com busca
  private static FormFile Arquivo(string nome, byte[] conteudo) =>
    new(new MemoryStream(conteudo), 0, conteudo.Length, "arquivo", nome);

  // A imagem passa quando o conteúdo é de uma das imagens e a extensão é a do formato encontrado
  [Fact]
  public void IsImageContent_ShouldCheckTheRealFormat()
  {
    // Act & Assert
    Assert.True(Arquivo("foto.png", Png).IsImageContent());
    Assert.False(Arquivo("foto.jpg", Png).IsImageContent());
    Assert.False(Arquivo("foto.png", Svg).IsImageContent());

    // A versão só com o nome aceita o mesmo SVG disfarçado, e é por isso que a do conteúdo existe
    Assert.True(Arquivo("foto.png", Svg).IsImage());
  }

  // O documento confere o contêiner, e um HTML chamado .txt não é texto puro
  [Fact]
  public void IsDocumentContent_ShouldCheckTheRealFormat()
  {
    // Act & Assert
    Assert.True(Arquivo("contrato.pdf", Pdf).IsDocumentContent());
    Assert.False(Arquivo("notas.txt", Html).IsDocumentContent());
    Assert.False(Arquivo("contrato.pdf", Png).IsDocumentContent());
  }

  // Um vídeo pelo nome, com conteúdo de imagem, é recusado
  [Fact]
  public void IsVideoContent_ShouldRefuseAnotherFormat()
  {
    // Act & Assert
    Assert.False(Arquivo("video.mp4", Png).IsVideoContent());
  }

  // A lista de formatos decide, e a extensão precisa ser a do formato encontrado
  [Fact]
  public void IsCustomContent_ShouldUseThePermittedFormats()
  {
    // Act & Assert
    Assert.True(Arquivo("foto.png", Png).IsCustomContent([EFileFormat.Png, EFileFormat.Pdf]));
    Assert.False(Arquivo("foto.png", Png).IsCustomContent([EFileFormat.Pdf]));
    Assert.False(Arquivo("foto.png", Png).IsCustomContent([]));
    Assert.Throws<ArgumentNullException>(() => Arquivo("foto.png", Png).IsCustomContent(null!));
  }

  // O limite de tamanho continua valendo, e o padrão é de 5MB
  [Fact]
  public void IsImageContent_ShouldApplyTheSizeLimit()
  {
    // Act & Assert
    Assert.True(Arquivo("foto.png", Png).IsImageContent(Png.Length));
    Assert.False(Arquivo("foto.png", Png).IsImageContent(Png.Length - 1));
  }

  // Um arquivo nulo ou vazio resulta em falso, sem abrir o conteúdo
  [Fact]
  public void ContentMethods_ShouldReturnFalse_WhenTheFileIsNullOrEmpty()
  {
    // Arrange
    var vazio = new Mock<IFormFile>(MockBehavior.Strict);
    vazio.Setup(f => f.Length).Returns(0);
    IFormFile? nulo = null;

    // Act & Assert
    Assert.False(nulo.IsImageContent());
    Assert.False(nulo.IsDocumentContent());
    Assert.False(nulo.IsVideoContent());
    Assert.False(nulo.IsCustomContent([EFileFormat.Png]));
    Assert.False(vazio.Object.IsImageContent());
    vazio.Verify(f => f.OpenReadStream(), Times.Never);
  }

  // O fluxo do conteúdo é fechado depois da conferência
  [Fact]
  public void IsImageContent_ShouldCloseTheContentStream()
  {
    // Arrange
    var fluxo = new MemoryStream(Png);
    var arquivo = new Mock<IFormFile>();
    arquivo.Setup(f => f.Length).Returns(Png.Length);
    arquivo.Setup(f => f.FileName).Returns("foto.png");
    arquivo.Setup(f => f.OpenReadStream()).Returns(fluxo);

    // Act
    var resultado = arquivo.Object.IsImageContent();

    // Assert
    Assert.True(resultado);
    Assert.False(fluxo.CanRead);
  }
}
