using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Tooark.Media.Video.Interfaces;
using Tooark.Media.Video.Options;

namespace Tooark.Media.Video.Internal;

/// <summary>
/// Confere o FFmpeg quando o host sobe, para que a falta de um binário, de um codificador ou de um filtro impeça a
/// aplicação de subir, e não apareça só no primeiro vídeo.
/// </summary>
/// <remarks>
/// Registrado sempre pelo <c>AddTooarkMediaVideo</c>; só confere com o <c>CheckOnStartup</c> ligado nas opções finais,
/// que um <c>services.Configure&lt;MediaVideoOptions&gt;</c> à parte também alcança. O serviço de vídeos só é criado
/// quando a conferência roda. Uma exceção no <c>StartAsync</c> interrompe a subida do host com a mensagem do Tooark.
/// </remarks>
/// <param name="options">As opções finais do processamento.</param>
/// <param name="services">O provedor de serviços, de onde vem o serviço de vídeos registrado.</param>
internal sealed class VideoStartupCheck(IOptions<MediaVideoOptions> options, IServiceProvider services) : IHostedService
{
  /// <inheritdoc />
  public Task StartAsync(CancellationToken cancellationToken) =>
    options.Value.CheckOnStartup
      ? services.GetRequiredService<IVideoProcessor>().EnsureAvailableAsync(cancellationToken)
      : Task.CompletedTask;

  /// <inheritdoc />
  public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
