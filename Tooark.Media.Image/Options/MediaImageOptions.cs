using Tooark.Exceptions;
using Tooark.Utils.Enums;

namespace Tooark.Media.Image.Options;

/// <summary>
/// Opções do processamento de imagens: limites da entrada, formatos aceitos, qualidade padrão, metadados, animação e
/// os limites de memória e de tempo do ImageMagick.
/// </summary>
/// <remarks>
/// <para>
/// Lidas da seção <c>Media:Image</c> (<see cref="Section"/>), com a configuração estrita: uma chave desconhecida falha no
/// startup com <c>Options.Configuration.UnknownKey</c>. A <c>Action&lt;MediaImageOptions&gt;</c> do registro é aplicada
/// por cima da seção. Nenhuma opção é obrigatória.
/// </para>
/// <para>
/// As opções são validadas no registro: um valor fora da faixa falha no startup com
/// <c>Options.Media.Image.ValueInvalid;{chave};{mínimo};{máximo}</c>, e não no primeiro processamento.
/// </para>
/// </remarks>
public sealed class MediaImageOptions
{
  #region Section

  /// <summary>
  /// Seção de configuração do processamento de imagens.
  /// </summary>
  public const string Section = "Media:Image";

  #endregion

  #region Constants

  /// <summary>
  /// Maior <see cref="MaxInputBytes"/> aceito: 1073741824 bytes (1 GiB).
  /// </summary>
  public const long MaximumInputBytes = 1_073_741_824;

  /// <summary>
  /// Maior <see cref="MaxWidth"/> e <see cref="MaxHeight"/> aceitos: 65535 pixels.
  /// </summary>
  public const int MaximumDimension = 65_535;

  /// <summary>
  /// Maior <see cref="MaxPixels"/> aceito: 1000000000 pixels.
  /// </summary>
  public const long MaximumPixels = 1_000_000_000;

  /// <summary>
  /// Menor <see cref="MemoryLimitMegabytes"/> aceito: 64 MiB.
  /// </summary>
  public const int MinimumMemoryLimitMegabytes = 64;

  /// <summary>
  /// Maior <see cref="MemoryLimitMegabytes"/> aceito: 65536 MiB (64 GiB).
  /// </summary>
  public const int MaximumMemoryLimitMegabytes = 65_536;

  /// <summary>
  /// Maior <see cref="TimeoutSeconds"/> aceito: 3600 segundos (uma hora).
  /// </summary>
  public const int MaximumTimeoutSeconds = 3_600;

  #endregion

  #region Static Properties

  /// <summary>
  /// Formatos de entrada que o pacote sabe ler: <c>Jpeg</c>, <c>Png</c>, <c>Gif</c>, <c>WebP</c>, <c>Heic</c>,
  /// <c>Heif</c> e <c>Avif</c>.
  /// </summary>
  /// <remarks>
  /// É o teto da política de segurança do ImageMagick que o pacote aplica: nenhum outro formato é lido, mesmo que o
  /// ImageMagick saiba ler. SVG, PDF, PostScript e os formatos de script ou de rede ficam de fora de propósito, e
  /// BMP e TIFF também: o TIFF tem um histórico longo de falhas no decodificador, e nenhum dos dois é formato da web.
  /// </remarks>
  public static IReadOnlyList<string> SupportedFormats { get; } = ["Jpeg", "Png", "Gif", "WebP", "Heic", "Heif", "Avif"];

  /// <summary>
  /// Formatos de entrada aceitos quando <see cref="AllowedFormats"/> não é informado: <c>Jpeg</c>, <c>Png</c>,
  /// <c>Gif</c>, <c>WebP</c>, <c>Heic</c> e <c>Avif</c>.
  /// </summary>
  public static IReadOnlyList<string> DefaultFormats { get; } = ["Jpeg", "Png", "Gif", "WebP", "Heic", "Avif"];

  #endregion

  #region Properties

  /// <summary>
  /// Tamanho máximo da imagem enviada, em bytes, de 1 a 1073741824 (1 GiB). Padrão: 26214400 (25 MiB).
  /// </summary>
  /// <remarks>
  /// A imagem é lida inteira para a memória antes de qualquer decodificação, e uma maior que o limite é recusada no
  /// meio da leitura com <c>File.SizeExceeded;{limite}</c> (413), sem ocupar mais memória. 25 MiB cobrem com folga as
  /// fotos de celular (um HEIC de 48 MP tem cerca de 5 MB) e as de câmera em JPEG.
  /// </remarks>
  public long MaxInputBytes { get; set; } = 26_214_400;

  /// <summary>
  /// Largura máxima da imagem enviada, em pixels, de 1 a 65535. Padrão: 16384.
  /// </summary>
  /// <remarks>
  /// Conferida no cabeçalho, antes de decodificar: uma imagem mais larga é recusada com
  /// <c>Media.Image.DimensionsExceeded</c> (422), sem ocupar a memória dos pixels. Protege contra a imagem pequena em
  /// bytes que declara dimensões enormes (a "bomba de descompressão").
  /// </remarks>
  public int MaxWidth { get; set; } = 16_384;

