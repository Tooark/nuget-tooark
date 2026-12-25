using System.Buffers.Binary;
using Tooark.Exceptions;
using Tooark.Media.Image;
using Tooark.Media.Image.Enums;
using Tooark.Media.Image.Internal;
using static Tooark.Tests.Media.Image.AmostrasDeImagem;

namespace Tooark.Tests.Media.Image;

/// <summary>
/// Testes da conferência das varreduras do JPEG antes de o ImageMagick ler o arquivo.
/// </summary>
public class ImageJpegScanTests
{
  // Token de cancelamento do teste
  private static CancellationToken Token => TestContext.Current.CancellationToken;

  // Uma variante simples
  private static readonly ImageVariant[] Variantes = [new() { Name = "a", Format = EImageFormat.WebP, MaxWidth = 64 }];

  // Um segmento: marcador, tamanho e conteúdo
  private static byte[] Segmento(byte marcador, params byte[] conteudo)
  {
    byte[] segmento = [0xFF, marcador, 0, 0, .. conteudo];
    BinaryPrimitives.WriteUInt16BigEndian(segmento.AsSpan(2), (ushort)(conteudo.Length + 2));

    return segmento;
  }

  // O intervalo de reinício (DRI)
  private static byte[] Reinicio(int intervalo) => Segmento(0xDD, (byte)(intervalo >> 8), (byte)intervalo);

  // Os marcadores de reinício de uma varredura, entre dados quaisquer
  private static byte[] Marcadores(int quantos) =>
    [0, .. Enumerable.Range(0, quantos).SelectMany(indice => new byte[] { 0xFF, (byte)(0xD0 + (indice % 8)), 0xFF, 0x00 })];

  // Um JPEG progressivo todo preto: uma varredura do DC dos três componentes e as demais do AC do primeiro, na ordem que a
  // libjpeg aceita sem aviso. O lado é 1.024, 2.048 ou 4.096. Os dados são só zeros: na tabela, o código 0 encerra 16.384 blocos
  private static byte[] Progressivo(int lado, int varreduras, int reinicio = 0, byte[]? antesDoFim = null)
  {
    var blocos = lado / 8 * (lado / 8);
    byte[] dimensao = [(byte)(lado >> 8), (byte)lado];

    return
    [
      0xFF, 0xD8,
      .. Segmento(0xDB, [0, .. Enumerable.Repeat((byte)1, 64)]),
      .. Segmento(0xC2, [8, .. dimensao, .. dimensao, 3, 1, 0x11, 0, 2, 0x11, 0, 3, 0x11, 0]),
      .. Segmento(0xC4, [0x00, 1, .. new byte[15], 0x00]),
      .. Segmento(0xC4, [0x10, 1, .. new byte[15], 0xE0]),
      .. reinicio == 0 ? [] : Reinicio(reinicio),
      .. Segmento(0xDA, 3, 1, 0, 2, 0, 3, 0, 0, 0, 0),
      .. new byte[(blocos * 3 / 8) + 1],
      .. Enumerable.Range(0, varreduras - 1).SelectMany(indice => (byte[])
      [
        .. Segmento(0xDA, 1, 1, 0, 1, 63, (byte)(indice % 14 == 0 ? 13 : ((14 - (indice % 14)) << 4) | (13 - (indice % 14)))),
        .. new byte[(blocos / 16_384 * 15 / 8) + 1]
      ]),
      .. antesDoFim ?? [],
      0xFF, 0xD9
    ];
  }

