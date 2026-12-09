using Tooark.Exceptions;
using Tooark.Media.Video.Enums;
using Tooark.Media.Video.Internal;

namespace Tooark.Media.Video.Options;

/// <summary>
/// Opções do processamento de vídeos: os binários do FFmpeg, os limites da entrada, os contêineres aceitos e a
/// codificação.
/// </summary>
/// <remarks>
/// <para>
/// Lidas da seção <c>Media:Video</c> (<see cref="Section"/>), com a configuração estrita: uma chave desconhecida falha no
/// registro com <c>Options.Configuration.UnknownKey</c>. A <c>Action&lt;MediaVideoOptions&gt;</c> do registro é aplicada
/// por cima da seção. Nenhuma opção é obrigatória.
/// </para>
/// <para>
/// As opções finais (a seção, a ação e um <c>services.Configure&lt;MediaVideoOptions&gt;</c> ou <c>PostConfigure</c>
/// à parte) são conferidas no início da aplicação, sem executar o FFmpeg: um valor fora da faixa impede o host de subir
/// com <c>Options.Media.Video.ValueInvalid;{chave};{mínimo};{máximo}</c>. Os binários, os codificadores e os filtros
/// são conferidos quando o host sobe (<see cref="CheckOnStartup"/>), ou no primeiro uso.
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

  /// <summary>
  /// Maior <see cref="ProbeTimeoutSeconds"/> aceito: 3600 segundos (uma hora).
  /// </summary>
  public const int MaximumProbeTimeoutSeconds = 3_600;

  /// <summary>
  /// Maior <see cref="Threads"/> aceito: 64.
  /// </summary>
  public const int MaximumThreads = 64;

  /// <summary>
  /// Maior <see cref="SegmentDurationSeconds"/> aceito: 30 segundos.
  /// </summary>
  public const int MaximumSegmentDurationSeconds = 30;

  /// <summary>
  /// Menor <see cref="Crf"/> e <see cref="HdrCrf"/> aceitos: 16.
  /// </summary>
  public const int MinimumCrf = 16;

  /// <summary>
  /// Maior <see cref="Crf"/> e <see cref="HdrCrf"/> aceitos: 35.
  /// </summary>
  public const int MaximumCrf = 35;

  /// <summary>
  /// Maior <see cref="MaxFrameRate"/> aceito: 240 quadros por segundo.
  /// </summary>
  public const int MaximumFrameRate = 240;

  /// <summary>
  /// Prefixo das chaves de mensagem das opções.
  /// </summary>
  private const string MessagePrefix = "Options.Media.Video";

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
  /// Presets do libx264 (e do libx265 na série HDR) aceitos em <see cref="Preset"/>, do mais rápido ao mais lento.
  /// </summary>
  public static IReadOnlyList<string> SupportedPresets { get; } =
    ["ultrafast", "superfast", "veryfast", "faster", "fast", "medium", "slow", "slower", "veryslow"];

  /// <summary>
  /// Codecs de vídeo que o pacote sabe ler: <c>h264</c>, <c>hevc</c>, <c>vp8</c>, <c>vp9</c>, <c>av1</c>, <c>mpeg4</c> e
  /// <c>prores</c>.
  /// </summary>
  /// <remarks>
  /// É o teto de <see cref="AllowedVideoCodecs"/>: cobre o que celulares, câmeras, navegadores e editores gravam, e
  /// nenhum outro decodificador de vídeo do FFmpeg abre o arquivo.
  /// </remarks>
  public static IReadOnlyList<string> SupportedVideoCodecs { get; } = ["h264", "hevc", "vp8", "vp9", "av1", "mpeg4", "prores"];

  /// <summary>
  /// Codecs de áudio que o pacote sabe ler: <c>aac</c>, <c>mp3</c>, <c>opus</c>, <c>vorbis</c>, <c>flac</c>,
  /// <c>alac</c>, <c>ac3</c>, <c>eac3</c> e <c>pcm</c> (PCM sem compressão, inteiro ou ponto flutuante).
  /// </summary>
  /// <remarks>É o teto de <see cref="AllowedAudioCodecs"/>, como <see cref="SupportedVideoCodecs"/>.</remarks>
  public static IReadOnlyList<string> SupportedAudioCodecs { get; } =
    ["aac", "mp3", "opus", "vorbis", "flac", "alac", "ac3", "eac3", "pcm"];

  #endregion

  #region Private Fields

  /// <summary>
  /// O contêiner de cada nome de <see cref="SupportedContainers"/>.
  /// </summary>
  private static readonly Dictionary<string, EVideoContainer> Containers = new(StringComparer.Ordinal)
  {
    ["mp4"] = EVideoContainer.Mp4,
    ["mov"] = EVideoContainer.QuickTime,
    ["webm"] = EVideoContainer.WebM,
    ["mkv"] = EVideoContainer.Matroska,
  };

  #endregion

  #region Properties

  /// <summary>
  /// Caminho completo do executável do ffmpeg. Padrão: nenhum, o <c>ffmpeg</c> encontrado no <c>PATH</c>.
  /// </summary>
  /// <remarks>
  /// O pacote não distribui o FFmpeg: a aplicação o instala na máquina ou na imagem do contêiner. Informe o caminho
  /// quando o binário não está no <c>PATH</c>, como <c>/opt/ffmpeg/bin/ffmpeg</c>. Um caminho relativo falha no startup
  /// com <c>Options.Media.Video.PathInvalid;FFmpegPath</c>; um binário que não existe falha com
  /// <c>Media.Video.BinaryNotFound;ffmpeg</c> quando o host sobe (<see cref="CheckOnStartup"/>), ou no primeiro uso.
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
  /// Codecs de vídeo aceitos na entrada, entre os de <see cref="SupportedVideoCodecs"/>. Padrão: os sete.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Dentro de um contêiner aceito, o vídeo ainda pode estar em qualquer codec que o FFmpeg conheça, e cada decodificador
  /// é código a mais lendo um arquivo que veio de fora. Só os decodificadores destes codecs (e dos de
  /// <see cref="AllowedAudioCodecs"/>) abrem o arquivo, inclusive na análise: um vídeo em outro codec é recusado com
  /// <c>Media.Video.CodecNotAllowed;{codec}</c> (415) antes da codificação.
  /// </para>
  /// <para>
  /// A análise abre todos os fluxos do arquivo, e não só o vídeo e o áudio que viram as versões: uma legenda, uma capa
  /// embutida ou um segundo áudio em codec fora das listas também recusa o arquivo, com o nome do decodificador. Uma
  /// trilha de dados sem decodificador (o timecode das câmeras) não conta.
  /// </para>
  /// <para>
  /// A lista informada substitui a padrão; os nomes não diferenciam maiúsculas. Um nome fora da lista suportada falha
  /// no startup com <c>Options.Media.Video.CodecNotSupported</c>, e a lista vazia, com
  /// <c>Options.Media.Video.CodecsRequired</c>.
  /// </para>
  /// </remarks>
  public string[]? AllowedVideoCodecs { get; set; }

  /// <summary>
  /// Codecs de áudio aceitos na entrada, entre os de <see cref="SupportedAudioCodecs"/>. Padrão: os nove.
  /// </summary>
  /// <remarks>
  /// As mesmas regras de <see cref="AllowedVideoCodecs"/>. O vídeo sem áudio passa com qualquer lista; o áudio aceito é
  /// convertido para AAC nas versões.
  /// </remarks>
  public string[]? AllowedAudioCodecs { get; set; }

  /// <summary>
  /// Tempo máximo de cada execução do ffmpeg, em segundos, de 1 a 172800. Padrão: 7200 (duas horas).
  /// </summary>
  /// <remarks>
  /// Passado o tempo, o processo do ffmpeg é encerrado (com os filhos) e o processamento falha com
  /// <c>Media.Video.Timeout</c> (<see cref="Tooark.Exceptions.GatewayTimeoutException"/>, 504), apagando o que já tinha
  /// sido gravado. Vale para cada execução: com a série HDR, a SDR e a HDR têm o limite cada uma. Duas horas cobrem
  /// com folga 30 minutos de 1080p no H.264; a série HDR e um original em 4K levam bem mais. Meça na máquina do worker e
  /// aumente junto com o <see cref="MaxDurationSeconds"/>.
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
  /// Preset do libx264, e do libx265 na série HDR, entre <c>ultrafast</c> e <c>veryslow</c>. Padrão: <c>veryfast</c>.
  /// </summary>
  /// <remarks>
  /// Troca tempo de CPU por tamanho de arquivo: com a mesma qualidade (<see cref="Crf"/>), um preset mais lento gera um
  /// arquivo menor. O <c>veryfast</c> codifica bem mais rápido que o <c>medium</c>, com arquivos um pouco maiores, o que
  /// cabe num worker que processa os envios dos usuários. O nome não diferencia maiúsculas (<c>VeryFast</c> vale
  /// <c>veryfast</c>), e um nome fora da lista falha no startup com <c>Options.Media.Video.PresetNotSupported</c>.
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

  /// <summary>
  /// Entrega o HDR de um vídeo gravado em HDR, numa série de versões em HEVC (H.265) de 10 bits. Padrão: false.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Desligado, um vídeo em HDR (PQ ou HLG, como os do iPhone e da maioria dos Android recentes) tem os tons convertidos
  /// para SDR e sai em H.264 como os demais: sem a conversão, as cores sairiam lavadas. É a saída que toca em qualquer
  /// tela.
  /// </para>
  /// <para>
  /// Ligado, o vídeo em HDR sai também numa série HDR, com a transferência do original (PQ ou HLG), as cores BT.2020 e o
  /// HEVC Main 10 com a tag <c>hvc1</c>: versões <c>1080p-hdr</c>, <c>720p-hdr</c> e assim por diante, no mesmo HLS
  /// (com <c>VIDEO-RANGE</c> e <c>CODECS</c> na playlist principal, para o player escolher a que consegue tocar) e em
  /// MP4. A série SDR continua junto, salvo com <see cref="HdrSdrFallback"/> desligado. O vídeo em SDR sai só em SDR,
  /// porque não tem HDR para entregar, e o pôster é sempre SDR. O Dolby Vision não passa: sai o HDR de base dele.
  /// </para>
  /// <para>
  /// A série HDR é codificada numa execução própria do ffmpeg, que leva cerca de duas vezes o tempo da SDR, e exige
  /// o codificador <c>libx265</c> no FFmpeg instalado (conferido como os demais, no startup ou no primeiro uso).
  /// </para>
  /// </remarks>
  public bool HdrOutput { get; set; }

  /// <summary>
  /// Mantém a série SDR junto da série HDR quando <see cref="HdrOutput"/> está ligado. Padrão: true.
  /// </summary>
  /// <remarks>
  /// Com true, o vídeo em HDR sai nas duas séries, e o player que não toca HEVC em HDR (um navegador num computador sem
  /// decodificação de HEVC por hardware, por exemplo) fica com a SDR. Com false, sai só a série HDR, e esse player fica
  /// sem vídeo. Sem o <see cref="HdrOutput"/>, não tem efeito.
  /// </remarks>
  public bool HdrSdrFallback { get; set; } = true;

  /// <summary>
  /// Qualidade constante do libx265 (CRF) na série HDR, de 16 a 35. Padrão: 28.
  /// </summary>
  /// <remarks>
  /// Menor é melhor e maior, como no <see cref="Crf"/>. O HEVC chega à mesma qualidade com menos bits, e 28 no libx265
  /// fica perto de 23 no libx264. A série HDR usa o mesmo <see cref="Preset"/> e o mesmo teto de taxa de bits por
  /// resolução da SDR.
  /// </remarks>
  public int HdrCrf { get; set; } = 28;

  /// <summary>
  /// Confere o FFmpeg no startup da aplicação. Padrão: true.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Com true, o registro adiciona um serviço hospedado (<c>IHostedService</c>) que chama o
  /// <see cref="Interfaces.IVideoProcessor.EnsureAvailableAsync"/> quando o host sobe: sem o ffmpeg e o ffprobe, sem os
  /// codificadores <c>libx264</c> e <c>aac</c>, sem os filtros <c>zscale</c> e <c>tonemap</c> (da conversão do HDR) ou,
  /// com o <see cref="HdrOutput"/>, sem o <c>libx265</c>, a aplicação não sobe. Toda aplicação que registra o pacote
  /// precisa do FFmpeg completo, inclusive uma API que só chama o <c>ProbeAsync</c>.
  /// </para>
  /// <para>
  /// Desligue numa aplicação que registra o pacote mas não processa vídeo: a conferência fica para o primeiro uso, como
  /// numa aplicação sem host genérico, em que o serviço hospedado não roda.
  /// </para>
  /// </remarks>
  public bool CheckOnStartup { get; set; } = true;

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
    OptionsGuard.Range(MessagePrefix, nameof(MaxInputBytes), MaxInputBytes, 1, MaximumInputBytes);
    OptionsGuard.Range(MessagePrefix, nameof(MaxDurationSeconds), MaxDurationSeconds, 1, MaximumDurationSeconds);
    OptionsGuard.Range(MessagePrefix, nameof(MaxWidth), MaxWidth, 1, MaximumDimension);
    OptionsGuard.Range(MessagePrefix, nameof(MaxHeight), MaxHeight, 1, MaximumDimension);
    OptionsGuard.Range(MessagePrefix, nameof(TimeoutSeconds), TimeoutSeconds, 1, MaximumTimeoutSeconds);
    OptionsGuard.Range(MessagePrefix, nameof(ProbeTimeoutSeconds), ProbeTimeoutSeconds, 1, MaximumProbeTimeoutSeconds);
    OptionsGuard.Range(MessagePrefix, nameof(Threads), Threads, 0, MaximumThreads);
    OptionsGuard.Range(MessagePrefix, nameof(SegmentDurationSeconds), SegmentDurationSeconds, 1, MaximumSegmentDurationSeconds);
    OptionsGuard.Range(MessagePrefix, nameof(Crf), Crf, MinimumCrf, MaximumCrf);
    OptionsGuard.Range(MessagePrefix, nameof(MaxFrameRate), MaxFrameRate, 1, MaximumFrameRate);
    OptionsGuard.Range(MessagePrefix, nameof(HdrCrf), HdrCrf, MinimumCrf, MaximumCrf);

    _ = ResolvePreset();
    _ = ResolveContainers();
    _ = ResolveCodecs();
  }

  /// <summary>
  /// Resolve o preset: o informado, sem diferenciar maiúsculas, na forma que o libx264 e o libx265 aceitam.
  /// </summary>
  /// <returns>O preset, em minúsculas.</returns>
  /// <exception cref="InternalServerErrorException">Quando o nome não é um dos presets suportados.</exception>
  internal string ResolvePreset()
  {
    return OptionsGuard.Resolve(Preset, SupportedPresets, $"{MessagePrefix}.PresetNotSupported");
  }

  /// <summary>
  /// Resolve os codecs aceitos: os informados, conferidos, ou todos os suportados.
  /// </summary>
  /// <returns>A política dos codecs, com a lista de decodificadores.</returns>
  /// <exception cref="InternalServerErrorException">Quando um nome não é suportado ou uma lista está vazia.</exception>
  internal CodecPolicy ResolveCodecs()
  {
    return new CodecPolicy(
      Codecs(nameof(AllowedVideoCodecs), AllowedVideoCodecs, SupportedVideoCodecs),
      Codecs(nameof(AllowedAudioCodecs), AllowedAudioCodecs, SupportedAudioCodecs)
    );
  }

  /// <summary>
  /// Confere uma lista de codecs: os informados, em minúsculas e dentro dos suportados, ou todos.
  /// </summary>
  /// <param name="key">Nome da opção, que vai na mensagem.</param>
  /// <param name="names">Os nomes informados, ou nulo.</param>
  /// <param name="supported">Os codecs suportados.</param>
  /// <returns>Os codecs aceitos.</returns>
  /// <exception cref="InternalServerErrorException">Quando um nome não é suportado ou a lista está vazia.</exception>
  private static HashSet<string> Codecs(string key, string[]? names, IReadOnlyList<string> supported)
  {
    if (names is null)
    {
      return new HashSet<string>(supported, StringComparer.Ordinal);
    }

    var codecs = OptionsGuard.Resolve(
      names,
      supported,
      $"{MessagePrefix}.CodecsRequired;{key}",
      $"{MessagePrefix}.CodecNotSupported"
    );

    return new HashSet<string>(codecs, StringComparer.Ordinal);
  }

  /// <summary>
  /// Resolve os contêineres aceitos: os informados, conferidos, ou todos os suportados.
  /// </summary>
  /// <returns>Os contêineres aceitos.</returns>
  /// <exception cref="InternalServerErrorException">Quando um nome não é suportado ou a lista está vazia.</exception>
  internal IReadOnlySet<EVideoContainer> ResolveContainers()
  {
    var names = OptionsGuard.Resolve(
      AllowedContainers ?? [.. SupportedContainers],
      SupportedContainers,
      $"{MessagePrefix}.ContainersRequired",
      $"{MessagePrefix}.ContainerNotSupported"
    );

    return names.Select(name => Containers[name]).ToHashSet();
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
      throw new InternalServerErrorException($"{MessagePrefix}.PathInvalid;{key}");
    }
  }

  #endregion
}