  /// <summary>
  /// Altura máxima da imagem enviada, em pixels, de 1 a 65535. Padrão: 16384.
  /// </summary>
  /// <remarks>Conferida no cabeçalho, como <see cref="MaxWidth"/>.</remarks>
  public int MaxHeight { get; set; } = 16_384;

  /// <summary>
  /// Número máximo de pixels (largura vezes altura) da imagem enviada, de 1 a 1000000000. Padrão: 50000000 (50 MP).
  /// </summary>
  /// <remarks>
  /// É o limite que mais pesa na memória: cada pixel ocupa 4 bytes depois de decodificado, então 50 MP são cerca de
  /// 200 MB por imagem em processamento. Cabe uma foto de 48 MP de um iPhone; para panoramas maiores, aumente este
  /// valor e o <see cref="MemoryLimitMegabytes"/> juntos. Conferido no cabeçalho, antes de decodificar, com
  /// <c>Media.Image.PixelsExceeded</c> (422). Num WebP animado, que o decodificador lê inteiro, vale para os pixels de
  /// todos os quadros somados.
  /// </remarks>
  public long MaxPixels { get; set; } = 50_000_000;

  /// <summary>
  /// Qualidade das variantes que não informam a própria, de 1 a 100. Padrão: 80.
  /// </summary>
  /// <remarks>
  /// Vale para WebP, AVIF e JPEG. Com 80, a diferença para a original não aparece numa foto vista na tela, e o arquivo
  /// fica bem menor que com 90 ou mais. O PNG é sem perda e não usa a qualidade.
  /// </remarks>
  public int DefaultQuality { get; set; } = 80;

  /// <summary>
  /// Formatos de entrada aceitos, pelo conteúdo, entre os de <see cref="SupportedFormats"/>. Padrão: <c>Jpeg</c>,
  /// <c>Png</c>, <c>Gif</c>, <c>WebP</c>, <c>Heic</c> e <c>Avif</c> (<see cref="DefaultFormats"/>).
  /// </summary>
  /// <remarks>
  /// <para>
  /// O formato é o real, reconhecido pelos bytes, e não a extensão nem o <c>Content-Type</c> enviados: um SVG chamado
  /// <c>foto.png</c> é recusado com <c>Media.Image.FormatNotAllowed;Svg</c> (415). Os nomes não diferenciam maiúsculas.
  /// </para>
  /// <para>
  /// A lista informada substitui a padrão inteira: com <c>["Jpeg", "Png"]</c>, HEIC e WebP passam a ser recusados. O
  /// <c>Heif</c> genérico fica fora do padrão porque os celulares gravam HEIC; inclua-o para aceitar HEIF de outras
  /// origens. Um nome fora de <see cref="SupportedFormats"/> falha no startup com
  /// <c>Options.Media.Image.FormatNotSupported</c>, e a lista vazia, com <c>Options.Media.Image.FormatsRequired</c>.
  /// </para>
  /// </remarks>
  public string[]? AllowedFormats { get; set; }

  /// <summary>
  /// Remove os metadados das variantes. Padrão: true.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Ligado, as variantes saem sem EXIF, XMP, IPTC, comentários e perfis: some a localização GPS que as fotos de
  /// celular gravam, o modelo do aparelho e a data. A orientação já foi aplicada aos pixels e a cor já foi convertida
  /// para sRGB, então nada se perde na exibição. É o que um site público quer.
  /// </para>
  /// <para>
  /// Desligado, os metadados da original seguem para as variantes, inclusive o GPS, com a orientação do EXIF
  /// trocada para normal (os pixels já estão girados). Desligue só quando a aplicação precisa desses dados e não
  /// publica as variantes.
  /// </para>
  /// </remarks>
  public bool StripMetadata { get; set; } = true;

  /// <summary>
  /// Recusa imagens animadas (GIF ou WebP com mais de um quadro). Padrão: false.
  /// </summary>
  /// <remarks>
  /// Desligado, as variantes de uma imagem animada saem do primeiro quadro, como imagem parada, e o resultado informa
  /// <c>SourceAnimated</c>. Ligado, a imagem animada é recusada com <c>Media.Image.AnimatedNotAllowed</c> (422), pelo
  /// cabeçalho, para a aplicação que não quer mostrar uma animação como foto parada. Do GIF, os quadros seguintes nunca
  /// são decodificados; o decodificador do WebP lê todos, e por isso o <see cref="MaxPixels"/> de um WebP animado vale
  /// para os quadros somados.
  /// </remarks>
  public bool RejectAnimated { get; set; }

