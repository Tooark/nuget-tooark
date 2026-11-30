namespace Tooark.Media.Image.Internal;

/// <summary>
/// Plano de uma variante: o tamanho do redimensionamento e o recorte que vem depois dele.
/// </summary>
/// <param name="ResizeWidth">Largura depois do redimensionamento.</param>
/// <param name="ResizeHeight">Altura depois do redimensionamento.</param>
/// <param name="CropX">Início do recorte na horizontal.</param>
/// <param name="CropY">Início do recorte na vertical.</param>
/// <param name="Width">Largura final.</param>
/// <param name="Height">Altura final.</param>
internal readonly record struct ImagePlan(int ResizeWidth, int ResizeHeight, int CropX, int CropY, int Width, int Height)
{
  /// <summary>
  /// Indica se o plano redimensiona a imagem de origem.
  /// </summary>
  /// <param name="width">Largura da origem.</param>
  /// <param name="height">Altura da origem.</param>
  /// <returns>Verdadeiro quando o tamanho muda.</returns>
  internal bool Resizes(int width, int height) => ResizeWidth != width || ResizeHeight != height;

  /// <summary>
  /// Indica se o plano recorta a imagem depois do redimensionamento.
  /// </summary>
  internal bool Crops => Width != ResizeWidth || Height != ResizeHeight;
}

/// <summary>
/// Cálculo do tamanho das variantes, sem ampliar e mantendo a proporção.
/// </summary>
/// <remarks>
/// Fica fora do ImageMagick para que o tamanho de saída seja exato e conferível em teste: o ImageMagick recebe as
/// dimensões já calculadas, sem a interpretação de uma geometria.
/// </remarks>
internal static class ImageGeometry
{
  /// <summary>
  /// Calcula a imagem inteira dentro da caixa, sem corte e sem ampliar.
  /// </summary>
  /// <param name="width">Largura da origem.</param>
  /// <param name="height">Altura da origem.</param>
  /// <param name="maxWidth">Largura máxima, ou nulo para sem limite.</param>
  /// <param name="maxHeight">Altura máxima, ou nulo para sem limite.</param>
  /// <returns>O plano, sem recorte.</returns>
  internal static ImagePlan Inside(int width, int height, int? maxWidth, int? maxHeight)
  {
    // Já cabe: nunca amplia
    if ((maxWidth is null || width <= maxWidth) && (maxHeight is null || height <= maxHeight))
    {
      return new(width, height, 0, 0, width, height);
    }

    // A escala do lado que mais limita
    var scale = Math.Min(
      maxWidth is null ? double.MaxValue : (double)maxWidth.Value / width,
      maxHeight is null ? double.MaxValue : (double)maxHeight.Value / height
    );

    var targetWidth = Math.Clamp((int)Math.Round(width * scale), 1, maxWidth ?? int.MaxValue);
    var targetHeight = Math.Clamp((int)Math.Round(height * scale), 1, maxHeight ?? int.MaxValue);

    return new(targetWidth, targetHeight, 0, 0, targetWidth, targetHeight);
  }

  /// <summary>
  /// Calcula a imagem cobrindo a caixa inteira, com o excesso cortado a partir do centro, sem ampliar.
  /// </summary>
  /// <param name="width">Largura da origem.</param>
  /// <param name="height">Altura da origem.</param>
  /// <param name="boxWidth">Largura da caixa.</param>
  /// <param name="boxHeight">Altura da caixa.</param>
  /// <returns>O plano, com o redimensionamento e o recorte.</returns>
  internal static ImagePlan Cover(int width, int height, int boxWidth, int boxHeight)
  {
    var scale = Math.Max((double)boxWidth / width, (double)boxHeight / height);

    if (scale <= 1)
    {
      // Redimensiona até cobrir a caixa e corta o que sobra, centralizado
      var resizeWidth = Math.Max(boxWidth, (int)Math.Round(width * scale));
      var resizeHeight = Math.Max(boxHeight, (int)Math.Round(height * scale));

      return new(resizeWidth, resizeHeight, (resizeWidth - boxWidth) / 2, (resizeHeight - boxHeight) / 2, boxWidth, boxHeight);
    }

    // Cobrir exigiria ampliar: corta só a maior região com a proporção da caixa, no tamanho original
    int cropWidth;
    int cropHeight;

    if ((long)width * boxHeight > (long)height * boxWidth)
    {
      // A origem é mais larga que a caixa: a altura inteira fica, e as laterais saem
      cropHeight = height;
      cropWidth = Math.Clamp((int)Math.Round((double)height * boxWidth / boxHeight), 1, width);
    }
    else
    {
      // A origem é mais alta que a caixa: a largura inteira fica, e o alto e o baixo saem
      cropWidth = width;
      cropHeight = Math.Clamp((int)Math.Round((double)width * boxHeight / boxWidth), 1, height);
    }

    return new(width, height, (width - cropWidth) / 2, (height - cropHeight) / 2, cropWidth, cropHeight);
  }
}
