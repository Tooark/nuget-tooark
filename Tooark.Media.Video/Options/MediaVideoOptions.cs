using Tooark.Exceptions;
using Tooark.Media.Video.Enums;

namespace Tooark.Media.Video.Options;

/// <summary>
/// Opções do processamento de vídeos: os binários do FFmpeg, os limites da entrada, os contêineres aceitos e a
/// codificação.
/// </summary>
/// <remarks>
/// <para>
/// Lidas da seção <c>Media:Video</c> (<see cref="Section"/>), com a configuração estrita: uma chave desconhecida falha no
/// startup com <c>Options.Configuration.UnknownKey</c>. A <c>Action&lt;MediaVideoOptions&gt;</c> do registro é aplicada
/// por cima da seção. Nenhuma opção é obrigatória.
/// </para>
/// <para>
/// As opções são validadas no registro, sem executar o FFmpeg: um valor fora da faixa falha no startup com
/// <c>Options.Media.Video.ValueInvalid;{chave};{mínimo};{máximo}</c>. A existência dos binários é conferida no primeiro
/// uso, ou antes, pelo <c>EnsureAvailableAsync</c>.
/// </para>
/// </remarks>
public sealed class MediaVideoOptions
{
  #region Section

  /// <summary>
  /// Seção de configuração do processamento de vídeos.
  /// </summary>
  public const string Section = "Media:Video";

  #endregion

  #region Constants

  /// <summary>
  /// Maior <see cref="MaxInputBytes"/> aceito: 1099511627776 bytes (1 TiB).
  /// </summary>
  public const long MaximumInputBytes = 1_099_511_627_776;

  /// <summary>
  /// Maior <see cref="MaxDurationSeconds"/> aceito: 86400 segundos (24 horas).
  /// </summary>
  public const int MaximumDurationSeconds = 86_400;

  /// <summary>
  /// Maior <see cref="MaxWidth"/> e <see cref="MaxHeight"/> aceitos: 16384 pixels.
  /// </summary>
  public const int MaximumDimension = 16_384;

  /// <summary>
  /// Maior <see cref="TimeoutSeconds"/> aceito: 172800 segundos (48 horas).
  /// </summary>
  public const int MaximumTimeoutSeconds = 172_800;

  #endregion

  #region Static Properties

  /// <summary>
  /// Contêineres que o pacote sabe ler: <c>mp4</c>, <c>mov</c>, <c>webm</c> e <c>mkv</c>.
  /// </summary>
  /// <remarks>
  /// É o teto: só os demuxers <c>mov</c> e <c>matroska</c> do FFmpeg são usados, e AVI, MPEG, WMV, FLV, playlists HLS
  /// e listas de concatenação nunca são lidos, mesmo que o FFmpeg saiba ler.
  /// </remarks>
  public static IReadOnlyList<string> SupportedContainers { get; } = ["mp4", "mov", "webm", "mkv"];

  /// <summary>
  /// Presets do libx264 aceitos em <see cref="Preset"/>, do mais rápido ao mais lento.
  /// </summary>
  public static IReadOnlyList<string> SupportedPresets { get; } =
    ["ultrafast", "superfast", "veryfast", "faster", "fast", "medium", "slow", "slower", "veryslow"];

  #endregion

  #region Properties

  /// <summary>
  /// Caminho completo do executável do ffmpeg. Padrão: nenhum, o <c>ffmpeg</c> encontrado no <c>PATH</c>.
  /// </summary>
  /// <remarks>
  /// O pacote não distribui o FFmpeg: a aplicação o instala na máquina ou na imagem do contêiner. Informe o caminho
  /// quando o binário não está no <c>PATH</c>, como <c>/opt/ffmpeg/bin/ffmpeg</c>. Um caminho relativo falha no startup
  /// com <c>Options.Media.Video.PathInvalid;FFmpegPath</c>; um binário que não existe falha no primeiro uso com
  /// <c>Media.Video.BinaryNotFound;ffmpeg</c>.
  /// </remarks>
  public string? FFmpegPath { get; set; }

  /// <summary>
  /// Caminho completo do executável do ffprobe. Padrão: nenhum, o <c>ffprobe</c> encontrado no <c>PATH</c>.
  /// </summary>
  /// <remarks>Vem junto com o ffmpeg nas distribuições. As mesmas regras de <see cref="FFmpegPath"/>.</remarks>
  public string? FFprobePath { get; set; }

  /// <summary>
  /// Tamanho máximo do vídeo, em bytes, de 1 a 1 TiB. Padrão: 4294967296 (4 GiB).
  /// </summary>
  /// <remarks>
  /// Conferido pelo tamanho do arquivo, antes de qualquer processo: um vídeo maior é recusado com
  /// <c>File.SizeExceeded;{limite}</c> (413). 4 GiB cobrem uns 25 minutos de 4K a 30 quadros gravados em HEVC por um
  /// iPhone (cerca de 170 MB por minuto, pela Apple) e bem mais em 1080p.
  /// </remarks>
  public long MaxInputBytes { get; set; } = 4_294_967_296;

