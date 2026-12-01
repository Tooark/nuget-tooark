using Tooark.Media.Video.Enums;

namespace Tooark.Media.Video.Internal;

/// <summary>
/// Plano de uma versão: o nome, as dimensões pares e o teto da taxa de bits.
/// </summary>
/// <param name="Name">Nome da versão, como <c>720p</c>.</param>
/// <param name="Width">Largura, par.</param>
/// <param name="Height">Altura, par.</param>
/// <param name="MaxBitrateKbps">Teto da taxa de bits do vídeo, em kbit/s.</param>
/// <param name="DynamicRange">A faixa dinâmica da versão: SDR em H.264, ou PQ e HLG na série HDR em HEVC.</param>
internal sealed record RenditionPlan(string Name, int Width, int Height, int MaxBitrateKbps, EVideoDynamicRange DynamicRange = EVideoDynamicRange.Sdr)
{
  /// <summary>
  /// Indica se a versão é da série HDR.
  /// </summary>
  internal bool Hdr => DynamicRange != EVideoDynamicRange.Sdr;
}

/// <summary>
/// Cálculo das versões de um vídeo, sem ampliar, mantendo a proporção e com dimensões pares.
/// </summary>
/// <remarks>
/// Fica fora do FFmpeg para que as dimensões sejam exatas e conferíveis em teste: o ffmpeg recebe <c>scale=W:H</c> já
/// calculado. O H.264 com amostragem 4:2:0 exige largura e altura pares.
/// </remarks>
internal static class RenditionPlanner
{
  #region Constants

  /// <summary>
  /// Bits por pixel por quadro do teto da taxa de bits, a 30 quadros por segundo.
  /// </summary>
  /// <remarks>Dá cerca de 6,2 Mbit/s em 1080p, 2,8 Mbit/s em 720p, 1,2 Mbit/s em 480p e 0,7 Mbit/s em 360p.</remarks>
  internal const double BitsPerPixel = 0.1;

  /// <summary>
  /// Maior fator do teto para vídeos com mais de 30 quadros por segundo.
  /// </summary>
  internal const double MaxFrameRateFactor = 1.5;

  #endregion

  #region Internal Methods

  /// <summary>
  /// Calcula as versões a gerar, da maior para a menor.
  /// </summary>
  /// <param name="width">Largura de exibição do original.</param>
  /// <param name="height">Altura de exibição do original.</param>
  /// <param name="frameRate">Quadros por segundo do original, quando conhecidos.</param>
  /// <param name="resolutions">Resoluções pedidas, pelo lado menor.</param>
  /// <param name="maxFrameRate">Quadros por segundo máximos da saída.</param>
  /// <returns>As versões, sem repetir e nunca acima do original; uma só, no tamanho do original, se todas forem acima.</returns>
  internal static IReadOnlyList<RenditionPlan> Plan(int width, int height, double? frameRate, IReadOnlyList<int> resolutions, int maxFrameRate)
  {
    var shortSide = Math.Min(width, height);
    var longSide = Math.Max(width, height);
    var landscape = width >= height;

    // O lado menor de cada versão, par e nunca acima do original
    var sides = resolutions
      .Select(resolution => Even(resolution))
      .Where(side => side <= shortSide)
      .Distinct()
      .OrderDescending()
      .ToList();

    // Todas acima do original: uma versão só, no tamanho dele (o par logo abaixo, se ele for ímpar)
    if (sides.Count == 0)
    {
      sides.Add(FloorEven(shortSide));
    }

    var fps = Math.Min(frameRate is > 0 ? frameRate.Value : 30, maxFrameRate);

    return
    [
      .. sides.Select(side =>
      {
        // O outro lado na proporção do original, sem passar dele por causa do arredondamento
        var otherSide = Math.Min(Even((double)longSide * side / shortSide), FloorEven(longSide));
        var (w, h) = landscape ? (otherSide, side) : (side, otherSide);

        return new RenditionPlan($"{side}p", w, h, MaxBitrate(w, h, fps));
      }),
    ];
  }

  /// <summary>
  /// Teto da taxa de bits de uma versão.
  /// </summary>
  /// <param name="width">Largura.</param>
  /// <param name="height">Altura.</param>
  /// <param name="frameRate">Quadros por segundo da saída.</param>
  /// <returns>O teto, em kbit/s.</returns>
  internal static int MaxBitrate(int width, int height, double frameRate)
  {
    var factor = Math.Clamp(frameRate / 30, 0.5, MaxFrameRateFactor);

    return (int)Math.Ceiling(width * (double)height * 30 * BitsPerPixel * factor / 1000);
  }

  /// <summary>
  /// Arredonda uma medida para o par mais próximo, no mínimo 2.
  /// </summary>
  /// <param name="value">A medida.</param>
  /// <returns>A medida par.</returns>
  internal static int Even(double value) => Math.Max(2, (int)Math.Round(value / 2, MidpointRounding.AwayFromZero) * 2);

  /// <summary>
  /// Arredonda uma medida para o par logo abaixo, no mínimo 2.
  /// </summary>
  /// <param name="value">A medida.</param>
  /// <returns>A medida par, nunca acima da original.</returns>
  internal static int FloorEven(int value) => Math.Max(2, value - (value % 2));

  #endregion
}
