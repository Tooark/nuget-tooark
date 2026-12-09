using System.Text;
using ImageMagick;
using Tooark.Exceptions;
using Tooark.Media.Image;
using Tooark.Media.Image.Enums;
using Tooark.Utils;
using Tooark.Utils.Enums;
using static Tooark.Tests.Media.Image.AmostrasDeImagem;

namespace Tooark.Tests.Media.Image;

/// <summary>
/// Testes do processamento de imagens: conferências antes de decodificar, normalização e variantes.
/// </summary>
public class ImageProcessorTests
{
  // Token de cancelamento do teste
  private static CancellationToken Token => TestContext.Current.CancellationToken;

  // Abre o conteúdo como um fluxo
  private static MemoryStream Fluxo(byte[] conteudo) => new(conteudo);

  // Uma variante simples, com o formato e o tamanho pedidos
  private static ImageVariant Variante(string nome, EImageFormat formato = EImageFormat.WebP, int? largura = null, int? altura = null, EImageFit encaixe = EImageFit.Inside, int? qualidade = null) =>
    new() { Name = nome, Format = formato, MaxWidth = largura, MaxHeight = altura, Fit = encaixe, Quality = qualidade };

  // Cada formato de saída sai com o conteúdo, o tipo, a extensão e as dimensões certas
  [Theory]
  [InlineData(EImageFormat.WebP, EFileFormat.WebP, "image/webp", ".webp")]
  [InlineData(EImageFormat.Avif, EFileFormat.Avif, "image/avif", ".avif")]
  [InlineData(EImageFormat.Jpeg, EFileFormat.Jpeg, "image/jpeg", ".jpg")]
  [InlineData(EImageFormat.Png, EFileFormat.Png, "image/png", ".png")]
  public async Task ProcessAsync_ShouldEncodeEveryOutputFormat(EImageFormat formato, EFileFormat assinatura, string mime, string extensao)
  {
    // Arrange
    var servico = Servico();
    var entrada = Gerar(80, 60, MagickFormat.Png);

    // Act
    var resultado = await servico.ProcessAsync(Fluxo(entrada), [Variante("media", formato, 40)], Token);

    // Assert
    var variante = Assert.Single(resultado.Variants);
    Assert.Equal("media", variante.Name);
    Assert.Equal(formato, variante.Format);
    Assert.Equal(mime, variante.MimeType);
    Assert.Equal(extensao, variante.Extension);
    Assert.Equal((40, 30), (variante.Width, variante.Height));
    Assert.Equal(variante.Content.Length, variante.Length);
    Assert.Equal(assinatura, FileSignature.Detect(variante.Content.Span));
    Assert.Equal(EFileFormat.Png, resultado.SourceFormat);
    Assert.Equal((80, 60), (resultado.SourceWidth, resultado.SourceHeight));
    Assert.False(resultado.SourceAnimated);
  }

  // As variantes saem na ordem do pedido, do mesmo conteúdo, e o fluxo de leitura abre o conteúdo sem cópia
  [Fact]
  public async Task ProcessAsync_ShouldReturnVariantsInRequestOrder()
  {
    // Arrange
    var servico = Servico();
    var entrada = Gerar(400, 300, MagickFormat.Jpeg);

    // Act
    var resultado = await servico.ProcessAsync(
      Fluxo(entrada),
      [Variante("thumb", largura: 100, altura: 100, encaixe: EImageFit.Cover), Variante("large", EImageFormat.Jpeg, 200), Variante("original")],
      Token);

    // Assert
    Assert.Equal(["thumb", "large", "original"], resultado.Variants.Select(v => v.Name));
    Assert.Equal((100, 100), (resultado.Variants[0].Width, resultado.Variants[0].Height));
    Assert.Equal((200, 150), (resultado.Variants[1].Width, resultado.Variants[1].Height));
    Assert.Equal((400, 300), (resultado.Variants[2].Width, resultado.Variants[2].Height));

    using var fluxo = resultado.Variants[1].OpenRead();
    Assert.False(fluxo.CanWrite);
    Assert.Equal(resultado.Variants[1].Length, fluxo.Length);
  }

