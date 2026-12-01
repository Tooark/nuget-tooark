using Tooark.Media.Video.Internal;

namespace Tooark.Tests.Media.Video;

/// <summary>
/// Testes do plano das versões: lado menor, proporção, dimensões pares, sem ampliar e teto da taxa de bits.
/// </summary>
public class RenditionPlannerTests
{
  // As resoluções padrão
  private static readonly int[] Padrao = [1080, 720, 480, 360];

  // Um vídeo deitado em 16:9 gera a escada inteira, da maior para a menor, com o teto de cada uma
  [Fact]
  public void Plan_ShouldBuildTheLadder_ForLandscape()
  {
    // Act
    var planos = RenditionPlanner.Plan(1920, 1080, 30, Padrao, 60);

    // Assert
    Assert.Equal(
      [("1080p", 1920, 1080, 6221), ("720p", 1280, 720, 2765), ("480p", 854, 480, 1230), ("360p", 640, 360, 692)],
      planos.Select(p => (p.Name, p.Width, p.Height, p.MaxBitrateKbps)));
  }

  // Um vídeo em pé usa a resolução na largura, que é o lado menor
  [Fact]
  public void Plan_ShouldUseTheShortSide_ForPortrait()
  {
    // Act
    var planos = RenditionPlanner.Plan(1080, 1920, 30, Padrao, 60);

    // Assert
    Assert.Equal([(1080, 1920), (720, 1280), (480, 854), (360, 640)], planos.Select(p => (p.Width, p.Height)));
  }

  // Nunca amplia: as resoluções acima do original saem, e sem nenhuma abaixo sai uma no tamanho dele
  [Theory]
  [InlineData(1280, 720, new[] { "720p", "480p", "360p" })]
  [InlineData(640, 360, new[] { "360p" })]
  [InlineData(320, 240, new[] { "240p" })]
  [InlineData(321, 241, new[] { "240p" })]
  public void Plan_ShouldNeverUpscale(int largura, int altura, string[] esperadas)
  {
    // Act
    var planos = RenditionPlanner.Plan(largura, altura, 30, Padrao, 60);

    // Assert
    Assert.Equal(esperadas, planos.Select(p => p.Name));
    Assert.All(planos, p => Assert.True(p.Width <= largura && p.Height <= altura, $"{p.Width}x{p.Height}"));
  }

  // Largura e altura sempre pares, também em proporções quebradas, e sem passar do original no arredondamento
  [Theory]
  [InlineData(1921, 1081)]
  [InlineData(1000, 563)]
  [InlineData(1081, 720)]
  [InlineData(500, 2000)]
  public void Plan_ShouldProduceEvenDimensions(int largura, int altura)
  {
    // Act
    var planos = RenditionPlanner.Plan(largura, altura, null, [720, 480, 240, 144], 60);

    // Assert
    Assert.All(planos, p =>
    {
      Assert.Equal(0, p.Width % 2);
      Assert.Equal(0, p.Height % 2);
      Assert.True(p.Width <= largura && p.Height <= altura, $"{p.Width}x{p.Height}");
    });
  }

  // Resoluções repetidas viram uma só, e a ordem é sempre da maior para a menor
  [Fact]
  public void Plan_ShouldDeduplicateAndSort()
  {
    // Act
    var planos = RenditionPlanner.Plan(1920, 1080, 30, [360, 720, 360, 721], 60);

    // Assert
    Assert.Equal(["722p", "720p", "360p"], planos.Select(p => p.Name));
  }

  // O teto cresce com os quadros acima de 30, limitado a 1,5 vez, e vale 30 quando os quadros não são conhecidos
  [Theory]
  [InlineData(30.0, 6221)]
  [InlineData(60.0, 9332)]
  [InlineData(120.0, 9332)]
  [InlineData(null, 6221)]
  [InlineData(24.0, 4977)]
  public void Plan_ShouldScaleTheBitrateWithTheFrameRate(double? quadros, int esperado)
  {
    // Act
    var plano = RenditionPlanner.Plan(1920, 1080, quadros, [1080], 60)[0];

    // Assert
    Assert.Equal(esperado, plano.MaxBitrateKbps);
  }

  // A câmera lenta de 240 fps entra no teto como os quadros máximos da saída
  [Fact]
  public void Plan_ShouldCapTheFrameRateAtTheOutputMaximum()
  {
    // Act
    var plano = RenditionPlanner.Plan(1920, 1080, 240, [1080], 30)[0];

    // Assert
    Assert.Equal(6221, plano.MaxBitrateKbps);
  }
}
