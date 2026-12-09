using Tooark.Exceptions;

namespace Tooark.Media.Video.Interfaces;

/// <summary>
/// Gera as versões de um vídeo enviado por um usuário, chamando o ffmpeg e o ffprobe que a aplicação instala.
/// </summary>
/// <remarks>
/// <para>
/// Um vídeo entra, as versões saem numa pasta: o serviço não depende do storage nem de fila. Guardar o original,
/// enfileirar, enviar a pasta para o storage, marcar como pronto e servir o player fica com a aplicação.
/// </para>
/// <para>
/// O contêiner é conferido pela assinatura antes de qualquer processo, e o ffmpeg só lê o arquivo pelo demuxer desse
/// contêiner, pelo protocolo de arquivo e pelos decodificadores dos codecs aceitos. A codificação ocupa a CPU por
/// minutos: rode num worker, e não na requisição.
/// </para>
/// <para>
/// Falhas chegam como exceções do Tooark. A saída de erro do ffmpeg, que pode citar caminhos do servidor, fica só na
/// exceção interna (<see cref="Exception.InnerException"/>), para o log, e nunca na mensagem.
/// </para>
/// </remarks>
public interface IVideoProcessor
{
  /// <summary>
  /// Confere que o ffmpeg e o ffprobe existem e executam, e que o ffmpeg tem os codificadores e os filtros do pacote.
  /// </summary>
  /// <remarks>
  /// Com o <c>CheckOnStartup</c> das opções ligado (o padrão), roda quando o host sobe; senão, no primeiro uso. Chame
  /// numa verificação de saúde, se quiser. O sucesso fica guardado, e as chamadas seguintes não executam nada. Exige os
  /// codificadores <c>libx264</c> e <c>aac</c>, os filtros <c>zscale</c> e <c>tonemap</c> (da conversão do HDR para SDR)
  /// e, com o <c>HdrOutput</c>, o <c>libx265</c>. O codificador <c>libwebp</c>, do pôster em WebP, é conferido só quando
  /// o pôster em WebP é pedido.
  /// </remarks>
  /// <param name="cancellationToken">Token de cancelamento.</param>
  /// <returns>Uma tarefa concluída quando os binários estão prontos.</returns>
  /// <exception cref="InternalServerErrorException">Quando um binário não existe ou não executa (<c>Media.Video.BinaryNotFound</c>), falta um codificador (<c>Media.Video.EncoderNotAvailable</c>) ou falta um filtro (<c>Media.Video.FilterNotAvailable</c>).</exception>
  Task EnsureAvailableAsync(CancellationToken cancellationToken = default);

  /// <summary>
  /// Analisa um vídeo com o ffprobe, aplicando as conferências do pacote.
  /// </summary>
  /// <remarks>
  /// Confere o caminho, o tamanho, o contêiner pela assinatura e, depois da análise, os codecs, o fluxo de vídeo, as
  /// dimensões e a duração. Leva menos de um segundo e serve para recusar um envio antes de enfileirar a codificação.
  /// </remarks>
  /// <param name="inputPath">Caminho completo do vídeo, num disco local.</param>
  /// <param name="cancellationToken">Token de cancelamento: cancelado, o ffprobe é encerrado.</param>
  /// <returns>O contêiner, a duração, as dimensões de exibição, a rotação, os codecs e a faixa dinâmica.</returns>
  /// <exception cref="BadRequestException">Quando o vídeo está vazio.</exception>
  /// <exception cref="PayloadTooLargeException">Quando o vídeo passa do <c>MaxInputBytes</c> das opções.</exception>
  /// <exception cref="UnsupportedMediaTypeException">Quando o contêiner real não é um dos aceitos (<c>Media.Video.FormatNotAllowed</c>) ou um fluxo está num codec fora das listas (<c>Media.Video.CodecNotAllowed</c>).</exception>
  /// <exception cref="UnprocessableEntityException">Quando o vídeo é ilegível, não tem vídeo ou passa dos limites.</exception>
  /// <exception cref="GatewayTimeoutException">Quando a análise passa do <c>ProbeTimeoutSeconds</c> das opções (<c>Media.Video.Timeout</c>).</exception>
  /// <exception cref="InternalServerErrorException">Quando o caminho é inválido ou não existe, ou o FFmpeg não está disponível.</exception>
  Task<VideoInfo> ProbeAsync(string inputPath, CancellationToken cancellationToken = default);

