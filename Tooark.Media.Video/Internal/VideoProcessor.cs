using System.Globalization;
using System.Text;
using Microsoft.Extensions.Options;
using Tooark.Exceptions;
using Tooark.Media.Video.Enums;
using Tooark.Media.Video.Interfaces;
using Tooark.Media.Video.Options;
using Tooark.Utils;
using Tooark.Utils.Enums;
using Tooark.Utils.Messages;

namespace Tooark.Media.Video.Internal;

/// <summary>
/// Implementação do <see cref="IVideoProcessor"/> sobre o ffmpeg e o ffprobe.
/// </summary>
internal sealed class VideoProcessor : IVideoProcessor
{
  #region Constants

  /// <summary>
  /// Pasta de trabalho dos MP4 quando só o HLS é pedido, apagada no fim.
  /// </summary>
  internal const string WorkFolder = ".tooark-work";

  /// <summary>
  /// Tentativas de apagar a pasta de trabalho.
  /// </summary>
  private const int WorkFolderAttempts = 3;

  /// <summary>
  /// Pausa entre as tentativas de apagar a pasta de trabalho.
  /// </summary>
  private static readonly TimeSpan WorkFolderRetryDelay = TimeSpan.FromMilliseconds(200);

  /// <summary>
  /// Pasta do HLS dentro da saída.
  /// </summary>
  internal const string HlsFolder = "hls";

  /// <summary>
  /// Maior saída do ffprobe aceita, em caracteres: um arquivo com milhares de fluxos não ocupa memória sem limite.
  /// </summary>
  internal const int MaxProbeOutput = 4 * 1024 * 1024;

  #endregion

  #region Private Fields

  /// <summary>
  /// Opções do processamento.
  /// </summary>
  private readonly MediaVideoOptions _options;

  /// <summary>
  /// Contêineres aceitos, já resolvidos.
  /// </summary>
  private readonly IReadOnlySet<EVideoContainer> _containers;

  /// <summary>
  /// Codecs aceitos e decodificadores liberados, já resolvidos.
  /// </summary>
  private readonly CodecPolicy _codecs;

  /// <summary>
  /// Executor dos processos.
  /// </summary>
  private readonly ProcessRunner _runner;

  /// <summary>
  /// Os binários, conferidos no primeiro uso.
  /// </summary>
  private readonly FFmpegTools _tools;

  #endregion

  #region Constructors

  /// <summary>
  /// Cria o serviço com as opções.
  /// </summary>
  /// <param name="options">Opções do processamento.</param>
  /// <exception cref="InternalServerErrorException">Quando as opções são inválidas.</exception>
  public VideoProcessor(IOptions<MediaVideoOptions> options)
  {
    _options = options.Value;
    _options.Validate();
    _containers = _options.ResolveContainers();
    _codecs = _options.ResolveCodecs();
    _runner = new ProcessRunner();
    _tools = new FFmpegTools(_options, _runner);
  }

  #endregion

  #region Methods

  /// <inheritdoc />
  public async Task EnsureAvailableAsync(CancellationToken cancellationToken = default)
  {
    await _tools.GetAsync(cancellationToken).ConfigureAwait(false);
  }

  /// <inheritdoc />
  public async Task<VideoInfo> ProbeAsync(string inputPath, CancellationToken cancellationToken = default)
  {
    var input = ValidateInput(inputPath);
    var container = DetectContainer(input);
    var tools = await _tools.GetAsync(cancellationToken).ConfigureAwait(false);
    var (info, _, _) = await ProbeCoreAsync(tools, input, container, cancellationToken).ConfigureAwait(false);

    return info;
  }

