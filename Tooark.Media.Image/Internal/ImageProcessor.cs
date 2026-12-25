using ImageMagick;
using ImageMagick.Formats;
using Microsoft.Extensions.Options;
using Tooark.Exceptions;
using Tooark.Media.Image.Enums;
using Tooark.Media.Image.Interfaces;
using Tooark.Media.Image.Options;
using Tooark.Utils;
using Tooark.Utils.Enums;

namespace Tooark.Media.Image.Internal;

/// <summary>
/// Implementação do <see cref="IImageProcessor"/> sobre o Magick.NET.
/// </summary>
internal sealed class ImageProcessor : IImageProcessor
{
  #region Constants

  /// <summary>
  /// Limite de blocos de texto na leitura de um PNG. Com 8, a libpng guarda no máximo os seis primeiros e ignora os
  /// demais, sem descomprimir. Os guardados só seguem para a saída com o <c>StripMetadata</c> desligado. O perfil de
  /// cor e o bloco do EXIF não entram na conta.
  /// </summary>
  private const int MaxPngTextChunks = 8;

  #endregion

  #region Private Fields

  /// <summary>
  /// Opções do processamento.
  /// </summary>
  private readonly MediaImageOptions _options;

  /// <summary>
  /// Formatos de entrada aceitos, já resolvidos.
  /// </summary>
  private readonly IReadOnlySet<EFileFormat> _formats;

  #endregion

  #region Constructors

  /// <summary>
  /// Cria o serviço com as opções, preparando o ImageMagick do processo.
  /// </summary>
  /// <param name="options">Opções do processamento.</param>
  /// <exception cref="InternalServerErrorException">Quando as opções são inválidas ou o ImageMagick não pôde ser preparado.</exception>
  public ImageProcessor(IOptions<MediaImageOptions> options)
  {
    _options = options.Value;
    _options.Validate();
    _formats = _options.ResolveFormats();

    // O início da aplicação já aplicou os limites; aqui vale para o serviço criado sem host, e não custa nada a mais
    MagickEnvironment.Apply(_options);
  }

  #endregion

  #region Methods

  /// <inheritdoc />
  public async Task<ImageInfo> ProbeAsync(Stream content, CancellationToken cancellationToken = default)
  {
    ArgumentNullException.ThrowIfNull(content);

    using var buffer = await ReadAsync(content, cancellationToken).ConfigureAwait(false);
    var header = Inspect(Segment(buffer));

    return new ImageInfo
    {
      Format = header.Format,
      Width = header.Width,
      Height = header.Height,
      Animated = header.Animated,
    };
  }

  /// <inheritdoc />
  public async Task<ImageProcessResult> ProcessAsync(
    Stream content,
    IReadOnlyList<ImageVariant> variants,
    CancellationToken cancellationToken = default
  )
  {
    ArgumentNullException.ThrowIfNull(content);
    ArgumentNullException.ThrowIfNull(variants);

    // As variantes são conferidas antes de ler a imagem: um pedido inválido não ocupa memória nem CPU
    var requests = ValidateVariants(variants);

    using var buffer = await ReadAsync(content, cancellationToken).ConfigureAwait(false);
    var data = Segment(buffer);
    var header = Inspect(data);

    cancellationToken.ThrowIfCancellationRequested();

    using var image = Decode(data, header.Format, cancellationToken);
    var results = new List<ImageVariantResult>(requests.Count);

    foreach (var (variant, quality) in requests)
    {
      cancellationToken.ThrowIfCancellationRequested();

      results.Add(Render(image, variant, quality, cancellationToken));
    }

    // Um cancelamento que chegou durante a última variante não devolve um resultado que parece completo
    cancellationToken.ThrowIfCancellationRequested();

    return new ImageProcessResult
    {
      SourceFormat = header.Format,
      SourceWidth = (int)image.Width,
      SourceHeight = (int)image.Height,
      SourceAnimated = header.Animated,
      Variants = results,
    };
  }

  #endregion

  #region Private Methods