  /// <summary>
  /// Gera as versões de um vídeo numa pasta: MP4 por resolução, HLS com segmentos CMAF e o pôster.
  /// </summary>
  /// <remarks>
  /// <para>
  /// A pasta de saída precisa estar vazia, ou não existir. Os dois caminhos são conferidos antes de o vídeo ser aberto e
  /// de o FFmpeg rodar; a pasta é criada só depois da análise. A codificação roda num processo do ffmpeg, que
  /// decodifica o original uma vez e codifica cada versão em H.264 e AAC, sem ampliar, já de pé (a rotação é aplicada)
  /// e sem os metadados (o GPS que os celulares gravam). De um original em HDR, os tons são convertidos para SDR. O HLS
  /// é montado em seguida por cópia, sem codificar de novo.
  /// </para>
  /// <para>
  /// Com o <c>HdrOutput</c> das opções, um original em HDR sai também numa série HDR em HEVC, codificada num segundo
  /// processo, no mesmo HLS e em MP4 (<c>1080p-hdr.mp4</c>); a série SDR fica, salvo sem o <c>HdrSdrFallback</c>.
  /// </para>
  /// <para>
  /// Numa falha, num tempo esgotado ou no cancelamento, o processo do ffmpeg é encerrado com os filhos e tudo o que foi
  /// gravado na pasta de saída é apagado: nunca sobra uma versão pela metade que pareça completa.
  /// </para>
  /// </remarks>
  /// <param name="inputPath">Caminho completo do vídeo, num disco local.</param>
  /// <param name="outputDirectory">Caminho completo da pasta de saída, vazia ou inexistente.</param>
  /// <param name="request">As resoluções, as saídas e o pôster. Nulo vale o pedido padrão.</param>
  /// <param name="progress">Recebe o progresso, ou nulo. Uma exceção lançada pelo <c>Report</c> é ignorada.</param>
  /// <param name="cancellationToken">Token de cancelamento: cancelado, o ffmpeg é encerrado e a saída é apagada.</param>
  /// <returns>A análise do original, as versões, o HLS, o pôster e a lista de arquivos.</returns>
  /// <exception cref="BadRequestException">Quando o vídeo está vazio ou o pedido é inválido.</exception>
  /// <exception cref="PayloadTooLargeException">Quando o vídeo passa do <c>MaxInputBytes</c> das opções.</exception>
  /// <exception cref="UnsupportedMediaTypeException">Quando o contêiner real não é um dos aceitos ou um fluxo está num codec fora das listas.</exception>
  /// <exception cref="UnprocessableEntityException">Quando o vídeo é ilegível, não tem vídeo ou passa dos limites.</exception>
  /// <exception cref="GatewayTimeoutException">Quando a análise ou uma execução do ffmpeg passa do tempo das opções (<c>Media.Video.Timeout</c>).</exception>
  /// <exception cref="InternalServerErrorException">Quando um caminho é inválido, a pasta de saída não está vazia, o FFmpeg não está disponível ou a codificação falha.</exception>
  /// <exception cref="OperationCanceledException">Quando o processamento é cancelado.</exception>
  /// <exception cref="ArgumentNullException">Quando um dos caminhos é nulo.</exception>
  Task<VideoProcessResult> ProcessAsync(
    string inputPath,
    string outputDirectory,
    VideoProcessRequest? request = null,
    IProgress<VideoProgress>? progress = null,
    CancellationToken cancellationToken = default
  );
}
