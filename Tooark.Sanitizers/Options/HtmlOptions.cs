using Tooark.Exceptions;
using Tooark.Sanitizers.Internal;

namespace Tooark.Sanitizers.Options;

/// <summary>
/// Opções do sanitizador de HTML (<c>IHtmlSanitizerService</c>), lidas de <c>Sanitizers:Html</c>.
/// </summary>
/// <remarks>
/// <para>
/// Cada lista informada é tudo o que passa naquele grupo; nula, vale o padrão descrito em cada propriedade. A lista do
/// <c>appsettings.json</c> é a lista inteira: não se soma ao padrão. Os itens são usados sem os espaços nas pontas.
/// </para>
/// <para>
/// Uma lista vazia (<c>[]</c>) não é a lista padrão: nada passa naquele grupo. No <c>appsettings.json</c>,
/// <c>[]</c>, <c>""</c> e uma variável de ambiente vazia também chegam como lista vazia; para ficar com o padrão,
/// omita a chave. Um item em branco não tem significado e impede a aplicação de subir, com
/// <c>Options.Sanitizers.Html.ItemEmpty;{opção}</c>.
/// </para>
/// <para>
/// Uma fonte que sobrepõe outra (o <c>appsettings.Production.json</c> sobre o <c>appsettings.json</c>, uma variável
/// de ambiente sobre os dois) não apaga os itens da fonte de baixo com <c>[]</c> ou valor vazio, e uma lista mais
/// curta troca só as primeiras posições: <c>["strong"]</c> sobre <c>["p", "a"]</c> vira <c>["strong", "a"]</c>. Para
/// esvaziar ou encurtar uma lista nesse caso, mude a fonte de baixo ou use a <c>Action&lt;SanitizerOptions&gt;</c> do
/// <c>AddTooarkSanitizers</c>.
/// </para>
/// <para>
/// As listas finais são conferidas no início da aplicação (<c>AddTooarkSanitizers</c>): uma que libera algo inseguro
/// impede a aplicação de subir. O que não é aceito na sanitização é removido do resultado, sem exceção.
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
  /// Tags que só podem ser liberadas com <see cref="SafeMode"/> desligado: o <c>iframe</c> traz outro site para dentro
  /// da página, e as tags de formulário montam um formulário que envia o que o usuário digita para qualquer endereço.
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
  /// Sem a opção, passam as tags de texto, títulos, listas, tabelas e imagens. <c>script</c>, <c>iframe</c>,
  /// <c>style</c> e <c>svg</c> saem, e as de formulário (<c>form</c>, <c>input</c>, <c>button</c>, <c>select</c>,
  /// <c>textarea</c>, <c>option</c> e <c>optgroup</c>) também, com o <see cref="SafeMode"/> ligado, o padrão. Para
  /// aceitar só formatação, informe a lista: com <c>["p", "br", "strong", "em", "a"]</c>, nada além disso passa.
  /// </para>
  /// <para>
  /// Com <c>[]</c>, nenhuma tag passa e fica só o texto fora delas: <c>a&lt;p&gt;b&lt;/p&gt;c</c> vira <c>ac</c>, e
  /// <c>abc</c> com <see cref="KeepChildNodes"/>.
  /// </para>
  /// <para>
  /// <c>iframe</c> e as tags de formulário só podem ser listadas com <see cref="SafeMode"/> desligado: com o modo seguro
  /// ligado, o padrão, uma delas impede a aplicação de subir, com <c>Options.Sanitizers.Html.TagRequiresSafeModeOff;{tag}</c>. Os riscos estão
  /// em <see cref="SafeMode"/>.
  /// </para>
  /// <para>
  /// <c>script</c>, <c>object</c>, <c>embed</c>, <c>applet</c>, <c>base</c>, <c>meta</c>, <c>link</c>,
  /// <c>frame</c> e <c>frameset</c> não podem ser liberadas, nem com o modo seguro desligado: impedem a aplicação de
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
  /// <c>title</c>, <c>style</c> e <c>target</c>, entre outros; <c>class</c>, <c>id</c>, <c>contenteditable</c> e
  /// os <c>data-*</c> saem. Numa lista própria, inclua <c>href</c> e <c>src</c> para manter links e imagens, e
  /// <c>style</c> para <see cref="AllowedCssProperties"/> ter efeito: com <c>["href"]</c>, o <c>title</c> e o
  /// <c>style</c> saem das tags. Com <c>[]</c>, nenhum atributo passa: <c>&lt;a href="https://exemplo.com"&gt;</c>
  /// vira <c>&lt;a&gt;</c>. O <c>class</c> segue <see cref="AllowedClasses"/>.
  /// </para>
  /// <para>
  /// O <c>name</c> sai sempre de <c>embed</c>, <c>form</c>, <c>iframe</c>, <c>img</c> e <c>object</c>, mesmo
  /// liberado: o navegador expõe esses nomes como propriedades de <c>document</c> e <c>window</c>, e um
  /// <c>&lt;img name="getElementById"&gt;</c> substituiria a função da página (DOM clobbering).
  /// </para>
  /// <para>
  /// <c>srcdoc</c> só pode ser listado com <see cref="SafeMode"/> desligado: com o modo seguro ligado, impede a
  /// aplicação de subir, com <c>Options.Sanitizers.Html.AttributeRequiresSafeModeOff;{atributo}</c>.
  /// </para>
  /// <para>
  /// Atributos de evento (<c>on*</c>, como <c>onclick</c>) não podem ser liberados, nem com o modo seguro desligado:
  /// impedem a aplicação de subir, com <c>Options.Sanitizers.Html.AttributeNotAllowed;{atributo}</c>.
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
  /// informada substitui <c>http</c> e <c>https</c>: inclua os dois se ainda forem aceitos. Com <c>[]</c>, nenhum
  /// esquema é aceito, e só as URLs sem esquema ficam.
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
  /// <c>style="color: red; font-weight: bold"</c> fica só com a cor. Com <c>[]</c>, nenhuma declaração passa, e o
  /// <c>style</c> sai das tags. Valores com <c>expression()</c> ou com <c>url()</c> de um esquema fora de
  /// <see cref="AllowedSchemes"/> também saem. Só tem efeito com <c>style</c> em <see cref="AllowedAttributes"/>, o
  /// que já vale sem aquela opção.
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
  /// classe do CSS da página, inclusive as que escondem, sobrepõem ou imitam elementos dela. O <c>*</c> precisa ser o
  /// único item: junto de outras classes, impede a aplicação de subir, com
  /// <c>Options.Sanitizers.Html.ClassWildcardNotAlone</c>.
  /// </para>
  /// <para>
  /// Com <c>[]</c>, nenhuma classe passa e o <c>class</c> sai das tags, mesmo com <c>class</c> em
  /// <see cref="AllowedAttributes"/>. Sem a lista e com <c>class</c> em <see cref="AllowedAttributes"/>, toda classe
  /// passa, como com <c>["*"]</c>.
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
  /// Padrão: true.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Com true, uma dessas tags em <see cref="AllowedTags"/> impede a aplicação de subir, com
  /// <c>Options.Sanitizers.Html.TagRequiresSafeModeOff;{tag}</c>, e <c>srcdoc</c> em
  /// <see cref="AllowedAttributes"/> também, com <c>Options.Sanitizers.Html.AttributeRequiresSafeModeOff;{atributo}</c>:
  /// o item nunca é descartado em silêncio. Sem essas listas, as tags de formulário saem da lista padrão: um
  /// <c>&lt;form&gt;</c> enviado pelo usuário sai do resultado com o conteúdo, ou só a tag com
  /// <see cref="KeepChildNodes"/>. <c>iframe</c> e <c>srcdoc</c> já ficam fora do padrão.
  /// </para>
  /// <para>
  /// Com false, as tags de formulário voltam à lista padrão, e <c>iframe</c> e <c>srcdoc</c> podem ser listados e só
  /// passam se listados; a lista informada substitui a padrão inteira, então inclua também as tags que o conteúdo usa.
  /// As tags bloqueadas de <see cref="AllowedTags"/> e os atributos de evento continuam recusados.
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
  /// Do <c>src</c>, só o esquema é conferido, por <see cref="AllowedSchemes"/>; o host não é. Ao desligar o modo
  /// seguro, libere o <c>iframe</c> só para conteúdo de autores confiáveis e limite os hosts aceitos com a diretiva
  /// <c>frame-src</c> da Content-Security-Policy da página que exibe o conteúdo.
  /// </para>
  /// <para>
  /// <b>Riscos dos formulários.</b> Um <c>&lt;form action="https://..."&gt;</c> com um campo de senha e um botão
  /// imita a tela de login da página e envia o que o usuário digitar para o site do atacante: do <c>action</c>, só o
  /// esquema é conferido. Desligue o modo seguro só para conteúdo de autores confiáveis e limite os destinos com a
  /// diretiva <c>form-action</c> da Content-Security-Policy.
  /// </para>
  /// </remarks>
  public bool SafeMode { get; set; } = true;

  #endregion

  #region Validate

  /// <summary>
  /// Valida as opções do sanitizador de HTML.
  /// </summary>
  /// <exception cref="InternalServerErrorException">
  /// Quando uma lista tem um item em branco, quando o curinga de classes vem junto de outras classes, ou quando a
  /// configuração libera uma tag bloqueada, uma tag ou um atributo do modo seguro com ele ligado, um atributo de
  /// evento ou um esquema inseguro.
  /// </exception>
  public void Validate()
  {
    // Um item em branco não tem significado: é uma vírgula a mais ou uma variável vazia, e não pode mudar a lista
    RejectEmptyItems(AllowedTags, nameof(AllowedTags));
    RejectEmptyItems(AllowedAttributes, nameof(AllowedAttributes));
    RejectEmptyItems(AllowedSchemes, nameof(AllowedSchemes));
    RejectEmptyItems(AllowedCssProperties, nameof(AllowedCssProperties));
    RejectEmptyItems(AllowedClasses, nameof(AllowedClasses));

    // Junto de outras classes, o curinga deixa ambíguo se a intenção era liberar todas ou só aquelas
    if (AllowedClasses is not null && AllowedClasses.Any(IsWildcard) && !AllowedClasses.All(IsWildcard))
    {
      throw new InternalServerErrorException("Options.Sanitizers.Html.ClassWildcardNotAlone");
    }

    foreach (var tag in (AllowedTags ?? []).Select(value => value.Trim()))
    {
      // Tags como script e object executam código mesmo sem atributo algum
      if (BlockedTags.Contains(tag))
      {
        throw new InternalServerErrorException($"Options.Sanitizers.Html.TagNotAllowed;{tag}");
      }

      // O iframe traz outro site e as tags de formulário enviam dados para fora: só com o modo seguro desligado
      if (SafeMode && SafeModeTags.Contains(tag))
      {
        throw new InternalServerErrorException($"Options.Sanitizers.Html.TagRequiresSafeModeOff;{tag}");
      }
    }

    foreach (var attribute in (AllowedAttributes ?? []).Select(value => value.Trim()))
    {
      // Atributos de evento (onclick, onerror...) executam código em qualquer tag
      if (attribute.StartsWith("on", StringComparison.OrdinalIgnoreCase))
      {
        throw new InternalServerErrorException($"Options.Sanitizers.Html.AttributeNotAllowed;{attribute}");
      }

      if (SafeMode && SafeModeAttributes.Contains(attribute))
      {
        throw new InternalServerErrorException($"Options.Sanitizers.Html.AttributeRequiresSafeModeOff;{attribute}");
      }
    }

    SchemeRules.Validate(AllowedSchemes);
  }

  #endregion

  #region Internal Methods

  /// <summary>
  /// Indica se a lista de classes é o curinga, que aceita qualquer classe.
  /// </summary>
  /// <param name="classes">A lista de classes, já validada.</param>
  /// <returns>True quando a lista tem só o curinga.</returns>
  internal static bool IsClassWildcard(string[] classes) => classes.Length > 0 && classes.All(IsWildcard);

  #endregion

  #region Private Methods

  /// <summary>
  /// Indica se o item é o curinga de classes.
  /// </summary>
  /// <param name="value">O item da lista.</param>
  /// <returns>True quando o item, sem os espaços nas pontas, é o curinga.</returns>
  private static bool IsWildcard(string? value) => value?.Trim() == ClassWildcard;

  /// <summary>
  /// Recusa a lista que tem um item nulo, vazio ou só com espaços.
  /// </summary>
  /// <param name="values">A lista informada. Nula é aceita e significa o padrão.</param>
  /// <param name="option">O nome da opção, para a mensagem.</param>
  /// <exception cref="InternalServerErrorException">Quando a lista tem um item em branco.</exception>
  private static void RejectEmptyItems(string?[]? values, string option)
  {
    if (values?.Any(string.IsNullOrWhiteSpace) == true)
    {
      throw new InternalServerErrorException($"Options.Sanitizers.Html.ItemEmpty;{option}");
    }
  }

  #endregion
}