  /// <summary>
  /// Confere as variantes pedidas e resolve a qualidade de cada uma.
  /// </summary>
  /// <param name="variants">As variantes pedidas.</param>
  /// <returns>As variantes com a qualidade resolvida, na ordem do pedido.</returns>
  /// <exception cref="BadRequestException">Quando a lista está vazia, é grande demais ou uma variante é inválida.</exception>
  private List<(ImageVariant Variant, int Quality)> ValidateVariants(IReadOnlyList<ImageVariant> variants)
  {
    if (variants.Count == 0)
    {
      throw new BadRequestException("Media.Image.VariantsRequired");
    }

    if (variants.Count > ImageVariant.MaximumCount)
    {
      throw new BadRequestException($"Media.Image.VariantsTooMany;{ImageVariant.MaximumCount}");
    }

    var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    var requests = new List<(ImageVariant, int)>(variants.Count);

    foreach (var variant in variants)
    {
      ArgumentNullException.ThrowIfNull(variant, nameof(variants));

      // O nome inválido não vai para a mensagem: pode trazer qualquer coisa, inclusive o separador dos parâmetros
      if (!IsValidName(variant.Name))
      {
        throw new BadRequestException("Media.Image.VariantNameInvalid");
      }

      if (!names.Add(variant.Name))
      {
        throw new BadRequestException($"Media.Image.VariantNameDuplicate;{variant.Name}");
      }

      if (!Enum.IsDefined(variant.Format))
      {
        throw new BadRequestException($"Media.Image.VariantFormatInvalid;{variant.Name}");
      }

      if (!Enum.IsDefined(variant.Fit))
      {
        throw new BadRequestException($"Media.Image.VariantFitInvalid;{variant.Name}");
      }

      if (variant.MaxWidth is < 1 or > ImageVariant.MaximumSize || variant.MaxHeight is < 1 or > ImageVariant.MaximumSize)
      {
        throw new BadRequestException($"Media.Image.VariantSizeInvalid;{variant.Name};{ImageVariant.MaximumSize}");
      }

      // Cobrir uma caixa sem um dos lados não tem proporção para cortar
      if (variant.Fit == EImageFit.Cover && (variant.MaxWidth is null || variant.MaxHeight is null))
      {
        throw new BadRequestException($"Media.Image.VariantSizeRequired;{variant.Name}");
      }

      if (variant.Quality is < 1 or > 100)
      {
        throw new BadRequestException($"Media.Image.VariantQualityInvalid;{variant.Name}");
      }

      requests.Add((variant, variant.Quality ?? _options.DefaultQuality));
    }

    return requests;
  }

  /// <summary>
  /// Indica se o nome da variante é aceito: de 1 a 64 letras, dígitos, <c>.</c>, <c>-</c> ou <c>_</c>, começando por
  /// letra ou dígito.
  /// </summary>
  /// <remarks>
  /// O nome costuma virar parte da chave do arquivo; começar por letra ou dígito afasta <c>..</c> e nomes ocultos.
  /// </remarks>
  /// <param name="name">O nome.</param>
  /// <returns>Verdadeiro quando o nome é aceito.</returns>
  private static bool IsValidName(string? name)
  {
    if (string.IsNullOrEmpty(name) || name.Length > ImageVariant.MaximumNameLength || !char.IsAsciiLetterOrDigit(name[0]))
    {
      return false;
    }

    return name.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_');
  }

  /// <summary>
  /// Lê a imagem inteira para a memória, recusando a que passa do limite no meio da leitura.
  /// </summary>
  /// <param name="content">O conteúdo enviado.</param>
  /// <param name="cancellationToken">Token de cancelamento.</param>
  /// <returns>O conteúdo em memória, no início.</returns>
  /// <exception cref="BadRequestException">Quando a imagem está vazia.</exception>
  /// <exception cref="PayloadTooLargeException">Quando a imagem passa do limite.</exception>
  private async Task<MemoryStream> ReadAsync(Stream content, CancellationToken cancellationToken)
  {
    return await FileConvert.CopyToMemoryStreamAsync(content, _options.MaxInputBytes, cancellationToken).ConfigureAwait(false)
      ?? throw new BadRequestException("Media.Image.Empty");
  }