  /// <inheritdoc />
  public async Task<VideoProcessResult> ProcessAsync(
    string inputPath,
    string outputDirectory,
    VideoProcessRequest? request = null,
    IProgress<VideoProgress>? progress = null,
    CancellationToken cancellationToken = default
  )
  {
    ArgumentNullException.ThrowIfNull(inputPath);
    ArgumentNullException.ThrowIfNull(outputDirectory);

    request ??= new VideoProcessRequest();
    ValidateRequest(request);

    // Os dois caminhos são conferidos antes de abrir o arquivo e de executar o FFmpeg; a pasta de saída só é criada
    // depois da análise
    var input = ValidateInput(inputPath);
    var output = ValidateOutput(outputDirectory);
    var container = DetectContainer(input);
    var tools = await _tools.GetAsync(cancellationToken).ConfigureAwait(false);

    if (request.Poster == EVideoPoster.WebP)
    {
      tools.Require("libwebp");
    }

    var (info, color, stream) = await ProbeCoreAsync(tools, input, container, cancellationToken).ConfigureAwait(false);
    var plans = RenditionPlanner.Plan(info.Width, info.Height, info.FrameRate, request.Resolutions, _options.MaxFrameRate);

    // O vídeo em HDR sai também numa série HDR com o HdrOutput, e a série SDR fica, salvo sem o HdrSdrFallback
    var hdr = _options.HdrOutput && color.DynamicRange != EVideoDynamicRange.Sdr;
    var series = new List<IReadOnlyList<RenditionPlan>>();

    if (!hdr || _options.HdrSdrFallback)
    {
      series.Add(plans);
    }

    if (hdr)
    {
      series.Add([.. plans.Select(plan => plan with { Name = $"{plan.Name}-hdr", DynamicRange = color.DynamicRange })]);
    }

    // A pasta só é criada depois das conferências: um vídeo recusado não deixa pasta nenhuma
    var created = CreateOutput(output);

    try
    {
      return await RunAsync(tools, input, container, info, color, stream, series, request, output, progress, cancellationToken).ConfigureAwait(false);
    }
    catch
    {
      // Nada pela metade: o que foi gravado sai, inclusive num cancelamento
      Clean(output, created);

      throw;
    }
  }

  #endregion

  #region Private Methods

