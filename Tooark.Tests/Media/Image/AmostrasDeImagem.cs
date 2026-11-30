using ImageMagick;
using Microsoft.Extensions.DependencyInjection;
using Tooark.Media.Image.Injections;
using Tooark.Media.Image.Interfaces;
using Tooark.Media.Image.Options;

namespace Tooark.Tests.Media.Image;

/// <summary>
/// Imagens geradas para os testes do Tooark.Media.Image, e o serviço montado com as opções de cada teste.
/// </summary>
/// <remarks>
/// <para>
/// A política de segurança do pacote vale para o processo inteiro e só é lida na primeira operação do ImageMagick. Por
/// isso o construtor estático registra o pacote antes de qualquer geração de imagem: toda imagem dos testes sai
/// daqui, já sob a política, que só permite escrever JPEG, PNG, WebP e AVIF. Os pixels vêm de um vetor
/// (<c>ReadPixels</c>), sem o formato XC, que a política recusa.
/// </para>
/// <para>
/// O GIF animado e o HEIC não podem ser gerados sob a política (o GIF não é formato de saída, e o Magick.NET não tem
/// codificador de HEVC), então vêm prontos, em Base64, com a origem descrita em cada um.
/// </para>
/// </remarks>
internal static class AmostrasDeImagem
{
  static AmostrasDeImagem()
  {
    // Aplica a política antes de qualquer operação do ImageMagick neste processo
    new ServiceCollection().AddTooarkMediaImage();
  }

  /// <summary>
  /// GIF animado de 8x8 com dois quadros, o primeiro vermelho e o segundo azul (101 bytes).
  /// </summary>
  /// <remarks>Gerado com o Magick.NET 15.1.1, com a política padrão, num programa à parte.</remarks>
  internal static readonly byte[] GifAnimado = Convert.FromBase64String(
    "R0lGODlhCAAIAPAAAP8AAAAAACH/C05FVFNDQVBFMi4wAwEAAAAh+QQAMgAAACwAAAAACAAIAAACB4SPqcvtXQAAIfkEADIAAAAsAAAAAAgACACAAAD/AAAAAgeEj6nL7V0AADs=");

  /// <summary>
  /// Monta um GIF animado com o número de quadros pedido, repetindo o primeiro quadro do <see cref="GifAnimado"/>.
  /// </summary>
  /// <remarks>
  /// O GIF não é formato de saída da política, então os quadros são montados em bytes: o cabeçalho, a paleta e o laço
  /// do <see cref="GifAnimado"/> (38 bytes) e, por quadro, o controle gráfico, o descritor e os dados LZW (28 bytes).
  /// </remarks>
  /// <param name="quadros">Número de quadros.</param>
  /// <returns>O GIF.</returns>
  internal static byte[] GifComQuadros(int quadros)
  {
    var quadro = Convert.FromHexString("21F90400320000002C0000000008000800000207848FA9CBED5D0000");

    return [.. GifAnimado[..38], .. Enumerable.Repeat(quadro, quadros).SelectMany(bytes => bytes), 0x3B];
  }

  /// <summary>
  /// Gera um WebP animado com o número de quadros pedido, o primeiro vermelho e os demais verdes, cada um num tom.
  /// </summary>
  /// <remarks>Os quadros precisam ser diferentes: o codificador do WebP junta quadros iguais seguidos num só.</remarks>
  /// <param name="quadros">Número de quadros.</param>
  /// <param name="lado">Largura e altura de cada quadro.</param>
  /// <returns>O WebP.</returns>
  internal static byte[] WebPAnimado(int quadros, int lado = 16)
  {
    using var colecao = new MagickImageCollection();

    for (var indice = 0; indice < quadros; indice++)
    {
      byte[] cor = indice == 0 ? [255, 0, 0, 255] : [0, (byte)(255 - (indice % 2 * 120)), (byte)(indice * 53 % 256), 255];
      colecao.Add(Ler(Gerar(lado, lado, MagickFormat.Png, null, cor, cor), MagickFormat.Png));
    }

    return colecao.ToByteArray(MagickFormat.WebP);
  }

