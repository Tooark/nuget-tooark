namespace Tooark.Sanitizers.Options;

/// <summary>
/// Opções dos sanitizadores de HTML, de URL e do conteúdo do <c>@tooark/wysiwyg</c>, lidas da seção
/// <c>Sanitizers</c>.
/// </summary>
/// <remarks>
/// <para>
/// Todas as opções têm padrão seguro: a seção é opcional, e sem ela os três sanitizadores funcionam com as regras
/// descritas em cada grupo. A <c>Action&lt;SanitizerOptions&gt;</c> do <c>AddTooarkSanitizers</c> é aplicada por
/// cima da seção.
/// </para>
/// <para>
/// As opções finais (a seção, a ação e um <c>services.Configure&lt;SanitizerOptions&gt;</c> ou <c>PostConfigure</c> da
/// aplicação) são conferidas no início da aplicação: uma lista que libera algo inseguro impede a aplicação de subir, e
/// não falha só na primeira sanitização. Com a configuração estrita do Tooark, ligada por padrão, uma chave
/// desconhecida na seção falha já no registro, com <c>Options.Configuration.UnknownKey;Sanitizers;{chave}</c>.
/// </para>
/// </remarks>
public class SanitizerOptions
{
  #region Section

  /// <summary>
  /// Seção de configuração dos sanitizadores.
  /// </summary>
  public const string Section = "Sanitizers";

  #endregion

  #region Properties

  /// <summary>
  /// Opções do sanitizador de HTML.
  /// </summary>
  public HtmlOptions Html { get; set; } = new();

  /// <summary>
  /// Opções do sanitizador de URL.
  /// </summary>
  public UrlOptions Url { get; set; } = new();

  /// <summary>
  /// Opções do sanitizador do conteúdo do <c>@tooark/wysiwyg</c>.
  /// </summary>
  public WysiwygOptions Wysiwyg { get; set; } = new();

  #endregion

  #region Validate

  /// <summary>
  /// Valida as opções de todos os sanitizadores.
  /// </summary>
  /// <exception cref="Tooark.Exceptions.InternalServerErrorException">Quando alguma opção é inválida ou libera algo inseguro.</exception>
  public void Validate()
  {
    Html.Validate();
    Url.Validate();
  }

  #endregion
}