  /// <summary>
  /// Codifica cada série, empacota e gera o pôster.
  /// </summary>
  private async Task<VideoProcessResult> RunAsync(
    FFmpegToolSet tools,
    string input,
    EVideoContainer container,
    VideoInfo info,
    VideoColor color,
    string stream,
    IReadOnlyList<IReadOnlyList<RenditionPlan>> series,
    VideoProcessRequest request,
    string output,
    IProgress<VideoProgress>? progress,
    CancellationToken cancellationToken
  )
  {
    var timeout = TimeSpan.FromSeconds(_options.TimeoutSeconds);

    // A duração declarada vem do arquivo: a saída é cortada nela, e sem ela, no limite das opções
    var limit = info.Duration ?? TimeSpan.FromSeconds(_options.MaxDurationSeconds);

    // Os MP4 ficam na saída quando pedidos; senão, numa pasta de trabalho só até o HLS ser montado
    var mp4Folder = request.Mp4 ? string.Empty : WorkFolder;
    var plans = series.SelectMany(plan => plan).ToList();
    var mp4Paths = plans.Select(plan => Relative(mp4Folder, $"{plan.Name}.mp4")).ToList();

    if (!request.Mp4)
    {
      Directory.CreateDirectory(Path.Combine(output, WorkFolder));
    }

    Notify(progress, new VideoProgress(EVideoStage.Encoding, info.Duration is null ? null : 0, TimeSpan.Zero));

    // Uma execução do ffmpeg por série: os codificadores das duas no mesmo processo disputam os núcleos
    var first = 0;

    for (var pass = 0; pass < series.Count; pass++)
    {
      var current = pass;
      var furthest = TimeSpan.Zero;
      var paths = mp4Paths.GetRange(first, series[pass].Count);

      await RunFFmpegAsync(
        tools.FFmpeg,
        FFmpegArguments.Encode(input, container, series[pass], paths, _options, limit, _codecs.Whitelist, color, stream),
        output,
        timeout,
        line => ReportEncoding(line, info.Duration, progress, current, series.Count, ref furthest),
        cancellationToken
      ).ConfigureAwait(false);

      first += series[pass].Count;
    }

    string? master = null;

    if (request.Hls)
    {
      Notify(progress, new VideoProgress(EVideoStage.Packaging, 0, limit));

      var hls = Path.Combine(output, HlsFolder);
      Directory.CreateDirectory(hls);

      // A partir de hls/, os MP4 ficam na pasta de cima
      var inputs = mp4Paths.Select(path => $"../{path}").ToList();

      await RunFFmpegAsync(
        tools.FFmpeg,
        FFmpegArguments.Package(plans, inputs, info.HasAudio, _options.SegmentDurationSeconds),
        hls,
        timeout,
        null,
        cancellationToken
      ).ConfigureAwait(false);

      master = $"{HlsFolder}/master.m3u8";
      Annotate(Path.Combine(output, master), plans, mp4Paths.Select(path => Path.Combine(output, path)).ToList(), info.HasAudio);
    }

    VideoPoster? poster = null;

    if (request.Poster != EVideoPoster.None)
    {
      Notify(progress, new VideoProgress(EVideoStage.Poster, 0, limit));

      var name = request.Poster == EVideoPoster.Jpeg ? "poster.jpg" : "poster.webp";
      var largest = plans[0];
      var position = PosterPosition(request.PosterPosition, info.Duration);

      Task RunPosterAsync(TimeSpan at) => RunFFmpegAsync(
        tools.FFmpeg,
        FFmpegArguments.Poster(input, container, at, largest.Width, largest.Height, request.Poster, name, _codecs.Whitelist, color, stream),
        output,
        timeout,
        null,
        cancellationToken
      );

      await RunPosterAsync(position).ConfigureAwait(false);

      // Sem duração declarada, nada limita o momento pedido, e um momento depois do fim gera um arquivo vazio, com o
      // ffmpeg terminando sem erro: o pôster volta para o início
      if (!HasContent(Path.Combine(output, name)) && position > TimeSpan.Zero)
      {
        await RunPosterAsync(TimeSpan.Zero).ConfigureAwait(false);
      }

      if (!HasContent(Path.Combine(output, name)))
      {
        throw new InternalServerErrorException("Media.Video.ProcessingFailed");
      }

      poster = new VideoPoster { Path = name, Format = request.Poster, Width = largest.Width, Height = largest.Height };
    }

    if (!request.Mp4)
    {
      await RemoveWorkFolderAsync(Path.Combine(output, WorkFolder)).ConfigureAwait(false);
    }

    Notify(progress, new VideoProgress(EVideoStage.Completed, 100, limit));

    return new VideoProcessResult
    {
      Source = info,
      OutputDirectory = output,
      Renditions =
      [
        .. plans.Select(plan => new VideoRendition
        {
          Name = plan.Name,
          Width = plan.Width,
          Height = plan.Height,
          MaxBitrateKbps = plan.MaxBitrateKbps,
          DynamicRange = plan.DynamicRange,
          VideoCodec = plan.Hdr ? "hevc" : "h264",
          Mp4 = request.Mp4 ? $"{plan.Name}.mp4" : null,
          HlsPlaylist = request.Hls ? $"{HlsFolder}/{plan.Name}/index.m3u8" : null,
        }),
      ],
      HlsMasterPlaylist = master,
      Poster = poster,
      Files = ListFiles(output),
    };
  }

