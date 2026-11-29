using Tooark.Exceptions;

namespace Tooark.Sanitizers.Options;

/// <summary>
/// Opções do sanitizador de HTML (<c>IHtmlSanitizerService</c>), lidas de <c>Sanitizers:Html</c>.
/// </summary>
/// <remarks>
/// <para>
/// Cada lista informada com pelo menos um item é tudo o que passa naquele grupo; ausente ou vazia, vale o padrão
/// descrito em cada propriedade. A lista do <c>appsettings.json</c> é a lista inteira: não se soma ao padrão. Os itens
/// são usados sem os espaços nas pontas, e os em branco são descartados.
/// </para>
/// <para>
/// Uma lista só com itens em branco fica vazia depois do descarte: em <see cref="AllowedTags"/>,
/// <see cref="AllowedAttributes"/> e <see cref="AllowedCssProperties"/>, nada passa naquele grupo; em
/// <see cref="AllowedClasses"/>, vale o padrão e o <c>class</c> sai. Em <see cref="AllowedSchemes"/>, um item em
/// branco impede a aplicação de subir, com <c>Options.Sanitizers.SchemeInvalid</c>.
/// </para>
/// <para>
/// Na 4.x, <c>[]</c> vale o padrão, venha do código ou do <c>appsettings.json</c>. Na v5, uma lista vazia passa a
/// esvaziar o grupo (nada passa), e um item em branco passa a impedir a aplicação de subir.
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

  /// <summary>
  /// Tags que só podem ser liberadas com <see cref="SafeMode"/> desligado: trazem outro site para dentro da página.
  /// </summary>
  internal static readonly IReadOnlySet<string> SafeModeTags = new HashSet<string>(
  ["iframe", "form", "input", "button", "select", "textarea", "option", "optgroup"],
  StringComparer.OrdinalIgnoreCase
);

  /// <summary>
  /// Atributos que só podem ser liberados com <see cref="SafeMode"/> desligado: o <c>srcdoc</c> monta um documento
  /// inteiro dentro do <c>iframe</c>.
  /// </summary>
  internal static readonly IReadOnlySet<string> SafeModeAttributes = new HashSet<string>(["srcdoc"], StringComparer.OrdinalIgnoreCase);

  /// <summary>
  /// Item de <see cref="AllowedClasses"/> que aceita qualquer classe.
  /// </summary>
  private const string ClassWildcard = "*";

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
  /// <c>iframe</c> pode ser listada com <see cref="SafeMode"/> desligado, o padrão da 4.x. Com o modo seguro ligado,
  /// ela impede a aplicação de subir, com <c>Options.Sanitizers.Html.TagRequiresSafeModeOff;{tag}</c>. Os riscos estão
  /// em <see cref="SafeMode"/>.
  /// </para>
  /// <para>
  /// <c>script</c>, <c>object</c>, <c>embed</c>, <c>applet</c>, <c>base</c>, <c>meta</c>, <c>link</c>,
  /// <c>frame</c> e <c>frameset</c> não podem ser liberadas, com o modo seguro ligado ou não: impedem a aplicação de
  /// subir, com <c>Options.Sanitizers.Html.TagNotAllowed;{tag}</c>.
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
  /// <c>srcdoc</c> pode ser listado com <see cref="SafeMode"/> desligado, o padrão da 4.x. Com o modo seguro ligado,
  /// ele impede a aplicação de subir, com <c>Options.Sanitizers.Html.AttributeRequiresSafeModeOff;{atributo}</c>.
  /// </para>
  /// <para>
  /// Atributos de evento (<c>on*</c>, como <c>onclick</c>) não podem ser liberados, com o modo seguro ligado ou não:
  /// impedem a aplicação de subir, com <c>Options.Sanitizers.Html.AttributeNotAllowed;{atributo}</c>.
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
  /// Classes CSS aceitas no atributo <c>class</c>, ou <c>["*"]</c> para aceitar qualquer classe. Padrão: nenhuma: o
  /// atributo <c>class</c> sai das tags.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Informar as classes libera o atributo <c>class</c> só com elas, diferenciando maiúsculas de minúsculas: com
  /// <c>["destaque"]</c>, <c>class="destaque outra"</c> vira <c>class="destaque"</c>, e uma tag sem nenhuma classe
  /// da lista perde o atributo. Serve para manter as classes do tema e descartar as que um usuário inventar.
  /// </para>
  /// <para>
  /// Com <c>["*"]</c>, o <c>class</c> passa com qualquer classe, sem conferência: o conteúdo pode usar qualquer
  /// classe do CSS da página, inclusive as que escondem, sobrepõem ou imitam elementos dela. O <c>*</c> só é o
  /// curinga sozinho: junto de outras classes, vale como o nome de uma classe, como antes da 4.12.0 (na prática,
  /// nenhuma classe real se chama <c>*</c>), e as demais classes valem normalmente: <c>["*", "destaque"]</c> deixa
  /// passar só <c>destaque</c>. Na v5, o <c>*</c> junto de outras classes impede a aplicação de subir.
  /// </para>
  /// <para>
  /// Uma lista vazia ou só com itens em branco vale o padrão: o <c>class</c> sai das tags. Com <c>class</c> em
  /// <see cref="AllowedAttributes"/> e sem esta lista, toda classe passa, como com <c>["*"]</c>.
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

  /// <summary>
  /// Modo seguro: recusa nas listas, e tira da lista padrão, as tags e os atributos que trazem outro site, um documento
  /// à parte ou um formulário para dentro da página: <c>iframe</c>, <c>srcdoc</c> e as tags de formulário
  /// (<c>form</c>, <c>input</c>, <c>button</c>, <c>select</c>, <c>textarea</c>, <c>option</c> e <c>optgroup</c>).
  /// Padrão: false (na v5, true).
  /// </summary>
  /// <remarks>
  /// <para>
  /// Com false, o padrão da 4.x, <c>iframe</c> e <c>srcdoc</c> podem ser listados, como antes da opção existir, e só
  /// passam se listados: sem as listas, os dois já ficam fora do padrão. As tags bloqueadas de
  /// <see cref="AllowedTags"/> e os atributos de evento continuam recusados.
  /// </para>
  /// <para>
  /// Com true, uma dessas tags em <see cref="AllowedTags"/> impede a aplicação de subir, com
  /// <c>Options.Sanitizers.Html.TagRequiresSafeModeOff;{tag}</c>, e <c>srcdoc</c> em
  /// <see cref="AllowedAttributes"/> também, com <c>Options.Sanitizers.Html.AttributeRequiresSafeModeOff;{atributo}</c>:
  /// o item nunca é descartado em silêncio. Sem essas listas, as tags de formulário saem da lista padrão: um
  /// <c>&lt;form&gt;</c> enviado pelo usuário sai do resultado com o conteúdo, ou só a tag com
  /// <see cref="KeepChildNodes"/>. Ligue para adiantar a regra da v5, onde o modo seguro vem ligado.
  /// </para>
  /// <para>
  /// <b>Riscos do <c>iframe</c>.</b> Um <c>&lt;iframe src="https://..."&gt;</c> no HTML enviado por um usuário abre
  /// outro site dentro da página, com o endereço e a aparência dela:
  /// </para>
  /// <list type="bullet">
  /// <item>phishing: uma tela de login falsa, servida pelo site do atacante, aparece dentro de uma página confiável e
  /// recebe o que o usuário digitar;</item>
  /// <item>clickjacking: um quadro transparente ou disfarçado sobre um botão da página captura o clique do usuário
  /// para o outro site;</item>
  /// <item>conteúdo externo: o site do quadro muda o que mostra a qualquer momento, sem passar de novo pelo
  /// sanitizador, e recebe o IP e o navegador de cada visitante;</item>
  /// <item>documento à parte: o <c>srcdoc</c> desenha um documento inteiro dentro do quadro, com a origem da página e
  /// fora do layout e do CSS dela, o que facilita forjar uma tela completa. O conteúdo do <c>srcdoc</c> passa pelas
  /// mesmas regras do sanitizador.</item>
  /// </list>
  /// <para>
  /// Do <c>src</c>, só o esquema é conferido, por <see cref="AllowedSchemes"/>; o host não é. Libere o <c>iframe</c>
  /// só para conteúdo de autores confiáveis e limite os hosts aceitos com a diretiva <c>frame-src</c> da
  /// Content-Security-Policy da página que exibe o conteúdo.
  /// </para>
  /// <para>
  /// <b>Riscos dos formulários.</b> Um <c>&lt;form action="https://..."&gt;</c> com um campo de senha e um botão
  /// imita a tela de login da página e envia o que o usuário digitar para o site do atacante: do <c>action</c>, só o
  /// esquema é conferido. Com o modo seguro desligado, o padrão da 4.x, os formulários passam pela lista padrão; para
  /// conteúdo de usuários, ligue o modo seguro ou informe uma lista sem eles, e limite os destinos com a diretiva
  /// <c>form-action</c> da Content-Security-Policy.
  /// </para>
  /// </remarks>
  public bool SafeMode { get; set; }

  #endregion

  #region Validate

  /// <summary>
  /// Valida as opções do sanitizador de HTML.
  /// </summary>
  /// <exception cref="InternalServerErrorException">
  /// Quando a configuração libera uma tag bloqueada, uma tag ou um atributo do modo seguro com ele ligado, um atributo
  /// de evento ou um esquema inseguro.
  /// </exception>
  public void Validate()
  {
    foreach (var tag in AllowedTags ?? [])
    {
      var name = tag?.Trim() ?? string.Empty;

      // Tags como script e object executam código mesmo sem atributo algum
      if (BlockedTags.Contains(name))
      {
        throw new InternalServerErrorException($"Options.Sanitizers.Html.TagNotAllowed;{tag}");
      }

      // O iframe traz outro site e as tags de formulário enviam dados para fora: com o modo seguro ligado, não entram
      if (SafeMode && SafeModeTags.Contains(name))
      {
        throw new InternalServerErrorException($"Options.Sanitizers.Html.TagRequiresSafeModeOff;{name}");
      }
    }

    foreach (var attribute in AllowedAttributes ?? [])
    {
      var name = attribute?.Trim() ?? string.Empty;

      // Atributos de evento (onclick, onerror...) executam código em qualquer tag
      if (name.StartsWith("on", StringComparison.OrdinalIgnoreCase))
      {
        throw new InternalServerErrorException($"Options.Sanitizers.Html.AttributeNotAllowed;{attribute}");
      }

      if (SafeMode && SafeModeAttributes.Contains(name))
      {
        throw new InternalServerErrorException($"Options.Sanitizers.Html.AttributeRequiresSafeModeOff;{name}");
      }
    }

    SchemeRules.Validate(AllowedSchemes);
  }

  #endregion

  #region Internal Methods

  /// <summary>
  /// Devolve os itens de uma lista sem os espaços nas pontas e sem os em branco, ou nulo quando não sobra nenhum.
  /// </summary>
  /// <remarks>
  /// Só <see cref="AllowedClasses"/> trata a lista só com itens em branco como não informada; nas outras listas ela
  /// continua esvaziando o grupo, como antes da 4.12.0.
  /// </remarks>
  /// <param name="values">A lista informada.</param>
  /// <returns>Os itens que contam, ou nulo quando não sobra nenhum.</returns>
  internal static string[]? Informed(string?[]? values)
  {
    var items = values?.Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value!.Trim()).ToArray();

    return items is { Length: > 0 } ? items : null;
  }

  /// <summary>
  /// Indica se a lista de classes é o curinga, que aceita qualquer classe.
  /// </summary>
  /// <param name="classes">Os itens que contam da lista de classes (ver <see cref="Informed"/>).</param>
  /// <returns>True quando a lista tem só o curinga.</returns>
  internal static bool IsClassWildcard(string[] classes) =>
    classes.Length > 0 && classes.All(value => value == ClassWildcard);

  #endregion
}
