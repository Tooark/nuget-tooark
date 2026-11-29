using Ganss.Xss;
using Microsoft.Extensions.Options;
using Tooark.Sanitizers.Interfaces;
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

    // Cada lista com pelo menos um item que não está em branco substitui a padrão da biblioteca; ausente, vazia ou
    // só com itens em branco, a padrão fica
    if (HtmlOptions.Informed(html.AllowedTags) is { } tags)
    {
      Replace(_sanitizer.AllowedTags, tags);
    }

    if (HtmlOptions.Informed(html.AllowedAttributes) is { } attributes)
    {
      Replace(_sanitizer.AllowedAttributes, attributes);
    }

    if (HtmlOptions.Informed(html.AllowedSchemes) is { } schemes)
    {
      Replace(_sanitizer.AllowedSchemes, SchemeRules.Normalize(schemes));
    }

    if (HtmlOptions.Informed(html.AllowedCssProperties) is { } cssProperties)
    {
      Replace(_sanitizer.AllowedCssProperties, cssProperties);
    }

    // As listas informadas já foram validadas; o modo seguro também tira os seus itens da lista padrão
    if (html.SafeMode)
    {
      _sanitizer.AllowedTags.ExceptWith(HtmlOptions.SafeModeTags);
      _sanitizer.AllowedAttributes.ExceptWith(HtmlOptions.SafeModeAttributes);
    }

    // O atributo class não está na lista padrão da biblioteca: informar as classes é o que o libera. Com a lista de
    // classes da biblioteca vazia, o class liberado aceita qualquer classe, que é o que o curinga pede
    if (HtmlOptions.Informed(html.AllowedClasses) is { } classes)
    {
      if (!HtmlOptions.IsClassWildcard(classes))
      {
        Replace(_sanitizer.AllowedClasses, classes);
      }

      _sanitizer.AllowedAttributes.Add("class");
    }
  }

  #endregion

  #region Methods

  /// <inheritdoc/>
  public string Sanitize(string? html) => string.IsNullOrWhiteSpace(html) ? string.Empty : _sanitizer.Sanitize(html);

  #endregion

  #region Private Methods

  /// <summary>
  /// Substitui o conteúdo de uma lista da biblioteca pelos valores informados.
  /// </summary>
  /// <param name="target">A lista da biblioteca.</param>
  /// <param name="values">Os valores informados, sem os espaços nas pontas e sem os em branco.</param>
  private static void Replace(ISet<string> target, IEnumerable<string> values)
  {
    target.Clear();
    target.UnionWith(values);
  }

  #endregion
}