  /// <summary>
  /// Analisa o vídeo com o ffprobe e confere os codecs, o fluxo de vídeo, as dimensões e a duração.
  /// </summary>
  /// <returns>A análise, as cores do fluxo de vídeo e o fluxo escolhido, para o ffmpeg.</returns>
  private async Task<(VideoInfo Info, VideoColor Color, string Stream)> ProbeCoreAsync(FFmpegToolSet tools, string input, EVideoContainer container, CancellationToken cancellationToken)
  {
    var json = new StringBuilder();
    var truncated = false;
    ProbeData? data = null;

    try
    {
      await _runner.RunAsync(
        tools.FFprobe,
        FFmpegArguments.Probe(input, container, _codecs.Whitelist),
        null,
        TimeSpan.FromSeconds(_options.ProbeTimeoutSeconds),
        line =>
        {
          // Uma saída enorme não é de um vídeo comum: o excesso é descartado, e a análise, recusada
          if (json.Length + line.Length > MaxProbeOutput)
          {
            truncated = true;
          }
          else
          {
            json.AppendLine(line);
          }
        },
        cancellationToken
      ).ConfigureAwait(false);
    }
    catch (FFmpegProcessException exception)
    {
      // Um fluxo num codec fora da lista: o ffprobe não abre o decodificador e falha, com ele na saída de erro
      if (CodecPolicy.Refused(exception.Message) is { } refused)
      {
        throw new UnsupportedMediaTypeException($"Media.Video.CodecNotAllowed;{refused}", exception);
      }

      throw new UnprocessableEntityException("Media.Video.Invalid", exception);
    }
    catch (FFmpegTimeoutException exception)
    {
      // O tempo esgotado não diz se a causa passa (máquina ocupada) ou é do arquivo: quem chama decide se tenta de novo
      throw new GatewayTimeoutException($"Media.Video.Timeout;{_options.ProbeTimeoutSeconds}", exception);
    }
    catch (FFmpegStartException exception)
    {
      throw new InternalServerErrorException("Media.Video.BinaryNotFound;ffprobe", exception);
    }

    var outcome = truncated ? ProbeOutcome.Unreadable : FFprobeParser.Parse(json.ToString(), out data);

    if (outcome != ProbeOutcome.Video)
    {
      throw new UnprocessableEntityException(outcome == ProbeOutcome.NoVideo ? "Media.Video.NoVideoStream" : "Media.Video.Invalid");
    }

    var probe = data!;

    // Um codec sem decodificador no FFmpeg instalado passa pela análise sem ser aberto: a lista vale também pelo nome
    if (!_codecs.AllowsVideo(probe.VideoCodec))
    {
      throw new UnsupportedMediaTypeException($"Media.Video.CodecNotAllowed;{probe.VideoCodec}");
    }

    if (probe.AudioCodec is { } audio && !_codecs.AllowsAudio(audio))
    {
      throw new UnsupportedMediaTypeException($"Media.Video.CodecNotAllowed;{audio}");
    }

    if (probe.DisplayWidth > _options.MaxWidth || probe.DisplayHeight > _options.MaxHeight)
    {
      throw new UnprocessableEntityException(
        $"Media.Video.DimensionsExceeded;{probe.DisplayWidth};{probe.DisplayHeight};{_options.MaxWidth};{_options.MaxHeight}"
      );
    }

    var duration = probe.Duration is { } declared && declared > TimeSpan.Zero ? declared : (TimeSpan?)null;

    if (duration?.TotalSeconds > _options.MaxDurationSeconds)
    {
      throw new UnprocessableEntityException(
        $"Media.Video.DurationExceeded;{Math.Ceiling(duration.Value.TotalSeconds).ToString(CultureInfo.InvariantCulture)};{_options.MaxDurationSeconds}"
      );
    }

    var color = probe.Color;

    var info = new VideoInfo
    {
      Container = container,
      Duration = duration,
      Width = probe.DisplayWidth,
      Height = probe.DisplayHeight,
      Rotation = probe.Rotation,
      VideoCodec = probe.VideoCodec,
      AudioCodec = probe.AudioCodec,
      DynamicRange = color.DynamicRange,
      FrameRate = probe.FrameRate,
      Bitrate = probe.Bitrate,
      Length = new FileInfo(input).Length,
    };

    return (info, color, probe.VideoStream);
  }

