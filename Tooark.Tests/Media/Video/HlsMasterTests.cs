using System.Buffers.Binary;
using System.Text;
using Tooark.Media.Video.Enums;
using Tooark.Media.Video.Internal;

namespace Tooark.Tests.Media.Video;

/// <summary>
/// Testes do complemento da playlist principal do HLS e do codec do HEVC, sem os binários.
/// </summary>
public sealed class HlsMasterTests : IDisposable
{
  // Pasta temporária do teste
  private readonly string _pasta = FFmpegDeTeste.Pasta();

  public void Dispose() => FFmpegDeTeste.Apagar(_pasta);

  // Configuração do HEVC (hvcC) a partir do byte depois do tipo: versão, perfil, compatibilidade, restrições e nível
  private static byte[] Configuracao(byte perfil, uint compatibilidade, byte[] restricoes, byte nivel)
  {
    var dados = new byte[23];
    dados[0] = 1;
    dados[1] = perfil;
    BinaryPrimitives.WriteUInt32BigEndian(dados.AsSpan(2, 4), compatibilidade);
    restricoes.CopyTo(dados, 6);
    dados[12] = nivel;

    return dados;
  }

  // Uma caixa MP4 com o tamanho de 32 bits
  private static byte[] Caixa(string tipo, byte[] conteudo)
  {
    var caixa = new byte[8 + conteudo.Length];
    BinaryPrimitives.WriteUInt32BigEndian(caixa, (uint)caixa.Length);
    Encoding.ASCII.GetBytes(tipo).CopyTo(caixa, 4);
    conteudo.CopyTo(caixa, 8);

    return caixa;
  }

  // Uma caixa MP4 com o tamanho de 64 bits (largesize)
  private static byte[] CaixaGrande(string tipo, byte[] conteudo)
  {
    var caixa = new byte[16 + conteudo.Length];
    BinaryPrimitives.WriteUInt32BigEndian(caixa, 1);
    Encoding.ASCII.GetBytes(tipo).CopyTo(caixa, 4);
    BinaryPrimitives.WriteUInt64BigEndian(caixa.AsSpan(8), (ulong)caixa.Length);
    conteudo.CopyTo(caixa, 16);

    return caixa;
  }

  // O codec segue o anexo E da ISO/IEC 14496-15: perfil, compatibilidade invertida, tier, nível e restrições
  [Theory]
  [InlineData(0x02, 0x20000000u, new byte[] { 0x90, 0, 0, 0, 0, 0 }, 123, "hvc1.2.4.L123.90")]
  [InlineData(0x22, 0x20000000u, new byte[] { 0x90, 0, 0, 0, 0, 0 }, 120, "hvc1.2.4.H120.90")]
  [InlineData(0x01, 0x60000000u, new byte[] { 0xB0, 0, 0, 0, 0, 0 }, 93, "hvc1.1.6.L93.B0")]
  [InlineData(0x42, 0x20000000u, new byte[] { 0x90, 0x08, 0, 0, 0, 0 }, 150, "hvc1.A2.4.L150.90.08")]
  [InlineData(0x02, 0x20000000u, new byte[] { 0, 0, 0, 0, 0, 0 }, 90, "hvc1.2.4.L90")]
  public void HevcCodec_ShouldFollowTheStandard(byte perfil, uint compatibilidade, byte[] restricoes, byte nivel, string esperado)
  {
    Assert.Equal(esperado, HlsMaster.HevcCodec(Configuracao(perfil, compatibilidade, restricoes, nivel)));
  }

  // Uma configuração curta demais não vira codec
  [Fact]
  public void HevcCodec_ShouldRejectAShortConfiguration()
  {
    Assert.Throws<InvalidDataException>(() => HlsMaster.HevcCodec(new byte[12]));
  }

  // O codec sai da moov do MP4, mesmo depois do mdat e de uma caixa com tamanho de 64 bits, com o áudio quando há
  [Fact]
  public void HevcCodecs_ShouldReadTheMovieBox()
  {
    // Arrange: o "hvcC" dentro do mdat não pode ser lido, só o da moov
    var falso = Configuracao(0x22, 0x20000000u, [0x90, 0, 0, 0, 0, 0], 150);
    var verdadeiro = Configuracao(0x02, 0x20000000u, [0x90, 0, 0, 0, 0, 0], 123);
    var mp4 = Path.Combine(_pasta, "1080p-hdr.mp4");
    File.WriteAllBytes(mp4,
    [
      .. Caixa("ftyp", "isom"u8.ToArray()),
      .. CaixaGrande("mdat", [.. "hvcC"u8, .. falso]),
      .. Caixa("moov", Caixa("trak", [.. "....stsd"u8, .. Caixa("hvcC", verdadeiro)])),
    ]);

    // Act & Assert
    Assert.Equal("hvc1.2.4.L123.90,mp4a.40.2", HlsMaster.HevcCodecs(mp4, hasAudio: true));
    Assert.Equal("hvc1.2.4.L123.90", HlsMaster.HevcCodecs(mp4, hasAudio: false));
  }

