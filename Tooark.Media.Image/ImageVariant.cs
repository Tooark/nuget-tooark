using Tooark.Media.Image.Enums;

namespace Tooark.Media.Image;

/// <summary>
/// Pedido de uma variante de imagem: o nome, o formato, o tamanho máximo, o modo de encaixe e a qualidade.
/// </summary>
/// <remarks>
/// A aplicação define as variantes de que precisa, como <c>thumb</c> em 320x320 com <see cref="EImageFit.Cover"/> e
/// <c>large</c> em 1600 de largura com <see cref="EImageFit.Inside"/>. Cada variante sai da mesma imagem decodificada,
/// já girada pela orientação do EXIF, convertida para sRGB e, com o <c>StripMetadata</c> das opções ligado (o padrão),
/// sem metadados.
/// </remarks>
public sealed class ImageVariant
{
  #region Constants

  /// <summary>
  /// Maior largura ou altura aceita numa variante, em pixels: 16384.
  /// </summary>
  public const int MaximumSize = 16_384;

  /// <summary>
  /// Maior número de variantes num pedido: 16.
  /// </summary>
  /// <remarks>Um pedido com mais falha com <c>Media.Image.VariantsTooMany;16</c> (400).</remarks>
  public const int MaximumCount = 16;

  /// <summary>
  /// Maior tamanho do <see cref="Name"/>: 64 caracteres.
  /// </summary>
  public const int MaximumNameLength = 64;

  #endregion

  #region Properties

  /// <summary>
  /// Nome da variante, devolvido no resultado: até <see cref="MaximumNameLength"/> (64) letras, dígitos, <c>.</c>,
  /// <c>-</c> ou <c>_</c>, único no pedido.
  /// </summary>
  /// <remarks>Serve para a aplicação montar a chave do arquivo, como <c>fotos/123/thumb.webp</c>.</remarks>
  public required string Name { get; init; }

  /// <summary>
  /// Formato de saída. Padrão: <see cref="EImageFormat.WebP"/>.
  /// </summary>
  public EImageFormat Format { get; init; } = EImageFormat.WebP;

  /// <summary>
  /// Largura máxima, em pixels, de 1 a <see cref="MaximumSize"/>. Padrão: sem limite.
  /// </summary>
  public int? MaxWidth { get; init; }

  /// <summary>
  /// Altura máxima, em pixels, de 1 a <see cref="MaximumSize"/>. Padrão: sem limite.
  /// </summary>
  public int? MaxHeight { get; init; }

  /// <summary>
  /// Como a imagem cabe na largura e na altura máximas. Padrão: <see cref="EImageFit.Inside"/>.
  /// </summary>
  /// <remarks><see cref="EImageFit.Cover"/> precisa das duas.</remarks>
  public EImageFit Fit { get; init; } = EImageFit.Inside;

  /// <summary>
  /// Qualidade da codificação com perda, de 1 a 100. Padrão: o <c>DefaultQuality</c> das opções (80).
  /// </summary>
  /// <remarks>
  /// Um valor maior guarda mais detalhe e gera um arquivo maior. Vale para WebP, AVIF e JPEG; no PNG, que é sem perda,
  /// não tem efeito.
  /// </remarks>
  public int? Quality { get; init; }

  #endregion
}
