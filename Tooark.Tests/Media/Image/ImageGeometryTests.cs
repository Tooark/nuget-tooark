using Tooark.Media.Image.Internal;

namespace Tooark.Tests.Media.Image;

/// <summary>
/// Testes do cálculo do tamanho das variantes e da contagem dos quadros do WebP, sem o ImageMagick.
/// </summary>
public class ImageGeometryTests
{
  // Inside: a imagem inteira dentro da caixa, pelo lado que mais limita, sem ampliar
  [Theory]
  [InlineData(4000, 3000, 800, 800, 800, 600)]
  [InlineData(3000, 4000, 800, 800, 600, 800)]
  [InlineData(4000, 3000, null, 600, 800, 600)]
  [InlineData(4000, 3000, 1000, null, 1000, 750)]
  [InlineData(4000, 3000, null, null, 4000, 3000)]
  [InlineData(300, 200, 800, 800, 300, 200)]
  [InlineData(800, 600, 800, 600, 800, 600)]
  [InlineData(1, 1000, 10, 10, 1, 10)]
  [InlineData(1001, 1000, 100, 100, 100, 100)]
  public void Inside_ShouldFitTheWholeImage(int largura, int altura, int? maxLargura, int? maxAltura, int esperadaLargura, int esperadaAltura)
  {
    // Act
    var plano = ImageGeometry.Inside(largura, altura, maxLargura, maxAltura);

    // Assert
    Assert.Equal((esperadaLargura, esperadaAltura), (plano.Width, plano.Height));
    Assert.False(plano.Crops);
    Assert.Equal(largura != esperadaLargura || altura != esperadaAltura, plano.Resizes(largura, altura));
  }

  // Cover: redimensiona até cobrir a caixa e corta o excesso, centralizado
  [Theory]
  [InlineData(4000, 3000, 400, 400, 533, 400, 66, 0)]
  [InlineData(3000, 4000, 400, 400, 400, 533, 0, 66)]
  [InlineData(1920, 1080, 1280, 720, 1280, 720, 0, 0)]
  [InlineData(400, 400, 400, 400, 400, 400, 0, 0)]
  public void Cover_ShouldResizeAndCropToTheBox(int largura, int altura, int caixaLargura, int caixaAltura, int redimLargura, int redimAltura, int x, int y)
  {
    // Act
    var plano = ImageGeometry.Cover(largura, altura, caixaLargura, caixaAltura);

    // Assert
    Assert.Equal((redimLargura, redimAltura), (plano.ResizeWidth, plano.ResizeHeight));
    Assert.Equal((x, y), (plano.CropX, plano.CropY));
    Assert.Equal((caixaLargura, caixaAltura), (plano.Width, plano.Height));
  }

  // Cover sem ampliar: quando cobrir exigiria ampliar, só corta na proporção da caixa, no tamanho original
  [Theory]
  [InlineData(300, 200, 400, 400, 200, 200, 50, 0)]
  [InlineData(300, 1000, 400, 400, 300, 300, 0, 350)]
  [InlineData(500, 300, 400, 400, 300, 300, 100, 0)]
  [InlineData(100, 100, 400, 200, 100, 50, 0, 25)]
  public void Cover_ShouldOnlyCrop_WhenCoveringWouldUpscale(int largura, int altura, int caixaLargura, int caixaAltura, int corteLargura, int corteAltura, int x, int y)
  {
    // Act
    var plano = ImageGeometry.Cover(largura, altura, caixaLargura, caixaAltura);

    // Assert
    Assert.False(plano.Resizes(largura, altura));
    Assert.Equal((x, y, corteLargura, corteAltura), (plano.CropX, plano.CropY, plano.Width, plano.Height));
  }

  // A contagem dos quadros do WebP pelo contêiner: sem ANMF é um quadro só, e um tamanho de bloco falso encerra a
  // contagem sem estourar
  [Theory]
  [InlineData("52494646000000005745425056503820", 1)]
  [InlineData("5249464600000000574542505650385800000000414E4D4600000000414E4D460000000000", 2)]
  [InlineData("5249464600000000574542505650385800000000414E4D46FFFFFFFF414E4D4600000000", 1)]
  [InlineData("52494646", 1)]
  public void WebPFrameCount_ShouldCountAnimationFrames(string hex, int esperado)
  {
    Assert.Equal(esperado, Tooark.Media.Image.Internal.ImageProcessor.WebPFrameCount(Convert.FromHexString(hex)));
  }
}