  /// <summary>
  /// Obtém o conteúdo em memória sem copiá-lo.
  /// </summary>
  /// <param name="buffer">O conteúdo em memória.</param>
  /// <returns>O trecho com o conteúdo.</returns>
  private static ArraySegment<byte> Segment(MemoryStream buffer)
  {
    return buffer.TryGetBuffer(out var segment) ? segment : new ArraySegment<byte>(buffer.ToArray());
  }

  /// <summary>
  /// Confere o formato pela assinatura e lê o cabeçalho, sem decodificar os pixels.
  /// </summary>
  /// <param name="data">O conteúdo.</param>
  /// <returns>O formato, as dimensões de exibição e se a imagem é animada.</returns>
  private ImageHeader Inspect(ArraySegment<byte> data)
  {
    // O formato real decide tudo o que vem depois: o ImageMagick nunca recebe um conteúdo para adivinhar
    var format = FileSignature.Detect(data);

    if (!_formats.Contains(format))
    {
      throw new UnsupportedMediaTypeException($"Media.Image.FormatNotAllowed;{format}");
    }

    // O WebP conta os quadros pelo contêiner, antes do ImageMagick: a leitura do cabeçalho dele percorre todos, e não
    // informa quantos são
    var webpFrames = format == EFileFormat.WebP ? WebPFrameCount(data) : 0;

    CheckAnimation(webpFrames);

    // O ImageMagick não decodifica uma lista deste tamanho
    if ((ulong)webpFrames >= MagickEnvironment.ListLength)
    {
      throw new UnprocessableEntityException("Media.Image.Invalid");
    }

    List<IMagickImageInfo> frames;

    try
    {
      // Até dois quadros: o bastante para saber se é animada, sem ler os demais
      frames = [.. MagickImageInfo.ReadCollection(data.Array!, (uint)data.Offset, (uint)data.Count, ReadSettings(format, 2))];
    }
    catch (MagickException exception)
    {
      throw Unreadable(exception);
    }

    if (frames.Count == 0)
    {
      throw new UnprocessableEntityException("Media.Image.Invalid");
    }

    var first = frames[0];

    CheckLimits(first.Width, first.Height);

    var frameCount = format == EFileFormat.WebP ? webpFrames : frames.Count;
    var animated = frameCount > 1;

    CheckAnimation(frameCount);

    // O WebP animado é decodificado inteiro, cada quadro no tamanho da tela: os pixels somados passam pelo limite
    if (format == EFileFormat.WebP && animated)
    {
      var total = (ulong)frameCount * first.Width * first.Height;

      if (total > (ulong)_options.MaxPixels)
      {
        throw new UnprocessableEntityException($"Media.Image.PixelsExceeded;{total};{_options.MaxPixels}");
      }
    }

    if (format == EFileFormat.Jpeg && !JpegScans.IsReasonable(data, first.Width, first.Height))
    {
      throw new UnprocessableEntityException("Media.Image.Invalid");
    }

    // As orientações de 5 a 8 giram a imagem em 90 graus: a largura de exibição é a altura guardada
    var swap = first.Orientation is Orientation.LeftTop or Orientation.RightTop or Orientation.RightBottom or Orientation.LeftBottom;

    return new ImageHeader(
      format,
      (int)(swap ? first.Height : first.Width),
      (int)(swap ? first.Width : first.Height),
      animated
    );
  }

  /// <summary>
  /// Recusa a imagem animada quando as opções pedem.
  /// </summary>
  /// <param name="frameCount">O número de quadros.</param>
  /// <exception cref="UnprocessableEntityException">Quando há mais de um quadro e a animação não é aceita.</exception>
  private void CheckAnimation(int frameCount)
  {
    if (frameCount > 1 && _options.RejectAnimated)
    {
      throw new UnprocessableEntityException("Media.Image.AnimatedNotAllowed");
    }
  }

