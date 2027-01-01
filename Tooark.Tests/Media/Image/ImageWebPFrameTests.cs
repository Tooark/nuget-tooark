using System.Buffers.Binary;
using Tooark.Exceptions;
using Tooark.Media.Image;
using Tooark.Media.Image.Enums;
using Tooark.Media.Image.Internal;
using static Tooark.Tests.Media.Image.AmostrasDeImagem;

namespace Tooark.Tests.Media.Image;

/// <summary>
/// Testes da contagem dos quadros do WebP antes de o ImageMagick ler o arquivo.
/// </summary>
public class ImageWebPFrameTests
{
  // Token de cancelamento do teste
  private static CancellationToken Token => TestContext.Current.CancellationToken;

  // Uma variante simples
  private static readonly ImageVariant[] Variantes = [new() { Name = "a", Format = EImageFormat.Png }];

  // Repete o último quadro de um WebP pequeno até o número pedido: codificar milhares de quadros levaria minutos
  private static byte[] ComQuadros(int quadros)
  {
    var webp = WebPAnimado(3);
    var ultimo = webp[webp.AsSpan().LastIndexOf("ANMF"u8)..];
    byte[] longo = [.. webp, .. Enumerable.Repeat(ultimo, quadros - 3).SelectMany(bytes => bytes)];

    BinaryPrimitives.WriteInt32LittleEndian(longo.AsSpan(4), longo.Length - 8);

    return longo;
  }

  // Troca o tamanho de cada bloco de quadro pelo resto do arquivo: a libwebp não o confere e lê todos os quadros
  private static byte[] ComTamanhoFalso(byte[] webp)
  {
    for (var posicao = webp.AsSpan().IndexOf("ANMF"u8); posicao >= 0;)
    {
      BinaryPrimitives.WriteInt32LittleEndian(webp.AsSpan(posicao + 4), webp.Length - posicao - 8);

      var proximo = webp.AsSpan(posicao + 4).IndexOf("ANMF"u8);
      posicao = proximo < 0 ? -1 : posicao + 4 + proximo;
    }

    return webp;
  }

  // Um WebP de cerca de 1 MB com 20 mil quadros ocupava 900 MB por 9 segundos já na leitura do cabeçalho: agora é recusado pela
  // contagem do contêiner, no ProbeAsync e no ProcessAsync
  [Theory]
  [InlineData(false, false, "Media.Image.Invalid")]
  [InlineData(true, false, "Media.Image.AnimatedNotAllowed")]
  [InlineData(false, true, "Media.Image.Invalid")]
  [InlineData(true, true, "Media.Image.AnimatedNotAllowed")]
  public async Task ProbeAndProcess_ShouldRejectBeforeDecoding_WhenWebPHasThousandsOfFrames(bool recusaAnimada, bool tamanhoFalso, string chave)
  {
    // Arrange
    var servico = Servico(options => options.RejectAnimated = recusaAnimada);
    var entrada = tamanhoFalso ? ComTamanhoFalso(ComQuadros(20_000)) : ComQuadros(20_000);
    var limite = TimeSpan.FromSeconds(4);

    // Act
    var cabecalho = await Assert.ThrowsAsync<UnprocessableEntityException>(
      () => Task.Run(() => servico.ProbeAsync(new MemoryStream(entrada), Token), Token).WaitAsync(limite, Token));
    var processamento = await Assert.ThrowsAsync<UnprocessableEntityException>(
      () => Task.Run(() => servico.ProcessAsync(new MemoryStream(entrada), Variantes, Token), Token).WaitAsync(limite, Token));

    // Assert
    Assert.Equal((chave, chave), (cabecalho.Message, processamento.Message));
  }

  // O limite é o que o ImageMagick já não decodificava: 999 quadros passam, 1000 não
  [Fact]
  public async Task ProbeAndProcess_ShouldAcceptWebP_UpToTheListLimit()
  {
    // Arrange
    var servico = Servico();
    var aceito = ComQuadros(999);
    var recusado = ComQuadros(1_000);

    // Act
    var info = await servico.ProbeAsync(new MemoryStream(aceito), Token);
    var resultado = await servico.ProcessAsync(new MemoryStream(aceito), Variantes, Token);
    var excecao = await Assert.ThrowsAsync<UnprocessableEntityException>(() => servico.ProbeAsync(new MemoryStream(recusado), Token));

    // Assert
    Assert.True(info.Animated);
    Assert.True(resultado.SourceAnimated);
    Assert.Equal("Media.Image.Invalid", excecao.Message);
  }

  // Um tamanho de quadro falso não esconde a animação nem os pixels dos quadros seguintes
  [Fact]
  public async Task ProbeAsync_ShouldCountEveryFrame_WhenFrameSizeIsForged()
  {
    // Arrange
    var entrada = ComTamanhoFalso(WebPAnimado(3));

    // Act
    var info = await Servico().ProbeAsync(new MemoryStream(entrada), Token);
    var pixels = await Assert.ThrowsAsync<UnprocessableEntityException>(
      () => Servico(options => options.MaxPixels = 500).ProbeAsync(new MemoryStream(entrada), Token));

    // Assert
    Assert.True(info.Animated);
    Assert.Equal(3, ImageProcessor.WebPFrameCount(entrada));
    Assert.Equal("Media.Image.PixelsExceeded;768;500", pixels.Message);
  }
}
