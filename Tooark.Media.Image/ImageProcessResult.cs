using Tooark.Utils.Enums;

namespace Tooark.Media.Image;

/// <summary>
/// Resultado do processamento de uma imagem: o que se sabe da original e as variantes geradas.
/// </summary>
public sealed class ImageProcessResult
{
  #region Properties

  /// <summary>
  /// Formato real da imagem original, pela assinatura do conteúdo.
  /// </summary>
  public required EFileFormat SourceFormat { get; init; }

  /// <summary>
  /// Largura da imagem original, em pixels, já com a orientação aplicada.
  /// </summary>
  public required int SourceWidth { get; init; }

  /// <summary>
  /// Altura da imagem original, em pixels, já com a orientação aplicada.
  /// </summary>
  public required int SourceHeight { get; init; }

  /// <summary>
  /// Indica se a original era animada. As variantes saem do primeiro quadro.
  /// </summary>
  public required bool SourceAnimated { get; init; }

  /// <summary>
  /// O que se sabe da imagem original, na mesma forma que o <c>ProbeAsync</c> devolve: formato, dimensões de exibição e
  /// animação.
  /// </summary>
  /// <remarks>
  /// Reúne <see cref="SourceFormat"/>, <see cref="SourceWidth"/>, <see cref="SourceHeight"/> e
  /// <see cref="SourceAnimated"/>, como o <c>Source</c> do resultado do vídeo.
  /// </remarks>
  public ImageInfo Source => new()
  {
    Format = SourceFormat,
    Width = SourceWidth,
    Height = SourceHeight,
    Animated = SourceAnimated,
  };

  /// <summary>
  /// Variantes geradas, na ordem do pedido.
  /// </summary>
  public required IReadOnlyList<ImageVariantResult> Variants { get; init; }

  #endregion
}