  /// <summary>
  /// Conta os quadros de um WebP pelos blocos <c>ANMF</c> do contêiner RIFF.
  /// </summary>
  /// <remarks>
  /// O decodificador do WebP do ImageMagick lê todos os quadros de um WebP animado, mesmo quando só o primeiro é pedido,
  /// e a leitura do cabeçalho não informa quantos são. Os blocos ficam no primeiro nível do RIFF, um por quadro; um
  /// tamanho de bloco que passa do conteúdo encerra a contagem. O tamanho do próprio <c>ANMF</c> não vale para pular o
  /// quadro: a libwebp não o confere, e um valor falso esconderia os quadros seguintes.
  /// </remarks>
  /// <param name="data">O conteúdo do WebP.</param>
  /// <returns>O número de quadros, no mínimo 1.</returns>
  internal static int WebPFrameCount(ReadOnlySpan<byte> data)
  {
    var count = 0;
    long offset = 12;

    while (offset + 8 <= data.Length)
    {
      var chunk = data.Slice((int)offset, 8);
      var size = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(chunk[4..]);

      // Do ANMF só se pula o cabeçalho do quadro, de 16 bytes: os blocos da imagem vêm em seguida, como os demais
      if (chunk[..4].SequenceEqual("ANMF"u8))
      {
        count++;
        size = Math.Min(size, 16);
      }

      // Cada bloco ocupa o cabeçalho, o tamanho declarado e um byte de preenchimento quando o tamanho é ímpar
      offset += 8 + (long)size + (size & 1);
    }

    return Math.Max(count, 1);
  }

  /// <summary>
  /// Confere as dimensões contra os limites das opções.
  /// </summary>
  /// <param name="width">Largura guardada.</param>
  /// <param name="height">Altura guardada.</param>
  /// <exception cref="UnprocessableEntityException">Quando as dimensões passam dos limites ou são nulas.</exception>
  private void CheckLimits(ulong width, ulong height)
  {
    if (width == 0 || height == 0)
    {
      throw new UnprocessableEntityException("Media.Image.Invalid");
    }

    if (width > (ulong)_options.MaxWidth || height > (ulong)_options.MaxHeight)
    {
      throw new UnprocessableEntityException(
        $"Media.Image.DimensionsExceeded;{width};{height};{_options.MaxWidth};{_options.MaxHeight}"
      );
    }

    // Largura e altura já estão abaixo de 65536, então o produto não estoura
    if (width * height > (ulong)_options.MaxPixels)
    {
      throw new UnprocessableEntityException($"Media.Image.PixelsExceeded;{width * height};{_options.MaxPixels}");
    }
  }

  /// <summary>
  /// Monta a leitura com o formato encontrado pela assinatura e o número de quadros.
  /// </summary>
  /// <param name="format">O formato real.</param>
  /// <param name="frames">Quantos quadros ler, a partir do primeiro, ou nulo para todos.</param>
  /// <returns>As configurações da leitura.</returns>
  private static MagickReadSettings ReadSettings(EFileFormat format, uint? frames)
  {
    var settings = new MagickReadSettings
    {
      // Com o formato explícito, um conteúdo que não é desse formato falha, em vez de cair em outro decodificador
      Format = format switch
      {
        EFileFormat.Jpeg => MagickFormat.Jpeg,
        EFileFormat.Png => MagickFormat.Png,
        EFileFormat.Gif => MagickFormat.Gif,
        EFileFormat.WebP => MagickFormat.WebP,
        EFileFormat.Heic => MagickFormat.Heic,
        EFileFormat.Heif => MagickFormat.Heif,
        EFileFormat.Avif => MagickFormat.Avif,
        _ => throw new UnsupportedMediaTypeException($"Media.Image.FormatNotAllowed;{format}"),
      },
      FrameIndex = 0,
      FrameCount = frames,
    };

    // A libpng guarda os blocos de texto fora dos limites do ImageMagick, e um bloco de 7 KB descomprime para 7 MB
    if (format is EFileFormat.Png)
    {
      settings.SetDefine(MagickFormat.Png, "chunk-cache-max", MaxPngTextChunks);
    }

    // HEIF guarda várias imagens (a principal, miniaturas, profundidade, sequências): só a principal interessa
    if (format is EFileFormat.Heic or EFileFormat.Heif or EFileFormat.Avif)
    {
      settings.SetDefines(new HeicReadDefines { PrimaryImage = true, DepthImage = false });
    }

    return settings;
  }

