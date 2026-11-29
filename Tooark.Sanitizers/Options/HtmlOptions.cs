using Tooark.Exceptions;

namespace Tooark.Sanitizers.Options;

/// <summary>
/// Opções do sanitizador de HTML (<c>IHtmlSanitizerService</c>), lidas de <c>Sanitizers:Html</c>.
/// </summary>
/// <remarks>
/// <para>
/// Cada lista informada com pelo menos um item é tudo o que passa naquele grupo; ausente ou vazia, vale o padrão
/// descrito em cada propriedade. A lista do <c>appsettings.json</c> é a lista inteira: não se soma ao padrão. Os
/// itens são usados sem os espaços nas pontas, e os em branco são descartados.
/// </para>
/// <para>
/// As listas são validadas no registro (<c>AddTooarkSanitizers</c>): uma que libera algo inseguro impede a aplicação
/// de subir. O que não é aceito na sanitização é removido do resultado, sem exceção.
/// </para>
/// </remarks>
public class HtmlOptions
{
  #region Constants

  /// <summary>
  /// Tags que executam código, carregam conteúdo externo ou mudam o documento, e que nenhuma configuração libera.
  /// </summary>
  private static readonly IReadOnlySet<string> BlockedTags = new HashSet<string>(
    ["script", "object", "embed", "applet", "base", "meta", "link", "frame", "frameset"],
    StringComparer.OrdinalIgnoreCase
  );

  #endregion

  #region Properties

  /// <summary>
  /// Tags que passam pelo sanitizador, como <c>p</c> e <c>a</c>. Padrão: a lista do <c>HtmlSanitizer</c>.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Uma tag fora da lista sai do resultado com todo o conteúdo (ou só a tag, com <see cref="KeepChildNodes"/>). A
  /// comparação não diferencia maiúsculas de minúsculas.
  /// </para>
  /// <para>
  /// Sem a opção, passam as tags de texto, títulos, listas, tabelas e imagens, e também as de formulário:
  /// <c>form</c>, <c>input</c>, <c>button</c>, <c>select</c> e <c>textarea</c>. <c>script</c>, <c>iframe</c>,
  /// <c>style</c> e <c>svg</c> saem. Para aceitar só formatação, informe a lista: com
  /// <c>["p", "br", "strong", "em", "a"]</c>, um <c>&lt;form&gt;</c> enviado pelo usuário sai do resultado.
  /// </para>
  /// <para>
  /// <c>script</c>, <c>object</c>, <c>embed</c>, <c>applet</c>, <c>base</c>, <c>meta</c>, <c>link</c>,
  /// <c>frame</c> e <c>frameset</c> não podem ser liberadas: impedem a aplicação de subir, com
  /// <c>Options.Sanitizers.Html.TagNotAllowed;{tag}</c>.
  /// </para>
  /// </remarks>
  public string[]? AllowedTags { get; set; }

  /// <summary>
  /// Atributos que passam pelo sanitizador, como <c>href</c> e <c>alt</c>. Padrão: a lista do <c>HtmlSanitizer</c>.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Um atributo fora da lista sai da tag, e a tag fica. Sem a opção, passam <c>href</c>, <c>src</c>, <c>alt</c>,
  /// <c>title</c>, <c>style</c> e <c>target</c>, entre outros; <c>class</c>, <c>id</c> e os <c>data-*</c> saem.
  /// Numa lista própria, inclua <c>href</c> e <c>src</c> para manter links e imagens, e <c>style</c> para
  /// <see cref="AllowedCssProperties"/> ter efeito: com <c>["href"]</c>, o <c>title</c> e o <c>style</c> saem das
  /// tags. O <c>class</c> também é liberado por <see cref="AllowedClasses"/>.
  /// </para>
  /// <para>
  /// Atributos de evento (<c>on*</c>, como <c>onclick</c>) não podem ser liberados: impedem a aplicação de subir,
  /// com <c>Options.Sanitizers.Html.AttributeNotAllowed;{atributo}</c>.
  /// </para>
  /// <para>
  /// <b>Atenção ao <c>name</c> (DOM clobbering).</b> Na 4.x o <c>name</c> está na lista padrão e fica em qualquer
  /// tag liberada, inclusive <c>img</c> e <c>form</c>, que também estão na lista padrão de tags. O navegador expõe
  /// esses nomes como propriedades de <c>document</c>: um <c>&lt;img name="getElementById"&gt;</c> no HTML enviado
  /// por um usuário passa a responder por <c>document.getElementById</c> e quebra ou desvia o script da página
  /// que exibe o conteúdo. Para fechar o caminho, informe uma lista própria sem <c>name</c>. Na v5 o <c>name</c> sai
  /// sempre de <c>embed</c>, <c>form</c>, <c>iframe</c>, <c>img</c> e <c>object</c>.
  /// </para>
  /// </remarks>
  public string[]? AllowedAttributes { get; set; }

