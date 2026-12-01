namespace Tooark.Sanitizers.Options;

/// <summary>
/// Opções do sanitizador do conteúdo do <c>@tooark/wysiwyg</c> (<c>IWysiwygSanitizerService</c>), lidas de
/// <c>Sanitizers:Wysiwyg</c>.
/// </summary>
/// <remarks>
/// As regras de URL, cor e estrutura são as do componente e não são configuráveis: o conteúdo aceito aqui precisa ser
/// o mesmo que o editor e o viewer aceitam. As URLs de links, imagens e vídeos seguem a regra do componente
/// (<c>http</c>, <c>https</c>, <c>mailto</c>, <c>tel</c> ou relativa com prefixo), e não <see cref="UrlOptions"/>; usuário
/// e senha na URL são sempre recusados.
/// </remarks>
public class WysiwygOptions
{
  #region Properties

  /// <summary>
  /// Mantém os nós de imagem do documento. Padrão: true.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Com true, uma imagem fica quando o <c>src</c> é aceito pela regra do componente, e sai inteira quando não é.
  /// Com false, toda imagem sai do documento, mesmo com URL aceita, e o resto do conteúdo fica.
  /// </para>
  /// <para>
  /// Desligue quando a aplicação não habilita o grupo <c>media</c> do editor: sem isso, um JSON montado fora do
  /// editor ainda pode trazer uma imagem apontando para um servidor de rastreamento.
  /// </para>
  /// </remarks>
  public bool AllowImages { get; set; } = true;

  /// <summary>
  /// Mantém os nós de vídeo do documento. Padrão: true.
  /// </summary>
  /// <remarks>
  /// Com true, um vídeo fica quando o <c>src</c> é aceito pela regra do componente, e sai inteiro quando não é; um
  /// <c>poster</c> com URL recusada sai sozinho. Com false, todo vídeo sai do documento, mesmo com URL aceita, e o
  /// resto do conteúdo fica.
  /// </remarks>
  public bool AllowVideos { get; set; } = true;

  #endregion
}