  /// <summary>
  /// Memória que o ImageMagick pode ocupar com pixels, em MiB, somando todas as imagens em processamento, de 64 a
  /// 65536. Padrão: 1024 (1 GiB).
  /// </summary>
  /// <remarks>
  /// <para>
  /// Passado o limite, o processamento falha com <c>Media.Image.ResourceLimitExceeded</c>
  /// (<see cref="Tooark.Exceptions.ServiceUnavailableException"/>, 503), em vez de crescer até a memória da máquina
  /// acabar: o pacote também proíbe o ImageMagick de continuar em disco, o que transformaria o excesso numa lentidão
  /// difícil de enxergar. O limite é dividido entre as imagens processadas ao mesmo tempo, e a mesma imagem pode passar
  /// numa nova tentativa. Cada imagem de 50 MP ocupa cerca de 200 MB de pixels enquanto é
  /// processada (uma foto de 48 MP com três variantes passou com o padrão): dimensione o limite para as imagens
  /// processadas ao mesmo tempo.
  /// </para>
  /// <para>
  /// É um limite do processo inteiro, como a política de segurança: com mais de um registro do pacote, vale o maior
  /// valor informado.
  /// </para>
  /// </remarks>
  public int MemoryLimitMegabytes { get; set; } = 1_024;

  /// <summary>
  /// Tempo máximo do processamento de uma imagem, em segundos, da decodificação à última variante, de 1 a 3600. Padrão:
  /// 60.
  /// </summary>
  /// <remarks>
  /// Passado o tempo, o ImageMagick interrompe a operação e o processamento falha com
  /// <c>Media.Image.ResourceLimitExceeded</c> (503): uma imagem feita para travar o decodificador não segura o worker.
  /// O tempo esgotado não diz se a causa é a máquina ocupada ou a própria imagem: limite as novas tentativas.
  /// Um minuto sobra para uma foto de 50 MP com várias variantes, inclusive AVIF. Também vale o maior valor entre os
  /// registros.
  /// </remarks>
  public int TimeoutSeconds { get; set; } = 60;

  #endregion

  #region Validate

  /// <summary>
  /// Valida as opções, falhando no startup quando um valor está fora da faixa.
  /// </summary>
  /// <exception cref="InternalServerErrorException">Quando alguma opção é inválida.</exception>
  public void Validate()
  {
    Range(nameof(MaxInputBytes), MaxInputBytes, 1, MaximumInputBytes);
    Range(nameof(MaxWidth), MaxWidth, 1, MaximumDimension);
    Range(nameof(MaxHeight), MaxHeight, 1, MaximumDimension);
    Range(nameof(MaxPixels), MaxPixels, 1, MaximumPixels);
    Range(nameof(DefaultQuality), DefaultQuality, 1, 100);
    Range(nameof(MemoryLimitMegabytes), MemoryLimitMegabytes, MinimumMemoryLimitMegabytes, MaximumMemoryLimitMegabytes);
    Range(nameof(TimeoutSeconds), TimeoutSeconds, 1, MaximumTimeoutSeconds);

    // Confere os nomes já aqui, para o erro de digitação aparecer no startup
    _ = ResolveFormats();
  }

  /// <summary>
  /// Resolve os formatos aceitos: os informados, conferidos, ou os padrão.
  /// </summary>
  /// <returns>Os formatos aceitos.</returns>
  /// <exception cref="InternalServerErrorException">Quando um nome não é suportado ou a lista está vazia.</exception>
  internal IReadOnlySet<EFileFormat> ResolveFormats()
  {
    var names = AllowedFormats ?? [.. DefaultFormats];

    if (names.Length == 0)
    {
      throw new InternalServerErrorException("Options.Media.Image.FormatsRequired");
    }

    var formats = new HashSet<EFileFormat>();

    foreach (var name in names)
    {
      var trimmed = name?.Trim() ?? string.Empty;
      var supported = SupportedFormats.FirstOrDefault(format => string.Equals(format, trimmed, StringComparison.OrdinalIgnoreCase));

      if (supported is null)
      {
        throw new InternalServerErrorException($"Options.Media.Image.FormatNotSupported;{trimmed}");
      }

      formats.Add(Enum.Parse<EFileFormat>(supported));
    }

    return formats;
  }

  /// <summary>
  /// Confere a faixa de uma opção numérica.
  /// </summary>
  /// <param name="key">Nome da opção, que vai na mensagem.</param>
  /// <param name="value">Valor informado.</param>
  /// <param name="minimum">Menor valor aceito.</param>
  /// <param name="maximum">Maior valor aceito.</param>
  /// <exception cref="InternalServerErrorException">Quando o valor está fora da faixa.</exception>
  private static void Range(string key, long value, long minimum, long maximum)
  {
    if (value < minimum || value > maximum)
    {
      throw new InternalServerErrorException($"Options.Media.Image.ValueInvalid;{key};{minimum};{maximum}");
    }
  }

  #endregion
}