  // Uma imagem menor que a caixa nunca é ampliada, nos dois modos
  [Fact]
  public async Task ProcessAsync_ShouldNeverUpscale()
  {
    // Arrange
    var servico = Servico();

    // Act
    var resultado = await servico.ProcessAsync(
      Fluxo(Gerar(60, 40, MagickFormat.Png)),
      [Variante("inside", largura: 800, altura: 800), Variante("cover", largura: 400, altura: 400, encaixe: EImageFit.Cover)],
      Token);

    // Assert: o cover corta só na proporção da caixa, no tamanho original
    Assert.Equal((60, 40), (resultado.Variants[0].Width, resultado.Variants[0].Height));
    Assert.Equal((40, 40), (resultado.Variants[1].Width, resultado.Variants[1].Height));
  }

  // A foto de celular guardada deitada sai de pé, e o EXIF com o GPS e o modelo sai das variantes
  [Fact]
  public async Task ProcessAsync_ShouldApplyOrientationAndStripMetadata()
  {
    // Arrange
    var servico = Servico();
    var entrada = JpegDeCelular(80, 40);

    using (var original = Ler(entrada, MagickFormat.Jpeg))
    {
      // A amostra precisa mesmo trazer o GPS e a orientação, ou o teste não prova nada
      Assert.NotNull(original.GetExifProfile()?.GetValue(ExifTag.GPSLatitude));
      Assert.Equal(Orientation.RightTop, original.Orientation);
    }

    // Act
    var resultado = await servico.ProcessAsync(Fluxo(entrada), [Variante("foto", EImageFormat.Jpeg)], Token);

    // Assert
    Assert.Equal((40, 80), (resultado.SourceWidth, resultado.SourceHeight));

    using var saida = Ler(resultado.Variants[0].Content, MagickFormat.Jpeg);
    Assert.Equal((40u, 80u), (saida.Width, saida.Height));
    Assert.Null(saida.GetExifProfile());
    Assert.Null(saida.GetColorProfile());

    // Girada no sentido horário, a metade esquerda (vermelha) vai para cima
    Assert.True(Cor(saida, 20, 5).R > 200);
    Assert.True(Cor(saida, 20, 75).B > 200);
  }

  // Com StripMetadata desligado, o EXIF segue, com a orientação trocada para a normal: os pixels já estão girados
  [Fact]
  public async Task ProcessAsync_ShouldKeepMetadataWithNormalOrientation_WhenStripIsOff()
  {
    // Arrange
    var servico = Servico(options => options.StripMetadata = false);

    // Act
    var resultado = await servico.ProcessAsync(Fluxo(JpegDeCelular(80, 40)), [Variante("foto", EImageFormat.Jpeg)], Token);

    // Assert
    using var saida = Ler(resultado.Variants[0].Content, MagickFormat.Jpeg);
    var exif = saida.GetExifProfile();
    Assert.NotNull(exif?.GetValue(ExifTag.GPSLatitude));
    Assert.Equal((ushort)1, exif!.GetValue(ExifTag.Orientation)!.Value);
    Assert.Equal((40u, 80u), (saida.Width, saida.Height));
  }

  // O HEIC do iPhone é lido com a rotação aplicada e sai sem o GPS
  [Fact]
  public async Task ProcessAsync_ShouldReadHeicWithRotationAndStripGps()
  {
    // Arrange
    var servico = Servico();

    using (var original = Ler(Heic, MagickFormat.Heic))
    {
      Assert.NotNull(original.GetExifProfile()?.GetValue(ExifTag.GPSLatitude));
    }

    // Act
    var resultado = await servico.ProcessAsync(Fluxo(Heic), [Variante("foto", EImageFormat.Png)], Token);

    // Assert
    Assert.Equal(EFileFormat.Heic, resultado.SourceFormat);
    Assert.Equal((32, 64), (resultado.SourceWidth, resultado.SourceHeight));

    using var saida = Ler(resultado.Variants[0].Content, MagickFormat.Png);
    Assert.Null(saida.GetExifProfile());
    Assert.True(Cor(saida, 16, 4).R > 200);
    Assert.True(Cor(saida, 16, 60).B > 200);
  }