  // Um MP4 sem a configuração do HEVC, ou cortado, falha
  [Fact]
  public void HevcCodecs_ShouldFail_WithoutTheConfiguration()
  {
    // Arrange
    var semHevc = Path.Combine(_pasta, "720p.mp4");
    var cortado = Path.Combine(_pasta, "cortado.mp4");
    File.WriteAllBytes(semHevc, [.. Caixa("ftyp", "isom"u8.ToArray()), .. Caixa("moov", Caixa("avcC", new byte[16]))]);
    File.WriteAllBytes(cortado, [.. Caixa("ftyp", "isom"u8.ToArray()), 0, 0, 0x10, 0, .. "moov"u8]);

    // Act & Assert
    Assert.Throws<InvalidDataException>(() => HlsMaster.HevcCodecs(semHevc, hasAudio: true));
    Assert.Throws<InvalidDataException>(() => HlsMaster.HevcCodecs(cortado, hasAudio: true));
  }

  // Cada versão recebe o VIDEO-RANGE, e as em HEVC, o CODECS no lugar do que o FFmpeg escreveu; o resto fica igual
  [Fact]
  public void Annotate_ShouldAddTheRangeAndTheHevcCodecs()
  {
    // Arrange: a playlist como o FFmpeg escreve, sem CODECS nas versões em HEVC
    const string playlist = """
      #EXTM3U
      #EXT-X-VERSION:7
      #EXT-X-STREAM-INF:BANDWIDTH=496288,AVERAGE-BANDWIDTH=472672,RESOLUTION=640x360,CODECS="avc1.64001e,mp4a.40.2"
      360p/index.m3u8

      #EXT-X-STREAM-INF:BANDWIDTH=222560,AVERAGE-BANDWIDTH=217072,RESOLUTION=640x360
      360p-hdr/index.m3u8

      #EXT-X-STREAM-INF:BANDWIDTH=100,RESOLUTION=320x180,CODECS="hvc1.2.4.L63.B01,mp4a.40.2"
      180p-hdr/index.m3u8

      #EXT-X-STREAM-INF:BANDWIDTH=1,RESOLUTION=2x2
      outra/index.m3u8

      """;
    var faixas = new Dictionary<string, EVideoDynamicRange>
    {
      ["360p"] = EVideoDynamicRange.Sdr,
      ["360p-hdr"] = EVideoDynamicRange.Pq,
      ["180p-hdr"] = EVideoDynamicRange.Hlg,
    };
    var codecs = new Dictionary<string, string>
    {
      ["360p-hdr"] = "hvc1.2.4.L90.90,mp4a.40.2",
      ["180p-hdr"] = "hvc1.2.4.L63.90,mp4a.40.2",
    };

    // Act
    var linhas = HlsMaster.Annotate(playlist, faixas, codecs).Split('\n');

    // Assert
    Assert.Equal("#EXT-X-STREAM-INF:BANDWIDTH=496288,AVERAGE-BANDWIDTH=472672,RESOLUTION=640x360,CODECS=\"avc1.64001e,mp4a.40.2\",VIDEO-RANGE=SDR", linhas[2]);
    Assert.Equal("#EXT-X-STREAM-INF:BANDWIDTH=222560,AVERAGE-BANDWIDTH=217072,RESOLUTION=640x360,CODECS=\"hvc1.2.4.L90.90,mp4a.40.2\",VIDEO-RANGE=PQ", linhas[5]);
    Assert.Equal("#EXT-X-STREAM-INF:BANDWIDTH=100,RESOLUTION=320x180,CODECS=\"hvc1.2.4.L63.90,mp4a.40.2\",VIDEO-RANGE=HLG", linhas[8]);
    Assert.Equal("#EXT-X-STREAM-INF:BANDWIDTH=1,RESOLUTION=2x2", linhas[11]);
    Assert.Equal("360p-hdr/index.m3u8", linhas[6]);
  }

  // A quebra de linha do Windows fica onde estava
  [Fact]
  public void Annotate_ShouldKeepTheLineEndings()
  {
    // Act
    var resultado = HlsMaster.Annotate(
      "#EXTM3U\r\n#EXT-X-STREAM-INF:BANDWIDTH=1\r\n360p/index.m3u8\r\n",
      new Dictionary<string, EVideoDynamicRange> { ["360p"] = EVideoDynamicRange.Sdr },
      new Dictionary<string, string>());

    // Assert
    Assert.Equal("#EXTM3U\r\n#EXT-X-STREAM-INF:BANDWIDTH=1,VIDEO-RANGE=SDR\r\n360p/index.m3u8\r\n", resultado);
  }
}
