namespace Tooark.Media.Image.Enums;

/// <summary>
/// Como a imagem cabe na largura e na altura máximas de uma variante.
/// </summary>
/// <remarks>Nos dois modos, a proporção é mantida e a imagem nunca é ampliada.</remarks>
public enum EImageFit
{
  /// <summary>
  /// A imagem inteira cabe dentro da caixa, sem corte. Padrão.
  /// </summary>
  /// <remarks>
  /// Uma foto de 4000x3000 numa caixa de 800x800 sai com 800x600. A largura ou a altura máxima pode ficar sem valor:
  /// só a outra limita, e sem nenhuma das duas a imagem sai no tamanho original. Uma imagem menor que a caixa sai no
  /// tamanho original.
  /// </remarks>
  Inside = 0,

  /// <summary>
  /// A imagem cobre a caixa inteira, e o que sobra é cortado a partir do centro.
  /// </summary>
  /// <remarks>
  /// Para miniaturas e avatares de tamanho fixo: uma foto de 4000x3000 numa caixa de 400x400 sai com 400x400, sem as
  /// laterais. Precisa da largura e da altura máximas. Quando cobrir a caixa exigiria ampliar, a imagem é só cortada na
  /// proporção da caixa, no tamanho original: uma foto de 300x200 numa caixa de 400x400 sai com 200x200.
  /// </remarks>
  Cover = 1
}