  // Um JPEG de poucos KB com centenas de varreduras segurava um núcleo além do tempo máximo, e nem o cancelamento o soltava:
  // agora é recusado pelos marcadores, no ProbeAsync e no ProcessAsync. O reinício a cada bloco multiplica o custo de
  // cada varredura, e por isso tem um limite próprio
  [Theory]
  [InlineData(512, 0)]
  [InlineData(1_023, 0)]
  [InlineData(40, 1)]
  public async Task ProbeAndProcess_ShouldRejectBeforeDecoding_WhenScansCostTooMuch(int varreduras, int reinicio)
  {
    // Arrange
    var servico = Servico();
    var entrada = Progressivo(4_096, varreduras, reinicio);
    var limite = TimeSpan.FromSeconds(4);

    // Act
    var cabecalho = await Record.ExceptionAsync(
      () => Task.Run(() => servico.ProbeAsync(new MemoryStream(entrada), Token), Token).WaitAsync(limite, Token));
    var processamento = await Record.ExceptionAsync(
      () => Task.Run(() => servico.ProcessAsync(new MemoryStream(entrada), Variantes, Token), Token).WaitAsync(limite, Token));

    // Assert
    Assert.Equal("Media.Image.Invalid", Assert.IsType<UnprocessableEntityException>(processamento).Message);
    Assert.Equal("Media.Image.Invalid", Assert.IsType<UnprocessableEntityException>(cabecalho).Message);
  }

  // O teto fica muito acima do que os codificadores gravam, e uma varredura sem os marcadores de reinício continua aceita
  [Theory]
  [InlineData(1, 0)]
  [InlineData(1, 1)]
  [InlineData(18, 0)]
  [InlineData(64, 0)]
  public async Task ProbeAndProcess_ShouldAcceptJpeg_UpToTheScanLimit(int varreduras, int reinicio)
  {
    // Arrange
    var servico = Servico();
    var entrada = Progressivo(1_024, varreduras, reinicio);

    // Act
    var cabecalho = await servico.ProbeAsync(new MemoryStream(entrada), Token);
    var resultado = await servico.ProcessAsync(new MemoryStream(entrada), Variantes, Token);

    // Assert
    Assert.Equal((1_024, 1_024), (cabecalho.Width, cabecalho.Height));
    Assert.Single(resultado.Variants);
  }

  // Só contam as varreduras da imagem: a miniatura do EXIF é um JPEG dentro de um segmento, os FF repetidos são enchimento, e o
  // que vem depois do fim (a segunda imagem do MPO, ou lixo) a libjpeg nem lê
  [Fact]
  public void IsReasonable_ShouldCountOnlyTheScansOfTheImage()
  {
    // Arrange
    var jpeg = Progressivo(1_024, 64);
    var miniatura = Segmento(0xE1, [.. "Exif\0\0"u8, .. Progressivo(1_024, 64)]);
    byte[] comMiniatura = [.. jpeg[..2], .. miniatura, .. jpeg[2..]];
    byte[] comEnchimento = [.. jpeg[..2], .. Enumerable.Repeat((byte)0xFF, 300), .. jpeg[2..]];
    byte[] comOutraImagem = [.. jpeg, .. jpeg];

    // Act
    var respostas = new[] { jpeg, comMiniatura, comEnchimento, comOutraImagem }.Select(dados => JpegScans.IsReasonable(dados, 1_024, 1_024));

    // Assert
    Assert.All(respostas, Assert.True);
    Assert.False(JpegScans.IsReasonable(Progressivo(1_024, 65), 1_024, 1_024));
  }

  // A varredura aritmética custa à libjpeg por volta de quatro vezes a de Huffman, e conta por três: as 18 que a libjpeg grava
  // em um CMYK progressivo passam
  [Theory]
  [InlineData(18, true)]
  [InlineData(21, true)]
  [InlineData(22, false)]
  [InlineData(64, false)]
  public void IsReasonable_ShouldCountArithmeticScansAsThree(int varreduras, bool esperado)
  {
    // Arrange
    var jpeg = Progressivo(1_024, varreduras);
    jpeg[jpeg.AsSpan().IndexOf((ReadOnlySpan<byte>)[0xFF, 0xC2]) + 1] = 0xCA;

    // Act
    var resposta = JpegScans.IsReasonable(jpeg, 1_024, 1_024);

    // Assert
    Assert.Equal(esperado, resposta);
  }

