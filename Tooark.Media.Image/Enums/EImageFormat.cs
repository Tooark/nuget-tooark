namespace Tooark.Media.Image.Enums;

/// <summary>
/// Formato de saída de uma variante de imagem.
/// </summary>
/// <remarks>
/// Os quatro são lidos por todos os navegadores atuais. WebP é o padrão: arquivos bem menores que JPEG, com
/// transparência e codificação rápida. AVIF fica ainda menor, mas a codificação é mais lenta. JPEG serve para quem
/// precisa da maior compatibilidade (e-mail, sistemas antigos). PNG é sem perda, para quem precisa dos pixels exatos.
/// </remarks>
public enum EImageFormat
{
  /// <summary>
  /// WebP com perda (<c>image/webp</c>, <c>.webp</c>). Padrão.
  /// </summary>
  WebP = 0,

  /// <summary>
  /// AVIF (<c>image/avif</c>, <c>.avif</c>): AV1 dentro de HEIF.
  /// </summary>
  /// <remarks>Codificação várias vezes mais lenta que a do WebP; prefira para variantes pequenas ou num worker.</remarks>
  Avif = 1,

  /// <summary>
  /// JPEG progressivo (<c>image/jpeg</c>, <c>.jpg</c>).
  /// </summary>
  /// <remarks>Sem transparência: as áreas transparentes da imagem original saem brancas.</remarks>
  Jpeg = 2,

  /// <summary>
  /// PNG sem perda (<c>image/png</c>, <c>.png</c>).
  /// </summary>
  /// <remarks>A qualidade não se aplica: o PNG guarda os pixels exatos, e o arquivo fica bem maior que os demais.</remarks>
  Png = 3
}