  /// <summary>
  /// Completa a playlist principal com a faixa dinâmica de cada versão e o codec das versões em HEVC.
  /// </summary>
  /// <param name="master">O caminho da playlist principal.</param>
  /// <param name="plans">As versões.</param>
  /// <param name="mp4Paths">O caminho completo do MP4 de cada versão, na mesma ordem.</param>
  /// <param name="hasAudio">Se o vídeo tem áudio.</param>
  /// <exception cref="InternalServerErrorException">Quando a playlist ou um MP4 não pode ser lido.</exception>
  private static void Annotate(string master, IReadOnlyList<RenditionPlan> plans, IReadOnlyList<string> mp4Paths, bool hasAudio)
  {
    try
    {
      var ranges = plans.ToDictionary(plan => plan.Name, plan => plan.DynamicRange, StringComparer.Ordinal);
      var codecs = plans
        .Select((plan, index) => (plan, index))
        .Where(item => item.plan.Hdr)
        .ToDictionary(item => item.plan.Name, item => HlsMaster.HevcCodecs(mp4Paths[item.index], hasAudio), StringComparer.Ordinal);

      File.WriteAllText(master, HlsMaster.Annotate(File.ReadAllText(master), ranges, codecs));
    }
    catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
    {
      throw new InternalServerErrorException("Media.Video.ProcessingFailed", exception);
    }
  }

  /// <summary>
  /// Executa o ffmpeg, convertendo as falhas nas chaves de mensagem.
  /// </summary>
  private async Task RunFFmpegAsync(
    string ffmpeg,
    IReadOnlyList<string> arguments,
    string workingDirectory,
    TimeSpan timeout,
    Action<string>? onLine,
    CancellationToken cancellationToken
  )
  {
    try
    {
      await _runner.RunAsync(ffmpeg, arguments, workingDirectory, timeout, onLine, cancellationToken).ConfigureAwait(false);
    }
    catch (FFmpegProcessException exception)
    {
      throw new InternalServerErrorException("Media.Video.ProcessingFailed", exception);
    }
    catch (FFmpegTimeoutException exception)
    {
      throw new GatewayTimeoutException($"Media.Video.Timeout;{_options.TimeoutSeconds}", exception);
    }
    catch (FFmpegStartException exception)
    {
      throw new InternalServerErrorException("Media.Video.BinaryNotFound;ffmpeg", exception);
    }
  }

  /// <summary>
  /// Confere o pedido antes de qualquer leitura.
  /// </summary>
  /// <param name="request">O pedido.</param>
  /// <exception cref="BadRequestException">Quando o pedido é inválido.</exception>
  private static void ValidateRequest(VideoProcessRequest request)
  {
    if (!request.Hls && !request.Mp4)
    {
      throw new BadRequestException("Media.Video.OutputRequired");
    }

    if (request.Resolutions is null || request.Resolutions.Count == 0)
    {
      throw new BadRequestException("Media.Video.ResolutionsRequired");
    }

    if (request.Resolutions.Count > VideoProcessRequest.MaximumResolutions)
    {
      throw new BadRequestException($"Media.Video.ResolutionsTooMany;{VideoProcessRequest.MaximumResolutions}");
    }

    foreach (var resolution in request.Resolutions)
    {
      if (resolution is < VideoProcessRequest.MinimumResolution or > VideoProcessRequest.MaximumResolution)
      {
        throw new BadRequestException(
          $"Media.Video.ResolutionInvalid;{resolution};{VideoProcessRequest.MinimumResolution};{VideoProcessRequest.MaximumResolution}"
        );
      }
    }

    if (!Enum.IsDefined(request.Poster))
    {
      throw new BadRequestException("Media.Video.PosterInvalid");
    }

    if (request.PosterPosition < TimeSpan.Zero)
    {
      throw new BadRequestException("Media.Video.PosterInvalid");
    }
  }