  /// <summary>
  /// Decodifica o primeiro quadro e o normaliza: orientação, cor e metadados.
  /// </summary>
  /// <param name="data">O conteúdo.</param>
  /// <param name="format">O formato real.</param>
  /// <param name="cancellationToken">Token de cancelamento.</param>
  /// <returns>A imagem pronta para as variantes.</returns>
  private MagickImage Decode(ArraySegment<byte> data, EFileFormat format, CancellationToken cancellationToken)
  {
    var image = new MagickImage();

    try
    {
      Watch(image, cancellationToken);

      image.Read(data.Array!, (uint)data.Offset, (uint)data.Count, ReadSettings(format, 1));

      // O cabeçalho pode mentir: as dimensões decodificadas passam pela mesma conferência
      CheckLimits(image.Width, image.Height);

      // A foto de celular guardada deitada vira os pixels de pé, e a orientação passa a ser a normal
      image.AutoOrient();

      ToSrgb(image);

      if (_options.StripMetadata)
      {
        image.Strip();
      }
      else
      {
        ResetOrientationTag(image);
      }

      return image;
    }
    catch (Exception) when (cancellationToken.IsCancellationRequested)
    {
      // O cancelamento pelo progresso interrompe o ImageMagick com uma falha qualquer, inclusive a do objeto descartado
      image.Dispose();

      throw new OperationCanceledException(cancellationToken);
    }
    catch (MagickException exception)
    {
      image.Dispose();

      throw Unreadable(exception);
    }
    catch
    {
      image.Dispose();

      throw;
    }
  }

  /// <summary>
  /// Converte para sRGB a imagem que traz um perfil de cor ou está em CMYK.
  /// </summary>
  /// <remarks>
  /// Uma foto em Display P3 (iPhone) ou em Adobe RGB mostrada como se fosse sRGB sai com as cores lavadas, e uma
  /// imagem em CMYK sai com as cores invertidas. Convertida antes de tirar os metadados, a cor fica certa em qualquer
  /// navegador, que trata uma imagem sem perfil como sRGB.
  /// </remarks>
  /// <param name="image">A imagem.</param>
  private static void ToSrgb(MagickImage image)
  {
    if (image.GetColorProfile() is not null)
    {
      image.TransformColorSpace(ColorProfiles.SRGB);
    }
    else if (image.ColorSpace == ColorSpace.CMYK)
    {
      // CMYK sem perfil: o perfil de impressão mais comum como origem
      image.TransformColorSpace(ColorProfiles.USWebCoatedSWOP, ColorProfiles.SRGB);
    }
  }

  /// <summary>
  /// Troca a orientação do EXIF para a normal, quando os metadados são mantidos.
  /// </summary>
  /// <remarks>Os pixels já foram girados; a orientação antiga faria o visualizador girar de novo.</remarks>
  /// <param name="image">A imagem.</param>
  private static void ResetOrientationTag(MagickImage image)
  {
    var exif = image.GetExifProfile();

    if (exif is not null)
    {
      exif.SetValue(ExifTag.Orientation, (ushort)1);
      image.SetProfile(exif);
    }
  }