  /// <summary>
  /// HEIC sintético (709 bytes): guardado com 64x32, metade esquerda vermelha e direita azul, com rotação de 90 graus
  /// no sentido horário (caixa <c>irot</c>), exibido com 32x64, e EXIF com a orientação 6 e uma coordenada de GPS.
  /// </summary>
  /// <remarks>
  /// Gerado com o pillow-heif 1.9.0 (libheif 1.23.7 com o codificador x265 4.3), qualidade 40: uma imagem do Pillow
  /// com <c>Exif[0x0112] = 6</c> e <c>Exif[0x8825] = {1: "S", 2: (23, 33, 0), 3: "W", 4: (46, 38, 0)}</c>, salva com
  /// <c>pillow_heif.from_pillow(img).save(caminho, quality=40, exif=exif.tobytes())</c>. O pillow-heif converte a
  /// orientação do EXIF na caixa <c>irot</c>. Conteúdo sintético, sem licença de terceiros.
  /// </remarks>
  internal static readonly byte[] Heic = Convert.FromBase64String(
    "AAAAHGZ0eXBoZWljAAAAAG1pZjFoZWljbWlhZgAAAchtZXRhAAAAAAAAACFoZGxyAAAAAAAAAABwaWN0AAAAAAAAAAAAAAAAAAAAADRpbG9jAAAAAERAAAIAAQAAAAAB7AABAAAAAAAAAEMAAgAAAAACLwABAAAAAAAAAJYAAAA4aWluZgAAAAAAAgAAABVpbmZlAgAAAAABAABodmMxAAAAABVpbmZlAgAAAQACAABFeGlmAAAAAA5waXRtAAAAAAABAAABB2lwcnAAAADmaXBjbwAAAHZodmNDAQNwAAAAkAAAAAAAHvAA/P34+AAADwNgAAEAGEABDAH//wNwAAADAJAAAAMAAAMAHroCQGEAAQAqQgEBA3AAAAMAkAAAAwAAAwAeoCCBBZbq5Ka5uAhoMCAAAAMDIAAAAwAhYgABAAZEAcFzwIkAAAATY29scm5jbHgAAQANAAaAAAAAFGlzcGUAAAAAAAAAQAAAAEAAAAAoY2xhcAAAAEAAAAABAAAAIAAAAAEAAAAAAAAAAv///+AAAAACAAAAEHBpeGkAAAAAAwgICAAAAAlpcm90AwAAABlpcG1hAAAAAAAAAAEAAQaBAgMFhIYAAAAaaXJlZgAAAAAAAAAOY2RzYwACAAEAAQAAAOFtZGF0AAAAPygBr1jm9Oq//+c7v/8qPSH2JRfX/+Kr1X9RO0/8YSVJLUGhOEOoU1kV9AH/X9IQtIF+6STPHCOH8N3q7MGiFAAAAAZFeGlmAABNTQAqAAAACAACARIAAwAAAAEABgAAiCUABAAAAAEAAAAmAAAAAAAEAAEAAgAAAAJTAAAAAAIABQAAAAMAAABcAAMAAgAAAAJXAAAAAAQABQAAAAMAAAB0AAAAAAAAABcAAAABAAAAIQAAAAEAAAAAAAAAAQAAAC4AAAABAAAAJgAAAAEAAAAAAAAAAQ==");

  /// <summary>
  /// Monta o serviço com as opções do teste.
  /// </summary>
  /// <param name="configure">Ajuste das opções.</param>
  /// <returns>O serviço.</returns>
  internal static IImageProcessor Servico(Action<MediaImageOptions>? configure = null)
  {
    return new ServiceCollection()
      .AddTooarkMediaImage(configure)
      .BuildServiceProvider()
      .GetRequiredService<IImageProcessor>();
  }

