using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using ImageMagick;
using Tooark.Media.Image;
using Tooark.Media.Image.Enums;
using Tooark.Utils.Enums;
using static Tooark.Tests.Media.Image.AmostrasDeImagem;

namespace Tooark.Tests.Media.Image;

/// <summary>
/// Testes da leitura de PNG com blocos de texto: os que descomprimem para megabytes não se acumulam na memória nativa.
/// </summary>
public class ImagePngTextChunkTests
{
  // Token de cancelamento do teste
  private static CancellationToken Token => TestContext.Current.CancellationToken;

  // Põe os blocos em um PNG, logo depois do cabeçalho
  private static byte[] ComBlocos(byte[] png, IEnumerable<byte[]> blocos)
  {
    const int fimDoCabecalho = 8 + 25;

    return [.. png[..fimDoCabecalho], .. blocos.SelectMany(bloco => bloco), .. png[fimDoCabecalho..]];
  }

  // Monta um bloco do PNG, com o tamanho e o CRC
  private static byte[] Bloco(string tipo, byte[] dados)
  {
    var bloco = new byte[dados.Length + 12];
    BinaryPrimitives.WriteInt32BigEndian(bloco, dados.Length);
    Encoding.ASCII.GetBytes(tipo, bloco.AsSpan(4));
    dados.CopyTo(bloco, 8);

    var crc = uint.MaxValue;

    foreach (var valor in bloco.AsSpan(4, dados.Length + 4))
    {
      crc ^= valor;

      for (var bit = 0; bit < 8; bit++)
      {
        crc = (crc & 1) == 0 ? crc >> 1 : (crc >> 1) ^ 0xEDB88320;
      }
    }

    BinaryPrimitives.WriteUInt32BigEndian(bloco.AsSpan(dados.Length + 8), ~crc);

    return bloco;
  }

  // Monta um texto comprimido que descomprime para o tamanho informado
  private static byte[] TextoComprimido(string chave, int tamanho)
  {
    using var destino = new MemoryStream();

    using (var compressor = new ZLibStream(destino, CompressionLevel.Optimal, leaveOpen: true))
    {
      compressor.Write(new byte[tamanho].AsSpan());
    }

    return Bloco("zTXt", [.. Encoding.ASCII.GetBytes(chave), 0, 0, .. destino.ToArray()]);
  }

  // Um PNG de 1 MB com 150 blocos de 7 MB ocupava mais de 2 GB e perto de 25 segundos; o limite de memória das opções
  // não alcança essa memória. Os blocos depois do limite são ignorados, sem descomprimir: a leitura sai em menos de 1 s
  [Fact]
  public async Task ProbeAndProcess_ShouldIgnoreExcessTextChunks_WhenTheyInflateToMegabytes()
  {
    // Arrange
    var texto = TextoComprimido("Comment", 7 * 1024 * 1024);
    var entrada = ComBlocos(Gerar(80, 60, MagickFormat.Png), Enumerable.Repeat(texto, 150));
    var servico = Servico();

    // Act
    var (info, resultado) = await Task.Run(
      async () => (
        await servico.ProbeAsync(new MemoryStream(entrada), Token),
        await servico.ProcessAsync(new MemoryStream(entrada), [new ImageVariant { Name = "a", Format = EImageFormat.Png }], Token)),
      Token).WaitAsync(TimeSpan.FromSeconds(8), Token);

    // Assert
    Assert.Equal((EFileFormat.Png, 80, 60), (info.Format, info.Width, info.Height));

    using var saida = Ler(resultado.Variants[0].Content, MagickFormat.Png);
    Assert.True(Cor(saida, 4, 4).R > 200);
  }

  // O perfil de cor e a orientação valem mesmo em um PNG com mais textos do que o limite
  [Fact]
  public async Task ProcessAsync_ShouldKeepProfileAndOrientation_WhenPngHasManyTexts()
  {
    // Arrange: 40 textos comuns, o perfil Adobe RGB e a orientação 6, que gira a imagem
    var png = Gerar(80, 60, MagickFormat.Png, imagem => imagem.SetProfile(ColorProfiles.AdobeRGB1998), [0, 255, 0, 255]);
    byte[] exif = [0x49, 0x49, 0x2A, 0, 8, 0, 0, 0, 1, 0, 0x12, 0x01, 3, 0, 1, 0, 0, 0, 6, 0, 0, 0, 0, 0, 0, 0];
    var textos = Enumerable.Range(0, 40).Select(i => Bloco("tEXt", Encoding.ASCII.GetBytes($"Campo{i}\0valor {i}")));
    var semTextos = ComBlocos(png, [Bloco("eXIf", exif)]);
    var comTextos = ComBlocos(png, [.. textos, Bloco("eXIf", exif)]);

    // Act
    var esperado = await Servico().ProcessAsync(new MemoryStream(semTextos), [new ImageVariant { Name = "a", Format = EImageFormat.Png }], Token);
    var resultado = await Servico().ProcessAsync(new MemoryStream(comTextos), [new ImageVariant { Name = "a", Format = EImageFormat.Png }], Token);

    // Assert
    using var saidaEsperada = Ler(esperado.Variants[0].Content, MagickFormat.Png);
    using var saida = Ler(resultado.Variants[0].Content, MagickFormat.Png);

    Assert.Equal((60u, 80u), (saida.Width, saida.Height));
    Assert.Equal(Cor(saidaEsperada, 30, 4), Cor(saida, 30, 4));
  }
}
