using Microsoft.Extensions.Hosting;
using Tooark.Media.Video.Interfaces;

namespace Tooark.Media.Video.Internal;

/// <summary>
/// Confere o FFmpeg quando o host sobe, para que a falta de um binário, de um codificador ou de um filtro impeça a
/// aplicação de subir, e não apareça só no primeiro vídeo.
/// </summary>
/// <remarks>
/// Registrado pelo <c>AddTooarkMediaVideo</c> com o <c>CheckOnStartup</c> ligado. Uma exceção no <c>StartAsync</c>
/// interrompe a subida do host com a mensagem do Tooark.
/// </remarks>
/// <param name="processor">O serviço de vídeos registrado.</param>
internal sealed class VideoStartupCheck(IVideoProcessor processor) : IHostedService
{
  /// <inheritdoc />
  public Task StartAsync(CancellationToken cancellationToken) => processor.EnsureAvailableAsync(cancellationToken);

  /// <inheritdoc />
  public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