  /// <summary>
  /// Duração máxima do vídeo, em segundos, de 1 a 86400. Padrão: 1800 (30 minutos).
  /// </summary>
  /// <remarks>
  /// <para>
  /// Conferida na duração que o contêiner declara: um vídeo mais longo é recusado com
  /// <c>Media.Video.DurationExceeded</c> (422) antes da codificação, que é a etapa cara. Codificar três versões leva
  /// cerca de 1,2 vez a duração do vídeo num i7 e bem mais num contêiner com poucos núcleos.
  /// </para>
  /// <para>
  /// A duração declarada vem do arquivo e pode mentir: a saída também é cortada nela, e sem duração declarada (WebM
  /// gravado pelo navegador), neste limite.
  /// </para>
  /// </remarks>
  public int MaxDurationSeconds { get; set; } = 1_800;

  /// <summary>
  /// Largura máxima de exibição, em pixels, de 1 a 16384. Padrão: 4096.
  /// </summary>
  /// <remarks>
  /// Conferida na análise, já com a rotação: cabe o 4K de celular (3840x2160 deitado ou 2160x3840 em pé) e o 4K de
  /// cinema (4096x2160). Um vídeo maior é recusado com <c>Media.Video.DimensionsExceeded</c> (422).
  /// </remarks>
  public int MaxWidth { get; set; } = 4_096;

  /// <summary>
  /// Altura máxima de exibição, em pixels, de 1 a 16384. Padrão: 4096.
  /// </summary>
  /// <remarks>Conferida como <see cref="MaxWidth"/>.</remarks>
  public int MaxHeight { get; set; } = 4_096;

  /// <summary>
  /// Contêineres aceitos, pelo conteúdo, entre <c>mp4</c>, <c>mov</c>, <c>webm</c> e <c>mkv</c>. Padrão: os quatro.
  /// </summary>
  /// <remarks>
  /// O contêiner é o real, reconhecido pelos bytes: um AVI ou uma playlist chamada <c>video.mp4</c> é recusado com
  /// <c>Media.Video.FormatNotAllowed</c> (415) antes de o FFmpeg ser chamado. A lista informada substitui a padrão; os
  /// nomes não diferenciam maiúsculas. Um nome fora da lista suportada falha no startup com
  /// <c>Options.Media.Video.ContainerNotSupported</c>, e a lista vazia, com <c>Options.Media.Video.ContainersRequired</c>.
  /// </remarks>
  public string[]? AllowedContainers { get; set; }

  /// <summary>
  /// Tempo máximo de cada execução do ffmpeg, em segundos, de 1 a 172800. Padrão: 7200 (duas horas).
  /// </summary>
  /// <remarks>
  /// Passado o tempo, o processo do ffmpeg é encerrado (com os filhos) e o processamento falha com
  /// <c>Media.Video.Timeout</c> (<see cref="Tooark.Exceptions.GatewayTimeoutException"/>, 504), apagando o que já tinha
  /// sido gravado. Duas horas sobram para 30 minutos de vídeo numa máquina lenta; aumente junto com o
  /// <see cref="MaxDurationSeconds"/>.
  /// </remarks>
  public int TimeoutSeconds { get; set; } = 7_200;

  /// <summary>
  /// Tempo máximo da análise com o ffprobe, em segundos, de 1 a 3600. Padrão: 30.
  /// </summary>
  /// <remarks>
  /// A análise lê só o começo do arquivo e leva menos de um segundo; um arquivo feito para travar o ffprobe não segura o
  /// worker além deste tempo (<c>Media.Video.Timeout</c>).
  /// </remarks>
  public int ProbeTimeoutSeconds { get; set; } = 30;

  /// <summary>
  /// Número de threads do ffmpeg, de 0 a 64. Padrão: 0 (o ffmpeg decide, em geral uma por núcleo).
  /// </summary>
  /// <remarks>
  /// Com vários vídeos processados ao mesmo tempo na mesma máquina, um número menor por vídeo evita que eles disputem os
  /// núcleos. Vale para a decodificação e para cada versão codificada.
  /// </remarks>
  public int Threads { get; set; }

  /// <summary>
  /// Duração dos segmentos do HLS, em segundos, de 1 a 30. Padrão: 6.
  /// </summary>
  /// <remarks>
  /// É também o intervalo dos quadros-chave de todas as versões, que ficam alinhados para o player trocar de versão no
  /// limite de um segmento. 6 segundos é a recomendação da Apple: segmentos menores começam a tocar e trocam de versão
  /// mais rápido, com mais arquivos e mais requisições.
  /// </remarks>
  public int SegmentDurationSeconds { get; set; } = 6;