  /// <summary>
  /// Confere o caminho e o tamanho da entrada.
  /// </summary>
  /// <param name="inputPath">O caminho informado.</param>
  /// <returns>O caminho completo.</returns>
  private string ValidateInput(string inputPath)
  {
    ArgumentNullException.ThrowIfNull(inputPath);

    var input = ValidatePath(inputPath);

    if (!File.Exists(input))
    {
      throw new InternalServerErrorException("Media.Video.InputNotFound");
    }

    var length = new FileInfo(input).Length;

    if (length == 0)
    {
      throw new BadRequestException("Media.Video.Empty");
    }

    if (length > _options.MaxInputBytes)
    {
      throw new PayloadTooLargeException($"{UtilErrorMessages.FileSizeExceeded};{_options.MaxInputBytes}");
    }

    return input;
  }

  /// <summary>
  /// Confere um caminho: completo, sem caracteres de controle, normalizado.
  /// </summary>
  /// <param name="path">O caminho informado.</param>
  /// <returns>O caminho completo, normalizado.</returns>
  /// <exception cref="InternalServerErrorException">Quando o caminho é relativo ou tem caracteres de controle.</exception>
  internal static string ValidatePath(string path)
  {
    if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) || path.Any(char.IsControl))
    {
      throw new InternalServerErrorException("Media.Video.PathInvalid");
    }

    return Path.GetFullPath(path);
  }

  /// <summary>
  /// Reconhece o contêiner pela assinatura e confere a lista de aceitos.
  /// </summary>
  /// <param name="input">O caminho completo.</param>
  /// <returns>O contêiner.</returns>
  /// <exception cref="UnsupportedMediaTypeException">Quando o formato real não é um contêiner aceito.</exception>
  private EVideoContainer DetectContainer(string input)
  {
    EFileFormat format;

    using (var stream = new FileStream(input, FileMode.Open, FileAccess.Read, FileShare.Read, 4_096, FileOptions.None))
    {
      format = FileSignature.Detect(stream);
    }

    EVideoContainer? container = format switch
    {
      EFileFormat.Mp4 => EVideoContainer.Mp4,
      EFileFormat.QuickTime => EVideoContainer.QuickTime,
      EFileFormat.WebM => EVideoContainer.WebM,
      EFileFormat.Matroska => EVideoContainer.Matroska,
      _ => null,
    };

    if (container is null || !_containers.Contains(container.Value))
    {
      throw new UnsupportedMediaTypeException($"Media.Video.FormatNotAllowed;{format}");
    }

    return container.Value;
  }

  /// <summary>
  /// Confere a pasta de saída, sem criá-la: um caminho completo que não é um arquivo e, se a pasta já existe, vazia.
  /// </summary>
  /// <param name="outputDirectory">O caminho informado.</param>
  /// <returns>O caminho completo.</returns>
  /// <exception cref="InternalServerErrorException">Quando o caminho é inválido ou a pasta não está vazia.</exception>
  private static string ValidateOutput(string outputDirectory)
  {
    var output = ValidatePath(outputDirectory);

    CheckOutput(output);

    return output;
  }

  /// <summary>
  /// Cria a pasta de saída que não existe, conferindo de novo a que já existe: a análise rodou entre a conferência e
  /// este ponto, e outro processo pode ter gravado na pasta.
  /// </summary>
  /// <param name="output">O caminho completo, já conferido.</param>
  /// <returns>Se a pasta foi criada agora.</returns>
  /// <exception cref="InternalServerErrorException">Quando o caminho virou um arquivo ou a pasta não está mais vazia.</exception>
  internal static bool CreateOutput(string output)
  {
    CheckOutput(output);

    if (Directory.Exists(output))
    {
      return false;
    }

    Directory.CreateDirectory(output);

    return true;
  }

  /// <summary>
  /// Recusa a saída que é um arquivo ou uma pasta com conteúdo.
  /// </summary>
  /// <param name="output">O caminho completo.</param>
  /// <exception cref="InternalServerErrorException">Quando o caminho é um arquivo ou a pasta não está vazia.</exception>
  private static void CheckOutput(string output)
  {
    if (File.Exists(output))
    {
      throw new InternalServerErrorException("Media.Video.PathInvalid");
    }

    // Uma pasta com conteúdo misturaria as versões com o que já estava lá, e a limpeza de uma falha apagaria tudo
    if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
    {
      throw new InternalServerErrorException("Media.Video.OutputDirectoryNotEmpty");
    }
  }

  /// <summary>
  /// Apaga a pasta de trabalho, sem falhar: nesse ponto o resultado já está pronto.
  /// </summary>
  /// <remarks>
  /// Um antivírus ou um indexador pode estar com um MP4 recém-gravado aberto. São algumas tentativas com uma pausa
  /// curta; se a pasta continuar lá, ela fica para a aplicação, e as versões são entregues.
  /// </remarks>
  /// <param name="folder">A pasta de trabalho.</param>
  internal static async Task RemoveWorkFolderAsync(string folder)
  {
    for (var attempt = 1; ; attempt++)
    {
      try
      {
        Directory.Delete(folder, recursive: true);

        return;
      }
      catch (DirectoryNotFoundException)
      {
        return;
      }
      catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
      {
        if (attempt == WorkFolderAttempts)
        {
          return;
        }
      }

      await Task.Delay(WorkFolderRetryDelay).ConfigureAwait(false);
    }
  }

  /// <summary>
  /// Apaga o que foi gravado na pasta de saída, que estava vazia ou não existia.
  /// </summary>
  /// <param name="output">A pasta de saída.</param>
  /// <param name="created">Se a pasta foi criada pelo processamento.</param>
  private static void Clean(string output, bool created)
  {
    try
    {
      if (created)
      {
        Directory.Delete(output, recursive: true);

        return;
      }

      foreach (var directory in Directory.EnumerateDirectories(output))
      {
        Directory.Delete(directory, recursive: true);
      }

      foreach (var file in Directory.EnumerateFiles(output))
      {
        File.Delete(file);
      }
    }
    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
    {
      // A falha original importa mais; o que sobrar fica para a aplicação, que já recebe a exceção
    }
  }

  /// <summary>
  /// Lista os arquivos gerados, com o tipo do conteúdo e o tamanho.
  /// </summary>
  /// <param name="output">A pasta de saída.</param>
  /// <returns>Os arquivos, em ordem.</returns>
  private static IReadOnlyList<VideoOutputFile> ListFiles(string output)
  {
    return
    [
      .. Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories)
        .Select(file => new FileInfo(file))
        .Select(file => new VideoOutputFile
        {
          Path = Path.GetRelativePath(output, file.FullName).Replace('\\', '/'),
          ContentType = ContentType(file.Name),
          Length = file.Length,
        })
        .OrderBy(file => file.Path, StringComparer.Ordinal),
    ];
  }

  /// <summary>
  /// Tipo do conteúdo de um arquivo gerado, pela extensão que o próprio pacote escolheu.
  /// </summary>
  /// <param name="name">O nome do arquivo.</param>
  /// <returns>O tipo do conteúdo.</returns>
  internal static string ContentType(string name) => Path.GetExtension(name).ToLowerInvariant() switch
  {
    ".m3u8" => "application/vnd.apple.mpegurl",
    ".m4s" => "video/iso.segment",
    ".webp" => "image/webp",
    ".jpg" => "image/jpeg",
    _ => "video/mp4",
  };

  /// <summary>
  /// Indica se o arquivo existe e tem conteúdo.
  /// </summary>
  /// <param name="path">O caminho do arquivo.</param>
  /// <returns>Verdadeiro quando o arquivo existe e não está vazio.</returns>
  private static bool HasContent(string path)
  {
    var file = new FileInfo(path);

    return file.Exists && file.Length > 0;
  }

  /// <summary>
  /// Momento do pôster: o pedido, ou 10% da duração, sem passar do último meio segundo.
  /// </summary>
  /// <param name="requested">O momento pedido.</param>
  /// <param name="duration">A duração, quando conhecida.</param>
  /// <returns>O momento.</returns>
  internal static TimeSpan PosterPosition(TimeSpan? requested, TimeSpan? duration)
  {
    var position = requested ?? (duration is { } total ? total * 0.1 : TimeSpan.Zero);

    if (duration is { } length && position > length - TimeSpan.FromSeconds(0.5))
    {
      position = length - TimeSpan.FromSeconds(0.5);
    }

    return position < TimeSpan.Zero ? TimeSpan.Zero : position;
  }

  /// <summary>
  /// Lê uma linha do progresso do ffmpeg e informa o percentual, sem deixar o progresso voltar.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Com a série HDR, a codificação roda em duas execuções, e cada uma ocupa a sua parte do percentual: a primeira vai
  /// de 0 a 50, e a segunda, de 50 a 100.
  /// </para>
  /// <para>
  /// Com várias versões no mesmo processo, o ffmpeg informa a posição ora de uma saída, ora de outra, e ela pode vir
  /// menor que a anterior: uma posição atrás da mais adiantada já informada na execução é descartada.
  /// </para>
  /// </remarks>
  /// <param name="line">A linha, como <c>out_time_us=1500000</c>.</param>
  /// <param name="duration">A duração, quando conhecida.</param>
  /// <param name="progress">Quem recebe o progresso.</param>
  /// <param name="pass">A execução atual, a partir de zero.</param>
  /// <param name="passes">O número de execuções.</param>
  /// <param name="furthest">A posição mais adiantada já informada nesta execução.</param>
  internal static void ReportEncoding(string line, TimeSpan? duration, IProgress<VideoProgress>? progress, int pass, int passes, ref TimeSpan furthest)
  {
    const string Key = "out_time_us=";

    if (progress is null || !line.StartsWith(Key, StringComparison.Ordinal)
      || !long.TryParse(line.AsSpan(Key.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out var microseconds)
      || microseconds < 0)
    {
      return;
    }

    var position = TimeSpan.FromMicroseconds(microseconds);

    if (position < furthest)
    {
      return;
    }

    furthest = position;

    double? percent = duration is { } total && total > TimeSpan.Zero ? (pass + Math.Min(1, position / total)) * 100 / passes : null;

    Notify(progress, new VideoProgress(EVideoStage.Encoding, percent, position));
  }

  /// <summary>
  /// Informa o progresso sem deixar uma falha de quem o recebe interromper o processamento.
  /// </summary>
  /// <remarks>
  /// O progresso é informativo. Uma exceção do <see cref="IProgress{T}.Report"/> (uma gravação no banco que falha, por
  /// exemplo) é ignorada: lançada no meio da leitura da saída do ffmpeg, ela pararia a leitura e deixaria o ffmpeg
  /// bloqueado até o tempo máximo.
  /// </remarks>
  /// <param name="progress">Quem recebe o progresso, ou nulo.</param>
  /// <param name="value">O progresso.</param>
  internal static void Notify(IProgress<VideoProgress>? progress, VideoProgress value)
  {
    try
    {
      progress?.Report(value);
    }
    catch (Exception)
    {
      // Quem recebe o progresso cuida das próprias falhas
    }
  }

  /// <summary>
  /// Monta um caminho relativo com <c>/</c>.
  /// </summary>
  private static string Relative(string folder, string name) => folder.Length == 0 ? name : $"{folder}/{name}";

  #endregion
}
