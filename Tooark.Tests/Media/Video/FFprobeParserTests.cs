using Tooark.Media.Video.Enums;
using Tooark.Media.Video.Internal;

namespace Tooark.Tests.Media.Video;

/// <summary>
/// Testes da leitura da saída do ffprobe, sem o binário.
/// </summary>
public class FFprobeParserTests
{
  // Saída de um vídeo de celular deitado, com áudio
  private const string Deitado = """
    {
      "streams": [
        { "index": 0, "codec_name": "h264", "codec_type": "video", "width": 1920, "height": 1080,
          "r_frame_rate": "30/1", "avg_frame_rate": "30000/1001", "disposition": { "attached_pic": 0 } },
        { "index": 1, "codec_name": "aac", "codec_type": "audio", "sample_rate": "48000" }
      ],
      "format": { "format_name": "mov,mp4,m4a,3gp,3g2,mj2", "duration": "12.345000", "bit_rate": "8123456" }
    }
    """;

  // Lê as dimensões, os codecs, a duração, os quadros e a taxa de bits
  [Fact]
  public void Parse_ShouldReadTheVideo()
  {
    // Act
    var resultado = FFprobeParser.Parse(Deitado, out var dados);

    // Assert
    Assert.Equal(ProbeOutcome.Video, resultado);
    Assert.NotNull(dados);
    Assert.Equal((1920, 1080, 0), (dados.Width, dados.Height, dados.Rotation));
    Assert.Equal((1920, 1080), (dados.DisplayWidth, dados.DisplayHeight));
    Assert.Equal(("h264", "aac"), (dados.VideoCodec, dados.AudioCodec));
    Assert.Equal(TimeSpan.FromSeconds(12.345), dados.Duration);
    Assert.Equal(29.97, dados.FrameRate!.Value, 2);
    Assert.Equal(8_123_456, dados.Bitrate);
  }

  // A transferência PQ ou HLG marca o vídeo como HDR, com as cores do fluxo; sem ela, o vídeo é SDR
  [Theory]
  [InlineData("smpte2084", "bt2020", "bt2020nc", "tv", EVideoDynamicRange.Pq, "bt2020", "bt2020nc", false)]
  [InlineData("arib-std-b67", "bt2020", "bt2020nc", "pc", EVideoDynamicRange.Hlg, "bt2020", "bt2020nc", true)]
  [InlineData("arib-std-b67", null, null, null, EVideoDynamicRange.Hlg, "bt2020", "bt2020nc", false)]
  [InlineData("bt709", "bt709", "bt709", "tv", EVideoDynamicRange.Sdr, "bt709", "bt709", false)]
  [InlineData(null, null, null, null, EVideoDynamicRange.Sdr, "bt709", "bt709", false)]
  [InlineData("smpte2084", "film", "ycgco", "tv", EVideoDynamicRange.Pq, "bt2020", "bt2020nc", false)]
  public void Parse_ShouldReadTheColors(string? transferencia, string? primarias, string? matriz, string? faixa, EVideoDynamicRange esperada, string primariasEsperadas, string matrizEsperada, bool completa)
  {
    // Arrange
    string Campo(string nome, string? valor) => valor is null ? string.Empty : $", \"{nome}\": \"{valor}\"";
    var json = $$"""
      { "streams": [ { "codec_name": "hevc", "codec_type": "video", "width": 1920, "height": 1080{{Campo("color_transfer", transferencia)}}{{Campo("color_primaries", primarias)}}{{Campo("color_space", matriz)}}{{Campo("color_range", faixa)}} } ], "format": {} }
      """;

    // Act
    FFprobeParser.Parse(json, out var dados);

    // Assert
    Assert.Equal(new VideoColor(esperada, primariasEsperadas, matrizEsperada, completa), dados!.Color);
  }

  // A proporção do pixel entra na largura de exibição: um 1440x1080 com pixel 4:3 é exibido como 1920x1080; com a
  // rotação, a largura já alargada vira a altura. Um valor ausente, zerado ou fora do razoável vale pixel quadrado
  [Theory]
  [InlineData("4:3", 0, 1920, 1080)]
  [InlineData("4:3", 90, 1080, 1920)]
  [InlineData("8:9", 0, 1280, 1080)]
  [InlineData("1:1", 0, 1440, 1080)]
  [InlineData("0:1", 0, 1440, 1080)]
  [InlineData("N/A", 0, 1440, 1080)]
  [InlineData("1000:1", 0, 1440, 1080)]
  [InlineData("4:3,scale=1", 0, 1440, 1080)]
  [InlineData(null, 0, 1440, 1080)]
  public void Parse_ShouldApplyThePixelAspectRatio(string? proporcao, int rotacao, int largura, int altura)
  {
    // Arrange
    var sar = proporcao is null ? string.Empty : $", \"sample_aspect_ratio\": \"{proporcao}\"";
    var json = $$"""
      { "streams": [ { "index": 0, "codec_name": "h264", "codec_type": "video", "width": 1440, "height": 1080{{sar}},
          "side_data_list": [ { "rotation": {{rotacao}} } ] } ], "format": {} }
      """;

    // Act
    FFprobeParser.Parse(json, out var dados);

    // Assert
    Assert.Equal((largura, altura), (dados!.DisplayWidth, dados.DisplayHeight));
  }