  // Uma imagem com perfil de cor é convertida para sRGB antes de o perfil sair, e a cor muda de acordo
  [Fact]
  public async Task ProcessAsync_ShouldConvertColorProfilesToSrgb()
  {
    // Arrange: o mesmo verde em Adobe RGB e sem perfil
    var servico = Servico();
    byte[] verde = [60, 180, 60, 255];
    var comPerfil = Gerar(20, 20, MagickFormat.Png, imagem => imagem.SetProfile(ColorProfiles.AdobeRGB1998), verde, verde);
    var semPerfil = Gerar(20, 20, MagickFormat.Png, null, verde, verde);

    // Act
    var convertida = await servico.ProcessAsync(Fluxo(comPerfil), [Variante("cor", EImageFormat.Png)], Token);
    var mantida = await servico.ProcessAsync(Fluxo(semPerfil), [Variante("cor", EImageFormat.Png)], Token);

    // Assert
    using var saidaConvertida = Ler(convertida.Variants[0].Content, MagickFormat.Png);
    using var saidaMantida = Ler(mantida.Variants[0].Content, MagickFormat.Png);
    Assert.Null(saidaConvertida.GetColorProfile());
    Assert.Equal((60, 180, 60), ((int)Cor(saidaMantida, 10, 10).R, (int)Cor(saidaMantida, 10, 10).G, (int)Cor(saidaMantida, 10, 10).B));
    Assert.NotEqual(Cor(saidaMantida, 10, 10), Cor(saidaConvertida, 10, 10));
  }

  // O PNG sai sem as datas de criação e de alteração que o ImageMagick grava em texto ao codificar de novo
  [Fact]
  public async Task ProcessAsync_ShouldWritePngWithoutDateChunks()
  {
    // Act
    var resultado = await Servico().ProcessAsync(Fluxo(Gerar(20, 20, MagickFormat.Png)), [Variante("png", EImageFormat.Png)], Token);

    // Assert
    Assert.DoesNotContain("date:", Encoding.Latin1.GetString(resultado.Variants[0].Content.Span), StringComparison.Ordinal);
  }

  // A transparência vira fundo branco no JPEG
  [Fact]
  public async Task ProcessAsync_ShouldFlattenTransparencyOnWhite_ForJpeg()
  {
    // Arrange
    var servico = Servico();
    var entrada = Gerar(20, 20, MagickFormat.Png, null, [255, 0, 0, 0], [255, 0, 0, 0]);

    // Act
    var resultado = await servico.ProcessAsync(Fluxo(entrada), [Variante("jpeg", EImageFormat.Jpeg)], Token);

    // Assert
    using var saida = Ler(resultado.Variants[0].Content, MagickFormat.Jpeg);
    var cor = Cor(saida, 10, 10);
    Assert.True(cor.R > 240 && cor.G > 240 && cor.B > 240, cor.ToString());
  }

  // O GIF animado gera as variantes do primeiro quadro, e o resultado avisa que era animado
  [Fact]
  public async Task ProcessAsync_ShouldUseTheFirstFrame_OfAnimatedImages()
  {
    // Arrange
    var servico = Servico();

    // Act
    var resultado = await servico.ProcessAsync(Fluxo(GifAnimado), [Variante("quadro", EImageFormat.Png)], Token);

    // Assert
    Assert.True(resultado.SourceAnimated);
    Assert.Equal(EFileFormat.Gif, resultado.SourceFormat);

    using var saida = Ler(resultado.Variants[0].Content, MagickFormat.Png);
    Assert.True(Cor(saida, 4, 4).R > 200);
  }

  // Com RejectAnimated, a imagem animada é recusada pelo cabeçalho, com dois ou com muitos quadros
  [Theory]
  [InlineData("gif", 2)]
  [InlineData("gif", 200)]
  [InlineData("webp", 2)]
  [InlineData("webp", 200)]
  public async Task ProcessAsync_ShouldRejectAnimatedImages_WhenConfigured(string formato, int quadros)
  {
    // Arrange
    var servico = Servico(options => options.RejectAnimated = true);
    var entrada = formato == "gif" ? GifComQuadros(quadros) : WebPAnimado(quadros);

    // Act
    var excecao = await Assert.ThrowsAsync<UnprocessableEntityException>(() => servico.ProcessAsync(Fluxo(entrada), [Variante("a")], Token));

    // Assert
    Assert.Equal("Media.Image.AnimatedNotAllowed", excecao.Message);
  }

  // Sem RejectAnimated, um GIF ou WebP com muitos quadros gera as variantes do primeiro, como imagem parada
  [Theory]
  [InlineData("gif", 3)]
  [InlineData("gif", 200)]
  [InlineData("webp", 3)]
  [InlineData("webp", 200)]
  public async Task ProcessAsync_ShouldUseTheFirstFrame_OfLongAnimations(string formato, int quadros)
  {
    // Arrange
    var entrada = formato == "gif" ? GifComQuadros(quadros) : WebPAnimado(quadros);

    // Act
    var info = await Servico().ProbeAsync(Fluxo(entrada), Token);
    var resultado = await Servico().ProcessAsync(Fluxo(entrada), [Variante("quadro", EImageFormat.Png)], Token);

    // Assert
    Assert.True(info.Animated);
    Assert.True(resultado.SourceAnimated);

    using var saida = Ler(resultado.Variants[0].Content, MagickFormat.Png);
    Assert.True(Cor(saida, 4, 4).R > 200);
    Assert.True(Cor(saida, 4, 4).G < 50);
  }