  /// <summary>
  /// Gera uma variante a partir da imagem decodificada.
  /// </summary>
  /// <param name="image">A imagem decodificada e normalizada.</param>
  /// <param name="variant">A variante pedida.</param>
  /// <param name="quality">A qualidade resolvida.</param>
  /// <param name="cancellationToken">Token de cancelamento.</param>
  /// <returns>A variante gerada.</returns>
  private static ImageVariantResult Render(MagickImage image, ImageVariant variant, int quality, CancellationToken cancellationToken)
  {
    var width = (int)image.Width;
    var height = (int)image.Height;

    var plan = variant.Fit == EImageFit.Cover
      ? ImageGeometry.Cover(width, height, variant.MaxWidth!.Value, variant.MaxHeight!.Value)
      : ImageGeometry.Inside(width, height, variant.MaxWidth, variant.MaxHeight);

    try
    {
      using var output = (MagickImage)image.Clone();

      Watch(output, cancellationToken);

      if (plan.Resizes(width, height))
      {
        // As dimensões já vêm calculadas: a geometria não reinterpreta a proporção
        output.Resize(new MagickGeometry((uint)plan.ResizeWidth, (uint)plan.ResizeHeight) { IgnoreAspectRatio = true }, FilterType.Lanczos);
      }

      if (plan.Crops)
      {
        output.Crop(new MagickGeometry(plan.CropX, plan.CropY, (uint)plan.Width, (uint)plan.Height));
        output.ResetPage();
      }

      var content = Encode(output, variant.Format, quality);

      return new ImageVariantResult
      {
        Name = variant.Name,
        Format = variant.Format,
        MimeType = MimeType(variant.Format),
        Extension = Extension(variant.Format),
        Width = (int)output.Width,
        Height = (int)output.Height,
        Content = content,
      };
    }
    catch (Exception) when (cancellationToken.IsCancellationRequested)
    {
      // O cancelamento pelo progresso interrompe o ImageMagick com uma falha qualquer, inclusive a do objeto descartado
      throw new OperationCanceledException(cancellationToken);
    }
    catch (MagickException exception)
    {
      throw Failed(exception);
    }
  }

  /// <summary>
  /// Codifica a variante no formato pedido.
  /// </summary>
  /// <param name="image">A variante.</param>
  /// <param name="format">O formato de saída.</param>
  /// <param name="quality">A qualidade.</param>
  /// <returns>O conteúdo codificado.</returns>
  private static byte[] Encode(MagickImage image, EImageFormat format, int quality)
  {
    switch (format)
    {
      case EImageFormat.Jpeg:
        // Sem transparência no JPEG: o fundo branco fica no lugar, e não o preto dos pixels transparentes
        if (image.HasAlpha)
        {
          image.BackgroundColor = MagickColors.White;
          image.Alpha(AlphaAction.Remove);
        }

        image.Quality = (uint)quality;
        image.Settings.Interlace = Interlace.Plane;
        image.Settings.SetDefines(new JpegWriteDefines { OptimizeCoding = true });

        return image.ToByteArray(MagickFormat.Jpeg);

      case EImageFormat.Png:
        // Sem as datas de criação e alteração que o ImageMagick grava em texto no PNG
        image.Settings.SetDefines(new PngWriteDefines { ExcludeChunks = PngChunkFlags.date });

        return image.ToByteArray(MagickFormat.Png);

      case EImageFormat.Avif:
        image.Quality = (uint)quality;

        return image.ToByteArray(MagickFormat.Avif);

      default:
        image.Quality = (uint)quality;

        return image.ToByteArray(MagickFormat.WebP);
    }
  }

  /// <summary>
  /// Faz o ImageMagick interromper a operação em andamento quando o token é cancelado.
  /// </summary>
  /// <param name="image">A imagem em processamento.</param>
  /// <param name="cancellationToken">Token de cancelamento.</param>
  private static void Watch(MagickImage image, CancellationToken cancellationToken)
  {
    if (cancellationToken.CanBeCanceled)
    {
      image.Progress += (_, progress) => progress.Cancel = cancellationToken.IsCancellationRequested;
    }
  }