  /// <summary>
  /// Esquemas aceitos nas URLs dos atributos de URL, como <c>href</c> e <c>src</c>. Padrão: <c>http</c> e
  /// <c>https</c>.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Valem para <c>href</c>, <c>src</c>, <c>action</c>, <c>formaction</c>, <c>poster</c>, <c>cite</c> e os
  /// demais atributos de URL. Uma URL com outro esquema perde o atributo, e a tag fica: com
  /// <c>["https", "mailto"]</c>, <c>&lt;a href="http://exemplo.com"&gt;</c> vira <c>&lt;a&gt;</c>. A lista
  /// informada substitui <c>http</c> e <c>https</c>: inclua os dois se ainda forem aceitos.
  /// </para>
  /// <para>
  /// Uma URL sem esquema não é conferida por esta lista e passa como está: <c>/a.png</c>, <c>uploads/b.png</c> e
  /// também <c>//outro-site.com/c.png</c>, que o navegador busca em outro host. Para uma URL que precisa de uma
  /// regra mais estrita, use o <c>IUrlSanitizerService</c>.
  /// </para>
  /// <para>
  /// O esquema é aceito com ou sem os dois-pontos e sem diferenciar maiúsculas (<c>"MAILTO:"</c> vale
  /// <c>mailto</c>). <c>javascript</c>, <c>vbscript</c> e <c>data</c> não podem ser liberados e impedem a
  /// aplicação de subir, com <c>Options.Sanitizers.SchemeNotAllowed;{esquema}</c>; um esquema com sintaxe inválida
  /// também, com <c>Options.Sanitizers.SchemeInvalid;{valor}</c>.
  /// </para>
  /// </remarks>
  public string[]? AllowedSchemes { get; set; }

  /// <summary>
  /// Propriedades CSS aceitas no atributo <c>style</c>. Padrão: a lista do <c>HtmlSanitizer</c>.
  /// </summary>
  /// <remarks>
  /// Uma declaração com propriedade fora da lista sai do <c>style</c>, e as demais ficam: com <c>["color"]</c>,
  /// <c>style="color: red; font-weight: bold"</c> fica só com a cor. Valores com <c>expression()</c> ou com
  /// <c>url()</c> de um esquema fora de <see cref="AllowedSchemes"/> também saem. Só tem efeito com <c>style</c>
  /// em <see cref="AllowedAttributes"/>, o que já vale sem aquela opção.
  /// </remarks>
  public string[]? AllowedCssProperties { get; set; }

  /// <summary>
  /// Classes CSS aceitas no atributo <c>class</c>. Padrão: nenhuma: o atributo <c>class</c> sai das tags.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Informar as classes libera o atributo <c>class</c> só com elas, diferenciando maiúsculas de minúsculas: com
  /// <c>["destaque"]</c>, <c>class="destaque outra"</c> vira <c>class="destaque"</c>, e uma tag sem nenhuma classe
  /// da lista perde o atributo. Serve para manter as classes do tema e descartar as que um usuário inventar.
  /// </para>
  /// <para>
  /// Com <c>class</c> em <see cref="AllowedAttributes"/> e sem esta lista, toda classe passa.
  /// </para>
  /// </remarks>
  public string[]? AllowedClasses { get; set; }

  /// <summary>
  /// Mantém o conteúdo de uma tag removida, e não só a tag. Padrão: false.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Com false, uma tag fora de <see cref="AllowedTags"/> sai com todo o conteúdo:
  /// <c>&lt;p&gt;a&lt;custom&gt;&lt;b&gt;negrito&lt;/b&gt;&lt;/custom&gt;c&lt;/p&gt;</c> vira
  /// <c>&lt;p&gt;ac&lt;/p&gt;</c>.
  /// </para>
  /// <para>
  /// Com true, só a tag sai, e o conteúdo fica e passa pelas mesmas regras: o mesmo trecho vira
  /// <c>&lt;p&gt;a&lt;b&gt;negrito&lt;/b&gt;c&lt;/p&gt;</c>. Serve para HTML colado de editores que usam tags
  /// próprias. O texto de um <c>&lt;script&gt;</c> removido também fica, como texto visível e escapado, sem
  /// executar: <c>a&lt;script&gt;alert(1)&lt;/script&gt;b</c> vira <c>aalert(1)b</c>.
  /// </para>
  /// </remarks>
  public bool KeepChildNodes { get; set; }

  #endregion

  #region Validate

  /// <summary>
  /// Valida as opções do sanitizador de HTML.
  /// </summary>
  /// <exception cref="InternalServerErrorException">
  /// Quando a configuração libera uma tag bloqueada, um atributo de evento ou um esquema inseguro.
  /// </exception>
  public void Validate()
  {
    // Tags como script e object executam código mesmo sem atributo algum
    foreach (var tag in AllowedTags ?? [])
    {
      if (BlockedTags.Contains(tag?.Trim() ?? string.Empty))
      {
        throw new InternalServerErrorException($"Options.Sanitizers.Html.TagNotAllowed;{tag}");
      }
    }

    // Atributos de evento (onclick, onerror...) executam código em qualquer tag
    foreach (var attribute in AllowedAttributes ?? [])
    {
      if (attribute?.Trim().StartsWith("on", StringComparison.OrdinalIgnoreCase) == true)
      {
        throw new InternalServerErrorException($"Options.Sanitizers.Html.AttributeNotAllowed;{attribute}");
      }
    }

    SchemeRules.Validate(AllowedSchemes);
  }

  #endregion
}