  // O decodificador do WebP lê todos os quadros: o limite de pixels vale para os quadros somados
  [Fact]
  public async Task ProcessAsync_ShouldCountEveryFrame_OfAnimatedWebP()
  {
    // Arrange: cada quadro tem 256 pixels, abaixo do limite; os três juntos, 768
    var servico = Servico(options => options.MaxPixels = 500);

    // Act
    var excecao = await Assert.ThrowsAsync<UnprocessableEntityException>(
      () => servico.ProcessAsync(Fluxo(WebPAnimado(3)), [Variante("a")], Token));
    var gif = await servico.ProcessAsync(Fluxo(GifComQuadros(20)), [Variante("a")], Token);

    // Assert: o GIF só tem o primeiro quadro decodificado, então passa
    Assert.Equal("Media.Image.PixelsExceeded;768;500", excecao.Message);
    Assert.True(gif.SourceAnimated);
  }

  // O formato é o real, pelos bytes: SVG, HTML, PDF, BMP e conteúdo desconhecido são recusados antes de decodificar
  [Theory]
  [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>", "Svg")]
  [InlineData("<html><body><img src=x onerror=alert(1)></body></html>", "Html")]
  [InlineData("%PDF-1.7\n1 0 obj\n", "Pdf")]
  [InlineData("%!PS-Adobe-3.0\n", "PostScript")]
  [InlineData("push graphic-context\nviewbox 0 0 640 480\n", "Text")]
  public async Task ProcessAsync_ShouldRejectFormatsOutsideTheAllowlist(string conteudo, string formato)
  {
    // Arrange
    var servico = Servico();

    // Act
    var excecao = await Assert.ThrowsAsync<UnsupportedMediaTypeException>(
      () => servico.ProcessAsync(Fluxo(Encoding.UTF8.GetBytes(conteudo)), [Variante("a")], Token));

    // Assert
    Assert.Equal($"Media.Image.FormatNotAllowed;{formato}", excecao.Message);
  }

  // BMP e TIFF ficam fora do teto do pacote, e uma lista menor recusa também o que o padrão aceita
  [Fact]
  public async Task ProcessAsync_ShouldRejectFormatsOutsideTheConfiguredList()
  {
    // Arrange
    var padrao = Servico();
    var soJpeg = Servico(options => options.AllowedFormats = ["jpeg"]);
    var bmp = Convert.FromHexString("424D3A0000000000000036000000280000000100000001000000010018000000000004000000000000000000000000000000000000000000FF00");

    // Act
    var excecaoBmp = await Assert.ThrowsAsync<UnsupportedMediaTypeException>(() => padrao.ProcessAsync(Fluxo(bmp), [Variante("a")], Token));
    var excecaoPng = await Assert.ThrowsAsync<UnsupportedMediaTypeException>(() => soJpeg.ProcessAsync(Fluxo(Gerar(4, 4, MagickFormat.Png)), [Variante("a")], Token));
    var jpeg = await soJpeg.ProcessAsync(Fluxo(Gerar(4, 4, MagickFormat.Jpeg)), [Variante("a")], Token);

    // Assert
    Assert.Equal("Media.Image.FormatNotAllowed;Bmp", excecaoBmp.Message);
    Assert.Equal("Media.Image.FormatNotAllowed;Png", excecaoPng.Message);
    Assert.Single(jpeg.Variants);
  }

  // O conteúdo maior que o limite é recusado na leitura, com o limite na mensagem
  [Fact]
  public async Task ProcessAsync_ShouldRejectContentAboveTheByteLimit()
  {
    // Arrange
    var servico = Servico(options => options.MaxInputBytes = 100);
    var entrada = Gerar(64, 64, MagickFormat.Png);

    // Act
    var excecao = await Assert.ThrowsAsync<PayloadTooLargeException>(() => servico.ProcessAsync(Fluxo(entrada), [Variante("a")], Token));

    // Assert
    Assert.Equal("File.SizeExceeded;100", excecao.Message);
  }

  // O conteúdo vazio é recusado
  [Fact]
  public async Task ProcessAsync_ShouldRejectEmptyContent()
  {
    // Act
    var excecao = await Assert.ThrowsAsync<BadRequestException>(() => Servico().ProcessAsync(Fluxo([]), [Variante("a")], Token));

    // Assert
    Assert.Equal("Media.Image.Empty", excecao.Message);
  }

  // As dimensões e os pixels são conferidos no cabeçalho, com os valores e os limites na mensagem
  [Fact]
  public async Task ProcessAsync_ShouldRejectImagesAboveTheDimensionLimits()
  {
    // Arrange
    var entrada = Gerar(40, 30, MagickFormat.Png);

    // Act
    var largura = await Assert.ThrowsAsync<UnprocessableEntityException>(
      () => Servico(options => options.MaxWidth = 32).ProcessAsync(Fluxo(entrada), [Variante("a")], Token));
    var altura = await Assert.ThrowsAsync<UnprocessableEntityException>(
      () => Servico(options => options.MaxHeight = 20).ProbeAsync(Fluxo(entrada), Token));
    var pixels = await Assert.ThrowsAsync<UnprocessableEntityException>(
      () => Servico(options => options.MaxPixels = 1000).ProcessAsync(Fluxo(entrada), [Variante("a")], Token));

    // Assert
    Assert.Equal("Media.Image.DimensionsExceeded;40;30;32;16384", largura.Message);
    Assert.Equal("Media.Image.DimensionsExceeded;40;30;16384;20", altura.Message);
    Assert.Equal("Media.Image.PixelsExceeded;1200;1000", pixels.Message);
  }

  // Um conteúdo com a assinatura certa e o resto danificado falha como ilegível, com a falha original como interna
  [Fact]
  public async Task ProcessAsync_ShouldRejectDamagedContent()
  {
    // Arrange
    var entrada = Gerar(40, 30, MagickFormat.Png)[..40];

    // Act
    var excecao = await Assert.ThrowsAsync<UnprocessableEntityException>(() => Servico().ProcessAsync(Fluxo(entrada), [Variante("a")], Token));

    // Assert
    Assert.Equal("Media.Image.Invalid", excecao.Message);
    Assert.IsAssignableFrom<MagickException>(excecao.InnerException);
  }

  // As variantes são conferidas antes de ler a imagem
  [Theory]
  [InlineData("vazio", "Media.Image.VariantsRequired")]
  [InlineData("muitas", "Media.Image.VariantsTooMany;16")]
  [InlineData("nome", "Media.Image.VariantNameInvalid")]
  [InlineData("ponto", "Media.Image.VariantNameInvalid")]
  [InlineData("repetido", "Media.Image.VariantNameDuplicate;Thumb")]
  [InlineData("formato", "Media.Image.VariantFormatInvalid;a")]
  [InlineData("encaixe", "Media.Image.VariantFitInvalid;a")]
  [InlineData("tamanho", "Media.Image.VariantSizeInvalid;a;16384")]
  [InlineData("grande", "Media.Image.VariantSizeInvalid;a;16384")]
  [InlineData("cover", "Media.Image.VariantSizeRequired;a")]
  [InlineData("qualidade", "Media.Image.VariantQualityInvalid;a")]
  public async Task ProcessAsync_ShouldValidateVariantsBeforeReading(string caso, string mensagem)
  {
    // Arrange
    ImageVariant[] variantes = caso switch
    {
      "vazio" => [],
      "muitas" => [.. Enumerable.Range(0, 17).Select(i => Variante($"v{i}"))],
      "nome" => [Variante("thumb/../x")],
      "ponto" => [Variante("..")],
      "repetido" => [Variante("thumb"), Variante("Thumb")],
      "formato" => [Variante("a", (EImageFormat)99)],
      "encaixe" => [Variante("a", encaixe: (EImageFit)99)],
      "tamanho" => [Variante("a", largura: 0)],
      "grande" => [Variante("a", altura: 16385)],
      "cover" => [Variante("a", largura: 100, encaixe: EImageFit.Cover)],
      _ => [Variante("a", qualidade: 101)],
    };

    // Act: o fluxo vazio daria Media.Image.Empty, se fosse lido
    var excecao = await Assert.ThrowsAsync<BadRequestException>(() => Servico().ProcessAsync(Fluxo([]), variantes, Token));

    // Assert
    Assert.Equal(mensagem, excecao.Message);
  }

  // Testa se o Source do resultado reúne as quatro propriedades da original, na mesma forma que o ProbeAsync devolve
  [Fact]
  public async Task ProcessAsync_ShouldReturnTheSourceLikeTheProbe()
  {
    // Arrange
    var servico = Servico();
    var entrada = JpegDeCelular(80, 40);

    // Act
    var sondagem = await servico.ProbeAsync(Fluxo(entrada), Token);
    var resultado = await servico.ProcessAsync(Fluxo(entrada), [Variante("a", largura: 20)], Token);
    var origem = resultado.Source;

    // Assert
    Assert.Equal((sondagem.Format, sondagem.Width, sondagem.Height, sondagem.Animated), (origem.Format, origem.Width, origem.Height, origem.Animated));
    Assert.Equal((resultado.SourceFormat, resultado.SourceWidth, resultado.SourceHeight, resultado.SourceAnimated), (origem.Format, origem.Width, origem.Height, origem.Animated));
  }

  // Testa se os limites públicos da variante são os do processamento: 16 variantes com nomes de 64 caracteres passam, e
  // um nome de 65 é recusado
  [Fact]
  public async Task ProcessAsync_ShouldAcceptVariantsAtThePublicLimits()
  {
    // Arrange
    var servico = Servico();
    var entrada = Gerar(40, 30, MagickFormat.Png);
    var variantes = Enumerable.Range(0, ImageVariant.MaximumCount)
      .Select(i => Variante($"{i:D2}".PadRight(ImageVariant.MaximumNameLength, 'x'), EImageFormat.Png, 8))
      .ToArray();
    var longo = Variante(new string('x', ImageVariant.MaximumNameLength + 1));

    // Act
    var resultado = await servico.ProcessAsync(Fluxo(entrada), variantes, Token);
    var excecao = await Assert.ThrowsAsync<BadRequestException>(() => servico.ProcessAsync(Fluxo(entrada), [longo], Token));

    // Assert
    Assert.Equal((16, 64), (ImageVariant.MaximumCount, ImageVariant.MaximumNameLength));
    Assert.Equal(ImageVariant.MaximumCount, resultado.Variants.Count);
    Assert.Equal("Media.Image.VariantNameInvalid", excecao.Message);
  }

  // A conferência pelo cabeçalho devolve o formato, as dimensões de exibição e a animação, sem gerar nada
  [Fact]
  public async Task ProbeAsync_ShouldReturnTheHeaderInformation()
  {
    // Arrange
    var servico = Servico();

    // Act
    var celular = await servico.ProbeAsync(Fluxo(JpegDeCelular(80, 40)), Token);
    var gif = await servico.ProbeAsync(Fluxo(GifAnimado), Token);
    var heic = await servico.ProbeAsync(Fluxo(Heic), Token);

    // Assert
    Assert.Equal((EFileFormat.Jpeg, 40, 80, false), (celular.Format, celular.Width, celular.Height, celular.Animated));
    Assert.Equal((EFileFormat.Gif, 8, 8, true), (gif.Format, gif.Width, gif.Height, gif.Animated));
    Assert.Equal((EFileFormat.Heic, 32, 64, false), (heic.Format, heic.Width, heic.Height, heic.Animated));
  }

  // O token cancelado interrompe o processamento
  [Fact]
  public async Task ProcessAsync_ShouldStop_WhenCanceled()
  {
    // Arrange
    using var cancelamento = new CancellationTokenSource();
    await cancelamento.CancelAsync();

    // Act & Assert
    await Assert.ThrowsAnyAsync<OperationCanceledException>(
      () => Servico().ProcessAsync(Fluxo(Gerar(40, 30, MagickFormat.Png)), [Variante("a")], cancelamento.Token));
  }

  // Conteúdo e lista nulos são erro de quem chamou
  [Fact]
  public async Task ProcessAsync_ShouldRejectNullArguments()
  {
    // Arrange
    var servico = Servico();

    // Act & Assert
    await Assert.ThrowsAsync<ArgumentNullException>(() => servico.ProcessAsync(null!, [Variante("a")], Token));
    await Assert.ThrowsAsync<ArgumentNullException>(() => servico.ProcessAsync(Fluxo([1]), null!, Token));
    await Assert.ThrowsAsync<ArgumentNullException>(() => servico.ProbeAsync(null!, Token));
  }
}