  // Marcadores sem tamanho no meio dos dados não escondem as varreduras seguintes
  [Theory]
  [InlineData(new byte[] { 0xFF, 0x02, 0xFF, 0xFF })]
  [InlineData(new byte[] { 0xFF, 0x01, 0xFF, 0xFF, 0xFF })]
  [InlineData(new byte[] { 0xFF, 0xD0, 0xFF, 0x00, 0xFF, 0xD8 })]
  public void IsReasonable_ShouldSeeScans_AfterMarkersWithoutLength(byte[] marcadores)
  {
    // Arrange
    byte[] escondidas = [.. Enumerable.Repeat((byte[])[.. marcadores, .. Segmento(0xDA, 1, 1, 0, 1, 63, 13), 0], 64).SelectMany(bytes => bytes)];

    // Act
    var resposta = JpegScans.IsReasonable(Progressivo(1_024, 1, 0, escondidas), 1_024, 1_024);

    // Assert
    Assert.False(resposta);
  }

  // Uma varredura do brilho e uma da cor, em meia resolução, repetidas depois da varredura dos três componentes, com os
  // marcadores de reinício no lugar ou não
  private static byte[] ComReinicios(int pares, int intervalo, int marcadores) =>
  [
    0xFF, 0xD8,
    .. Segmento(0xC2, 8, 16, 0, 16, 0, 3, 1, 0x22, 0, 2, 0x11, 1, 3, 0x11, 1),
    .. Reinicio(intervalo),
    .. Segmento(0xDA, 3, 1, 0, 2, 0, 3, 0, 0, 0, 0), .. Marcadores(marcadores),
    .. Enumerable.Range(0, pares).SelectMany(_ => (byte[])
    [
      .. Segmento(0xDA, 1, 1, 0, 1, 63, 13), .. Marcadores(marcadores),
      .. Segmento(0xDA, 1, 2, 0, 1, 63, 13), .. Marcadores(marcadores)
    ]),
    0xFF, 0xD9
  ];

  // Os reinícios declarados somam as varreduras, cada uma com o número de unidades dela: em 4.096 x 4.096, com um reinício a
  // cada quatro, são 16.383 na dos três componentes e na de cor, e 65.535 na de brilho. O limite, 262.144, deixa passar três
  // pares e recusa o quarto. O marcador presente não abate da conta, porque o que está fora de ordem custa tanto quanto o que
  // falta
  [Theory]
  [InlineData(3, 4, 0, true)]
  [InlineData(4, 4, 0, false)]
  [InlineData(4, 4, 65_535, false)]
  [InlineData(31, 64, 0, true)]
  public void IsReasonable_ShouldLimitTheDeclaredRestarts(int pares, int intervalo, int marcadores, bool esperado)
  {
    // Act
    var resposta = JpegScans.IsReasonable(ComReinicios(pares, intervalo, marcadores), 4_096, 4_096);

    // Assert
    Assert.Equal(esperado, resposta);
  }

  // Uma varredura com um reinício por unidade passa em qualquer tamanho: é o maior número que uma imagem de uma varredura só
  // pode ter
  [Theory]
  [InlineData(1_024)]
  [InlineData(4_096)]
  public void IsReasonable_ShouldAcceptOneRestartPerUnit_InASingleScan(int lado)
  {
    // Act
    var resposta = JpegScans.IsReasonable(Progressivo(lado, 1, 1), (uint)lado, (uint)lado);

    // Assert
    Assert.True(resposta);
  }

  // Dados cortados ou malformados terminam a conferência sem erro
  [Theory]
  [InlineData(new byte[0])]
  [InlineData(new byte[] { 0xFF })]
  [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xDA })]
  [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xDA, 0x00 })]
  [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xC0, 0x00, 0x00, 0xFF, 0xDD, 0x00, 0x04, 0x00, 0x01, 0xFF, 0xDA, 0xFF, 0xFF })]
  public void IsReasonable_ShouldAcceptTruncatedData(byte[] dados)
  {
    // Act
    var resposta = JpegScans.IsReasonable(dados, 16, 16);

    // Assert
    Assert.True(resposta);
  }
}
