using Tooark.Utils.Enums;

namespace Tooark.Media.Image;

/// <summary>
/// O que a leitura do cabeçalho mostra de uma imagem: o formato real, as dimensões de exibição e se é animada.
/// </summary>
public sealed class ImageInfo
{
  #region Properties

  /// <summary>
  /// Formato real, pela assinatura do conteúdo, e não pelo nome.
  /// </summary>
  public required EFileFormat Format { get; init; }

  /// <summary>
  /// Largura de exibição, em pixels, já com a orientação aplicada.
  /// </summary>
  /// <remarks>Uma foto de celular guardada deitada com orientação de retrato tem a largura e a altura trocadas.</remarks>
  public required int Width { get; init; }

  /// <summary>
  /// Altura de exibição, em pixels, já com a orientação aplicada.
  /// </summary>
  public required int Height { get; init; }

  /// <summary>
  /// Indica se a imagem tem mais de um quadro (GIF ou WebP animado).
  /// </summary>
  public required bool Animated { get; init; }

  #endregion
}
