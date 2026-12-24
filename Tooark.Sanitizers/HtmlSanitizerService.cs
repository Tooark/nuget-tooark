using Ganss.Xss;
using Microsoft.Extensions.Options;
using Tooark.Sanitizers.Interfaces;
using Tooark.Sanitizers.Options;
using Tooark.Sanitizers.Policies;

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

    // Cada lista informada substitui a padrão da biblioteca; ausente ou vazia, a padrão fica. Uma lista só com itens
    // em branco fica vazia depois do descarte, e nada passa naquele grupo, como antes da 4.12.0
    if (html.AllowedTags is { Length: > 0 })
    {
      Replace(_sanitizer.AllowedTags, html.AllowedTags);
    }

    if (html.AllowedAttributes is { Length: > 0 })
    {
      Replace(_sanitizer.AllowedAttributes, html.AllowedAttributes);
    }

    if (html.AllowedSchemes is { Length: > 0 })
    {
      Replace(_sanitizer.AllowedSchemes, SchemeRules.Normalize(html.AllowedSchemes));
    }

    if (html.AllowedCssProperties is { Length: > 0 })
    {
      Replace(_sanitizer.AllowedCssProperties, html.AllowedCssProperties);
    }

    // As listas informadas já foram validadas; o modo seguro também tira os seus itens da lista padrão
    if (html.SafeMode)
    {
      _sanitizer.AllowedTags.ExceptWith(HtmlOptions.SafeModeTags);
      _sanitizer.AllowedAttributes.ExceptWith(HtmlOptions.SafeModeAttributes);
    }

    // O atributo class não está na lista padrão da biblioteca: informar as classes é o que o libera. Com a lista de
    // classes da biblioteca vazia, o class liberado aceita qualquer classe: é o que o curinga pede, e por isso uma
    // lista só com itens em branco não pode liberar o atributo
    if (HtmlOptions.Informed(html.AllowedClasses) is { } classes)
    {
      if (!HtmlOptions.IsClassWildcard(classes))
      {
        Replace(_sanitizer.AllowedClasses, classes);
      }

      _sanitizer.AllowedAttributes.Add("class");
    }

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
  /// Substitui o conteúdo de uma lista da biblioteca pelos valores informados, sem espaços nas pontas e sem itens
  /// vazios.
  /// </summary>
  /// <param name="target">A lista da biblioteca.</param>
  /// <param name="values">Os valores informados.</param>
  private static void Replace(ISet<string> target, IEnumerable<string> values)
  {
    target.Clear();
    target.UnionWith(values.Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value.Trim()));
  }

  #endregion
}
