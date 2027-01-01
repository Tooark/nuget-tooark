using Ganss.Xss;
using Microsoft.Extensions.Options;
using Tooark.Sanitizers.Interfaces;
using Tooark.Sanitizers.Internal;
using Tooark.Sanitizers.Options;

namespace Tooark.Sanitizers;

/// <summary>
/// Serviço que sanitiza HTML com lista de permissão, sobre o <c>HtmlSanitizer</c>.
/// </summary>
/// <remarks>
/// A sanitização de HTML não é escrita à mão: encodings, tags aninhadas e atributos de evento dão uma superfície de
/// bypass grande demais. O serviço configura uma instância do <c>HtmlSanitizer</c> uma vez, no construtor, e a
/// reaproveita: a biblioteca é segura para uso concorrente enquanto a configuração não muda.
/// </remarks>
public sealed class HtmlSanitizerService : IHtmlSanitizerService
{
  #region Constants

  /// <summary>
  /// Atributo que carrega as classes CSS.
  /// </summary>
  private const string ClassAttribute = "class";

  #endregion

  #region Private Fields

  /// <summary>
  /// Instância configurada do <c>HtmlSanitizer</c>.
  /// </summary>
  private readonly HtmlSanitizer _sanitizer;

  #endregion

  #region Constructor

  /// <summary>
  /// Cria o serviço a partir das opções dos sanitizadores.
  /// </summary>
  /// <param name="options">As opções dos sanitizadores.</param>
  /// <exception cref="Tooark.Exceptions.InternalServerErrorException">Quando as opções de HTML são inválidas ou liberam algo inseguro.</exception>
  public HtmlSanitizerService(IOptions<SanitizerOptions> options)
  {
    var html = options.Value.Html;
    html.Validate();

    _sanitizer = new HtmlSanitizer
    {
      KeepChildNodes = html.KeepChildNodes
    };

    // Cada lista informada substitui a padrão da biblioteca, mesmo vazia; nula, a padrão fica
    if (html.AllowedTags is not null)
    {
      Replace(_sanitizer.AllowedTags, html.AllowedTags);
    }

    if (html.AllowedAttributes is not null)
    {
      Replace(_sanitizer.AllowedAttributes, html.AllowedAttributes);
    }

    if (html.AllowedSchemes is not null)
    {
      Replace(_sanitizer.AllowedSchemes, SchemeRules.Normalize(html.AllowedSchemes));
    }

    if (html.AllowedCssProperties is not null)
    {
      Replace(_sanitizer.AllowedCssProperties, html.AllowedCssProperties);
    }

    // As listas informadas já foram validadas; o modo seguro também tira os seus itens da lista padrão
    if (html.SafeMode)
    {
      _sanitizer.AllowedTags.ExceptWith(HtmlOptions.SafeModeTags);
      _sanitizer.AllowedAttributes.ExceptWith(HtmlOptions.SafeModeAttributes);
    }

    ApplyClasses(html.AllowedClasses);

    _sanitizer.HtmlParserFactory = HtmlWorkLimit.ParserFactory(_sanitizer.AllowedTags.Contains("style"));
  }

  #endregion

  #region Methods

  /// <inheritdoc/>
  public string Sanitize(string? html) =>
    string.IsNullOrWhiteSpace(html) ? string.Empty : HtmlWorkLimit.Sanitize(_sanitizer, html);

  #endregion

  #region Private Methods

  /// <summary>
  /// Aplica a lista de classes: o atributo <c>class</c> só entra junto com a regra das classes.
  /// </summary>
  /// <remarks>
  /// Com a lista de classes da biblioteca vazia, o <c>class</c> liberado aceita qualquer classe. Por isso o curinga
  /// deixa a lista vazia e libera o atributo, e a lista vazia tira o atributo, mesmo que ele esteja nos atributos.
  /// </remarks>
  /// <param name="classes">As classes informadas, já validadas, ou nulo para o padrão.</param>
  private void ApplyClasses(string[]? classes)
  {
    if (classes is null)
    {
      return;
    }

    _sanitizer.AllowedClasses.Clear();

    if (classes.Length == 0)
    {
      _sanitizer.AllowedAttributes.Remove(ClassAttribute);
      return;
    }

    if (!HtmlOptions.IsClassWildcard(classes))
    {
      _sanitizer.AllowedClasses.UnionWith(classes.Select(value => value.Trim()));
    }

    _sanitizer.AllowedAttributes.Add(ClassAttribute);
  }

  /// <summary>
  /// Substitui o conteúdo de uma lista da biblioteca pelos valores informados, sem os espaços nas pontas.
  /// </summary>
  /// <param name="target">A lista da biblioteca.</param>
  /// <param name="values">Os valores informados, já validados.</param>
  private static void Replace(ISet<string> target, IEnumerable<string> values)
  {
    target.Clear();
    target.UnionWith(values.Select(value => value.Trim()));
  }

  #endregion
}