  // O fluxo que vai para o ffmpeg é o que a análise escolheu, pelo índice: com a capa embutida antes do vídeo, não é
  // o primeiro vídeo do arquivo
  [Fact]
  public void Parse_ShouldKeepTheIndexOfTheChosenVideoStream()
  {
    // Arrange
    const string capaPrimeiro = """
      { "streams": [
          { "index": 0, "codec_name": "h264", "codec_type": "video", "width": 600, "height": 600, "disposition": { "attached_pic": 1 } },
          { "index": 1, "codec_name": "aac", "codec_type": "audio" },
          { "index": 2, "codec_name": "h264", "codec_type": "video", "width": 1920, "height": 1080, "disposition": { "attached_pic": 0 } }
        ], "format": {} }
      """;
    const string semIndice = """
      { "streams": [ { "codec_name": "h264", "codec_type": "video", "width": 1920, "height": 1080 } ], "format": {} }
      """;

    // Act
    FFprobeParser.Parse(capaPrimeiro, out var escolhido);
    FFprobeParser.Parse(semIndice, out var padrao);

    // Assert
    Assert.Equal(("0:2", 1920), (escolhido!.VideoStream, escolhido.Width));
    Assert.Equal("0:v:0", padrao!.VideoStream);
  }

  // A rotação da matriz de exibição troca largura e altura; o iPhone em pé grava -90
  [Theory]
  [InlineData(-90, 270, 1080, 1920)]
  [InlineData(90, 90, 1080, 1920)]
  [InlineData(180, 180, 1920, 1080)]
  [InlineData(-180, 180, 1920, 1080)]
  [InlineData(270, 270, 1080, 1920)]
  [InlineData(0, 0, 1920, 1080)]
  public void Parse_ShouldApplyTheDisplayMatrixRotation(int informada, int normalizada, int largura, int altura)
  {
    // Arrange
    var json = $$"""
      { "streams": [ { "codec_name": "hevc", "codec_type": "video", "width": 1920, "height": 1080,
        "side_data_list": [ { "side_data_type": "Display Matrix", "rotation": {{informada}} } ] } ],
        "format": { "duration": "3.0" } }
      """;

    // Act
    FFprobeParser.Parse(json, out var dados);

    // Assert
    Assert.Equal(normalizada, dados!.Rotation);
    Assert.Equal((largura, altura), (dados.DisplayWidth, dados.DisplayHeight));
    Assert.Null(dados.AudioCodec);
  }

  // As versões antigas do ffprobe informam a rotação na tag rotate
  [Fact]
  public void Parse_ShouldReadTheLegacyRotateTag()
  {
    // Arrange
    const string Json = """{ "streams": [ { "codec_name": "h264", "codec_type": "video", "width": 1280, "height": 720, "tags": { "rotate": "90" } } ], "format": {} }""";

    // Act
    FFprobeParser.Parse(Json, out var dados);

    // Assert
    Assert.Equal(90, dados!.Rotation);
    Assert.Equal((720, 1280), (dados.DisplayWidth, dados.DisplayHeight));
    Assert.Null(dados.Duration);
  }

  // A capa embutida de um áudio não é vídeo; sem vídeo, o resultado diz isso, e não "ilegível"
  [Fact]
  public void Parse_ShouldIgnoreAttachedPictures()
  {
    // Arrange
    const string Json = """
      { "streams": [
        { "codec_name": "aac", "codec_type": "audio" },
        { "codec_name": "mjpeg", "codec_type": "video", "width": 600, "height": 600, "disposition": { "attached_pic": 1 } }
      ], "format": { "duration": "180.0" } }
      """;

    // Act
    var resultado = FFprobeParser.Parse(Json, out var dados);

    // Assert
    Assert.Equal(ProbeOutcome.NoVideo, resultado);
    Assert.Null(dados);
  }

  // Duração "N/A", quadros "0/0" e taxa ausente ficam nulos
  [Fact]
  public void Parse_ShouldLeaveUnknownValuesNull()
  {
    // Arrange
    const string Json = """
      { "streams": [ { "codec_name": "vp9", "codec_type": "video", "width": "640", "height": "360", "r_frame_rate": "0/0", "avg_frame_rate": "0/0" } ],
        "format": { "duration": "N/A" } }
      """;

    // Act
    var resultado = FFprobeParser.Parse(Json, out var dados);

    // Assert
    Assert.Equal(ProbeOutcome.Video, resultado);
    Assert.Equal((640, 360), (dados!.Width, dados.Height));
    Assert.Null(dados.Duration);
    Assert.Null(dados.FrameRate);
    Assert.Null(dados.Bitrate);
  }

  // Saída que não é JSON, sem a lista de fluxos, ou com um vídeo sem dimensões é ilegível
  [Theory]
  [InlineData("")]
  [InlineData("não é json")]
  [InlineData("[]")]
  [InlineData("{ \"format\": {} }")]
  [InlineData("{ \"streams\": [ { \"codec_type\": \"video\", \"codec_name\": \"h264\", \"width\": 0, \"height\": 0 } ] }")]
  public void Parse_ShouldRejectUnreadableOutput(string json)
  {
    // Act
    var resultado = FFprobeParser.Parse(json, out var dados);

    // Assert
    Assert.Equal(ProbeOutcome.Unreadable, resultado);
    Assert.Null(dados);
  }

  // A rotação vai para o múltiplo de 90 mais próximo
  [Theory]
  [InlineData(89.6, 90)]
  [InlineData(-89.6, 270)]
  [InlineData(450, 90)]
  [InlineData(-720, 0)]
  public void NormalizeRotation_ShouldRoundToQuarterTurns(double graus, int esperado)
  {
    Assert.Equal(esperado, FFprobeParser.NormalizeRotation(graus));
  }
}