  /// <summary>
  /// Gera uma imagem com a metade esquerda de uma cor e a direita de outra, no formato pedido.
  /// </summary>
  /// <param name="largura">Largura, em pixels.</param>
  /// <param name="altura">Altura, em pixels.</param>
  /// <param name="formato">Formato de saída: JPEG, PNG, WebP ou AVIF.</param>
  /// <param name="ajuste">Ajuste da imagem antes de codificar, como um perfil ou a orientação.</param>
  /// <param name="esquerda">Cor da metade esquerda, em RGBA.</param>
  /// <param name="direita">Cor da metade direita, em RGBA.</param>
  /// <returns>O conteúdo codificado.</returns>
  internal static byte[] Gerar(
    int largura,
    int altura,
    MagickFormat formato,
    Action<MagickImage>? ajuste = null,
    byte[]? esquerda = null,
    byte[]? direita = null
  )
  {
    esquerda ??= [255, 0, 0, 255];
    direita ??= [0, 0, 255, 255];

    var pixels = new byte[largura * altura * 4];

    for (var y = 0; y < altura; y++)
    {
      for (var x = 0; x < largura; x++)
      {
        var cor = x < largura / 2 ? esquerda : direita;
        cor.CopyTo(pixels, ((y * largura) + x) * 4);
      }
    }

    using var imagem = new MagickImage();
    imagem.ReadPixels(pixels, new PixelReadSettings((uint)largura, (uint)altura, StorageType.Char, "RGBA"));
    ajuste?.Invoke(imagem);

    return imagem.ToByteArray(formato);
  }

  /// <summary>
  /// Gera um JPEG com a orientação 6 (girar 90 graus no sentido horário para exibir) e uma coordenada de GPS no EXIF.
  /// </summary>
  /// <param name="largura">Largura guardada, em pixels.</param>
  /// <param name="altura">Altura guardada, em pixels.</param>
  /// <returns>O conteúdo codificado.</returns>
  internal static byte[] JpegDeCelular(int largura, int altura)
  {
    return Gerar(largura, altura, MagickFormat.Jpeg, imagem =>
    {
      var exif = new ExifProfile();
      exif.SetValue(ExifTag.Orientation, (ushort)6);
      exif.SetValue(ExifTag.GPSLatitudeRef, "S");
      exif.SetValue(ExifTag.GPSLatitude, [new Rational(23, 1), new Rational(33, 1), new Rational(0, 1)]);
      exif.SetValue(ExifTag.Model, "Celular de teste");
      imagem.SetProfile(exif);
      imagem.Orientation = Orientation.RightTop;
    });
  }

  /// <summary>
  /// Decodifica um conteúdo para conferir o resultado, com o formato explícito.
  /// </summary>
  /// <param name="conteudo">O conteúdo.</param>
  /// <param name="formato">O formato.</param>
  /// <returns>A imagem decodificada.</returns>
  internal static MagickImage Ler(ReadOnlyMemory<byte> conteudo, MagickFormat formato)
  {
    var imagem = new MagickImage();
    imagem.Read(conteudo.Span, new MagickReadSettings { Format = formato });

    return imagem;
  }

  /// <summary>
  /// Lê a cor de um pixel, em RGB.
  /// </summary>
  /// <param name="imagem">A imagem.</param>
  /// <param name="x">Coluna.</param>
  /// <param name="y">Linha.</param>
  /// <returns>Os três canais.</returns>
  internal static (byte R, byte G, byte B) Cor(MagickImage imagem, int x, int y)
  {
    // A cor do pixel, e não os canais crus: um JPEG todo branco pode sair em tons de cinza, com um canal só
    var cor = imagem.GetPixels().GetPixel(x, y).ToColor()!;

    return (cor.R, cor.G, cor.B);
  }
}