  /// <summary>
  /// Converte a falha da leitura numa exceção do Tooark, com a original como interna.
  /// </summary>
  /// <param name="exception">A falha do Magick.NET.</param>
  /// <returns><c>Media.Image.ResourceLimitExceeded</c> (503) num limite de recursos; senão, <c>Media.Image.Invalid</c> (422).</returns>
  internal static TooarkException Unreadable(MagickException exception)
  {
    return IsResourceFailure(exception)
      ? ResourceLimit(exception)
      : new UnprocessableEntityException("Media.Image.Invalid", exception);
  }

  /// <summary>
  /// Converte a falha da geração de uma variante numa exceção do Tooark, com a original como interna.
  /// </summary>
  /// <param name="exception">A falha do Magick.NET.</param>
  /// <returns><c>Media.Image.ResourceLimitExceeded</c> (503) num limite de recursos; senão, <c>Media.Image.ProcessingFailed</c> (500).</returns>
  internal static TooarkException Failed(MagickException exception)
  {
    return IsResourceFailure(exception)
      ? ResourceLimit(exception)
      : new InternalServerErrorException("Media.Image.ProcessingFailed", exception);
  }

  /// <summary>
  /// A memória ou o tempo esgotados, como 503.
  /// </summary>
  /// <remarks>
  /// O limite de memória é do processo inteiro: outras imagens processadas ao mesmo tempo podem tê-lo esgotado, e a
  /// mesma imagem pode passar numa nova tentativa. Quem chama decide se tenta de novo.
  /// </remarks>
  /// <param name="exception">A falha do Magick.NET.</param>
  /// <returns>A exceção a lançar.</returns>
  private static ServiceUnavailableException ResourceLimit(MagickException exception) =>
    new("Media.Image.ResourceLimitExceeded", exception);

  /// <summary>
  /// Indica se a falha do ImageMagick é um limite de recursos: o tempo e a lista de quadros saem como limite, e a
  /// memória e a área esgotadas, como cache sem recursos (sem disco, não há para onde transbordar).
  /// </summary>
  /// <param name="exception">A falha do Magick.NET.</param>
  /// <returns>Verdadeiro para um limite de recursos.</returns>
  private static bool IsResourceFailure(MagickException exception) =>
    exception is MagickResourceLimitErrorException or MagickCacheErrorException;

  /// <summary>
  /// O formato da <c>Tooark.Utils</c> que corresponde ao formato de saída.
  /// </summary>
  /// <param name="format">O formato de saída.</param>
  /// <returns>O formato de arquivo.</returns>
  internal static EFileFormat FileFormat(EImageFormat format) => format switch
  {
    EImageFormat.Avif => EFileFormat.Avif,
    EImageFormat.Jpeg => EFileFormat.Jpeg,
    EImageFormat.Png => EFileFormat.Png,
    _ => EFileFormat.WebP,
  };

  /// <summary>
  /// Tipo MIME do formato de saída, pela tabela da <see cref="FileSignature"/>.
  /// </summary>
  /// <param name="format">O formato.</param>
  /// <returns>O tipo MIME.</returns>
  internal static string MimeType(EImageFormat format) =>
    // Os quatro formatos de saída são conhecidos da tabela: só o desconhecido não tem tipo MIME
    FileSignature.GetMimeType(FileFormat(format))!;

  /// <summary>
  /// Extensão do formato de saída, pela tabela da <see cref="FileSignature"/>.
  /// </summary>
  /// <param name="format">O formato.</param>
  /// <returns>A extensão, com o ponto.</returns>
  internal static string Extension(EImageFormat format) =>
    // Os quatro formatos de saída são conhecidos da tabela: só o desconhecido não tem extensão
    FileSignature.GetExtension(FileFormat(format))!;

  #endregion

  #region Nested Types

  /// <summary>
  /// O que a leitura do cabeçalho encontrou.
  /// </summary>
  /// <param name="Format">O formato real.</param>
  /// <param name="Width">A largura de exibição.</param>
  /// <param name="Height">A altura de exibição.</param>
  /// <param name="Animated">Se a imagem tem mais de um quadro.</param>
  private readonly record struct ImageHeader(EFileFormat Format, int Width, int Height, bool Animated);

  #endregion
}