  /// <summary>
  /// Preset do libx264, entre <c>ultrafast</c> e <c>veryslow</c>. Padrão: <c>veryfast</c>.
  /// </summary>
  /// <remarks>
  /// Troca tempo de CPU por tamanho de arquivo: com a mesma qualidade (<see cref="Crf"/>), um preset mais lento gera um
  /// arquivo menor. O <c>veryfast</c> codifica bem mais rápido que o <c>medium</c>, com arquivos um pouco maiores, o que
  /// cabe num worker que processa os envios dos usuários. Um nome fora da lista falha no startup com
  /// <c>Options.Media.Video.PresetNotSupported</c>.
  /// </remarks>
  public string Preset { get; set; } = "veryfast";

  /// <summary>
  /// Qualidade constante do libx264 (CRF), de 16 a 35. Padrão: 23.
  /// </summary>
  /// <remarks>
  /// Menor é melhor e maior: cada 6 pontos dobram ou dividem o tamanho, aproximadamente. Com 23, a perda não aparece
  /// num vídeo assistido no celular. A taxa de bits ainda tem um teto por resolução, para o HLS não ultrapassar a banda
  /// declarada na playlist.
  /// </remarks>
  public int Crf { get; set; } = 23;

  /// <summary>
  /// Quadros por segundo máximos das versões, de 1 a 240. Padrão: 60.
  /// </summary>
  /// <remarks>
  /// Um vídeo com mais quadros, como a câmera lenta de 240 fps do celular, sai com 60: acima disso, o arquivo cresce e
  /// muitos aparelhos não reproduzem o H.264. Um vídeo com menos quadros mantém os dele.
  /// </remarks>
  public int MaxFrameRate { get; set; } = 60;

  #endregion

  #region Validate

  /// <summary>
  /// Valida as opções, falhando no startup quando um valor está fora da faixa.
  /// </summary>
  /// <exception cref="InternalServerErrorException">Quando alguma opção é inválida.</exception>
  public void Validate()
  {
    Path(nameof(FFmpegPath), FFmpegPath);
    Path(nameof(FFprobePath), FFprobePath);
    Range(nameof(MaxInputBytes), MaxInputBytes, 1, MaximumInputBytes);
    Range(nameof(MaxDurationSeconds), MaxDurationSeconds, 1, MaximumDurationSeconds);
    Range(nameof(MaxWidth), MaxWidth, 1, MaximumDimension);
    Range(nameof(MaxHeight), MaxHeight, 1, MaximumDimension);
    Range(nameof(TimeoutSeconds), TimeoutSeconds, 1, MaximumTimeoutSeconds);
    Range(nameof(ProbeTimeoutSeconds), ProbeTimeoutSeconds, 1, 3_600);
    Range(nameof(Threads), Threads, 0, 64);
    Range(nameof(SegmentDurationSeconds), SegmentDurationSeconds, 1, 30);
    Range(nameof(Crf), Crf, 16, 35);
    Range(nameof(MaxFrameRate), MaxFrameRate, 1, 240);

    if (!SupportedPresets.Contains(Preset?.Trim() ?? string.Empty, StringComparer.Ordinal))
    {
      throw new InternalServerErrorException($"Options.Media.Video.PresetNotSupported;{Preset?.Trim()}");
    }

    _ = ResolveContainers();
  }

  /// <summary>
  /// Resolve os contêineres aceitos: os informados, conferidos, ou todos os suportados.
  /// </summary>
  /// <returns>Os contêineres aceitos.</returns>
  /// <exception cref="InternalServerErrorException">Quando um nome não é suportado ou a lista está vazia.</exception>
  internal IReadOnlySet<EVideoContainer> ResolveContainers()
  {
    var names = AllowedContainers ?? [.. SupportedContainers];

    if (names.Length == 0)
    {
      throw new InternalServerErrorException("Options.Media.Video.ContainersRequired");
    }

    var containers = new HashSet<EVideoContainer>();

    foreach (var name in names)
    {
      var trimmed = name?.Trim().ToLowerInvariant() ?? string.Empty;

      containers.Add(trimmed switch
      {
        "mp4" => EVideoContainer.Mp4,
        "mov" => EVideoContainer.QuickTime,
        "webm" => EVideoContainer.WebM,
        "mkv" => EVideoContainer.Matroska,
        _ => throw new InternalServerErrorException($"Options.Media.Video.ContainerNotSupported;{name?.Trim()}"),
      });
    }

    return containers;
  }

  /// <summary>
  /// Confere um caminho de binário: nenhum, ou um caminho completo sem caracteres de controle.
  /// </summary>
  /// <param name="key">Nome da opção, que vai na mensagem.</param>
  /// <param name="value">Valor informado.</param>
  /// <exception cref="InternalServerErrorException">Quando o caminho não é completo.</exception>
  private static void Path(string key, string? value)
  {
    if (value is null)
    {
      return;
    }

    if (!System.IO.Path.IsPathFullyQualified(value) || value.Any(char.IsControl))
    {
      throw new InternalServerErrorException($"Options.Media.Video.PathInvalid;{key}");
    }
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
      throw new InternalServerErrorException($"Options.Media.Video.ValueInvalid;{key};{minimum};{maximum}");
    }
  }

  #endregion
}
