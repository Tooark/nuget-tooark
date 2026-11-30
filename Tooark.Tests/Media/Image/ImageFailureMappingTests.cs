using ImageMagick;
using Tooark.Exceptions;
using Tooark.Media.Image.Internal;

namespace Tooark.Tests.Media.Image;

/// <summary>
/// Testes da conversão das falhas do Magick.NET nas exceções do Tooark.
/// </summary>
public class ImageFailureMappingTests
{
  // O limite de recursos (tempo, quadros) e o cache sem recursos (memória, área) saem como 503, na leitura e na variante
  [Fact]
  public void ResourceFailures_ShouldBeServiceUnavailable()
  {
    // Arrange
    MagickException[] falhas = [new MagickResourceLimitErrorException("limite"), new MagickCacheErrorException("cache")];

    foreach (var falha in falhas)
    {
      // Act
      var leitura = ImageProcessor.Unreadable(falha);
      var variante = ImageProcessor.Failed(falha);

      // Assert
      Assert.IsType<ServiceUnavailableException>(leitura);
      Assert.IsType<ServiceUnavailableException>(variante);
      Assert.Equal("Media.Image.ResourceLimitExceeded", leitura.Message);
      Assert.Equal("Media.Image.ResourceLimitExceeded", variante.Message);
      Assert.Same(falha, leitura.InnerException);
      Assert.Same(falha, variante.InnerException);
    }
  }

  // Outra falha da leitura é a imagem ilegível (422), e da variante, a falha do processamento (500)
  [Fact]
  public void OtherFailures_ShouldKeepTheirKeys()
  {
    // Arrange
    var falha = new MagickCorruptImageErrorException("corrompida");

    // Act
    var leitura = ImageProcessor.Unreadable(falha);
    var variante = ImageProcessor.Failed(falha);

    // Assert
    Assert.IsType<UnprocessableEntityException>(leitura);
    Assert.Equal("Media.Image.Invalid", leitura.Message);
    Assert.IsType<InternalServerErrorException>(variante);
    Assert.Equal("Media.Image.ProcessingFailed", variante.Message);
  }
}
