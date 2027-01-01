using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using AngleSharp;
using AngleSharp.Css;
using AngleSharp.Css.Dom;
using AngleSharp.Css.Parser;
using AngleSharp.Dom;
using AngleSharp.Dom.Events;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Dom.Events;
using AngleSharp.Html.Parser;
using AngleSharp.Html.Parser.Tokens;
using AngleSharp.Io;
using AngleSharp.Text;
using Ganss.Xss;

namespace Tooark.Sanitizers.Internal;

/// <summary>
/// Limita o trabalho que uma entrada de HTML dá ao analisador.
/// </summary>
/// <remarks>
/// Uma entrada pequena, montada para isso, pode ocupar memória sem proporção, prender a thread ou esgotar a pilha, o que
/// encerra o processo. O limite vale também para o documento do <c>srcdoc</c> de um <c>iframe</c>, que o analisador abre
/// à parte, mesmo quando a etiqueta não é aceita.
/// <para>
/// O limite de memória cresce com o tamanho da entrada e fica longe do HTML comum: o documento mais denso usado na
/// calibragem aloca 119 bytes por caractere, e a árvore dele tem o tamanho da entrada.
/// </para>
/// <para>
/// A entrada que passa do limite é sanitizada de novo sem as etiquetas de formatação e, se ainda passar, também sem as
/// folhas de estilo, os links, os <c>pre</c> e os <c>iframe</c>. O texto fica.
/// </para>
/// <para>
/// A leitura do CSS tem limite próprio, porque custa muito mais por caractere do que a do HTML. O estilo que passa dele
/// sai sozinho: a etiqueta, o texto e os outros estilos ficam.
/// </para>
/// </remarks>
internal static class HtmlWorkLimit
{
  #region Constants

  /// <summary>
  /// Memória que a análise de qualquer entrada pode alocar, em bytes.
  /// </summary>
  private const long BaseMemory = 16 * 1024 * 1024;

  /// <summary>
  /// Memória que a análise pode alocar a mais por caractere da entrada, em bytes.
  /// </summary>
  private const long MemoryPerCharacter = 512;

  /// <summary>
  /// Memória que a leitura do CSS pode alocar a mais por caractere da entrada, em bytes. O estilo comum mais caro aloca
  /// 1.700.
  /// </summary>
  private const long StyleMemoryPerCharacter = 4 * 1024;

  /// <summary>
  /// Tamanho das etiquetas da árvore aceito em qualquer entrada, em caracteres.
  /// </summary>
  private const long BaseTree = 256 * 1024;

  /// <summary>
  /// Tamanho das etiquetas da árvore aceito a mais por caractere da entrada.
  /// </summary>
  private const long TreePerCharacter = 10;

  /// <summary>
  /// Etiquetas de formatação que o analisador reabre, menos o link.
  /// </summary>
  private const string FormattingNames = "b|big|code|em|font|i|nobr|s|small|strike|strong|tt|u";

  /// <summary>
  /// Expressão dos atributos e do fim de uma etiqueta. O <c>&gt;</c> dentro de um valor entre aspas não a encerra, e as
  /// aspas no meio de um valor sem aspas não abrem outro valor. Cada trecho só casa de um jeito, porque sem retrocesso o
  /// motor pode devolver a leitura mais longa, e não a primeira.
  /// </summary>
  private const string TagEnd =
    """(?:[\s/](?:[^=>]|=\s*"[^"]*"|=\s*'[^']*'|=\s*[^\s"'>][^\s>]*\s)*(?:=\s*(?:[^\s"'>][^\s>]*)?)?)?>""";

  /// <summary>
  /// O que entra no lugar de uma etiqueta descartada: o fechamento sem nome, que o analisador ignora. A retirada simples
  /// poderia juntar os pedaços em volta em uma etiqueta nova, e um comentário fecharia o comentário em volta dele.
  /// </summary>
  private const string Discarded = "</>";

  /// <summary>
  /// Funções de cor que combinam outras aceitas em um estilo.
  /// </summary>
  private const int MaxColorFunctions = 64;

  /// <summary>
  /// Repetições das propriedades caras de ler aceitas em um estilo.
  /// </summary>
  private const int MaxCostlyProperties = 8;

  #endregion

  #region Private Fields

  /// <summary>
  /// Acha as etiquetas de formatação.
  /// </summary>
  private static readonly Regex Formatting = LinearRegex($"</?(?:{FormattingNames}){TagEnd}");

  /// <summary>
  /// Acha todas as etiquetas que dão trabalho fora de proporção: as de formatação, o link, o texto pré-formatado e o
  /// <c>iframe</c>, que leva um documento no <c>srcdoc</c>.
  /// </summary>
  private static readonly Regex Costly = LinearRegex($"</?(?:a|iframe|listing|pre|{FormattingNames}){TagEnd}");

  /// <summary>
  /// Acha as folhas de estilo inteiras.
  /// </summary>
  private static readonly Regex StyleSheets = LinearRegex($"<style{TagEnd}.*?</style{TagEnd}");

  /// <summary>
  /// Acha as repetições longas que não mudam a árvore. As que ficam abaixo de 64 cabem na folga de pilha que o
  /// <see cref="CheckParser"/> garante.
  /// </summary>
  private static readonly Regex Repeated = LinearRegex("(</>)(?:</>){63,}|((?:-{2,}!){2})(?:-{2,}!){62,}");

  /// <summary>
  /// Acha as funções de cor que combinam outras.
  /// </summary>
  private static readonly Regex ColorFunction = LinearRegex(@"(?:color-mix|light-dark)\(");

  /// <summary>
  /// Acha as propriedades caras de ler.
  /// </summary>
  private static readonly Regex CostlyProperty = LinearRegex("color-scheme|font-synthesis");

  /// <summary>
  /// Acha os escapes do CSS, que podem disfarçar um nome.
  /// </summary>
  private static readonly Regex Escape = LinearRegex(@"\\(?:(?<code>[0-9a-f]{1,6})(?:\r\n|\s)?)?");

  /// <summary>
  /// O que ainda resta à sanitização em curso nesta thread. A biblioteca cria um analisador para a entrada e um para
  /// cada documento dentro dela (<c>srcdoc</c>), e todos gastam do mesmo limite.
  /// </summary>
  [ThreadStatic]
  private static Budget? _budget;

  #endregion

  #region Methods

  /// <summary>
  /// Monta a fábrica de analisadores iguais ao padrão da biblioteca, com o limite de trabalho.
  /// </summary>
  /// <param name="styleSheets">Indica se a etiqueta <c>style</c> é aceita. Sem ela, a folha de estilo não é lida.</param>
  /// <returns>A fábrica.</returns>
  public static Func<HtmlParser> ParserFactory(bool styleSheets)
  {
    var library = HtmlSanitizer.DefaultHtmlParserFactory();
    var original = library.ParseDocument(string.Empty).Context;
    var css = ((CssParser)original.GetService<ICssParser>()!).Options;
    var sheets = original.OriginalServices.OfType<IStylingService>().Single();
    var configuration = new Configuration(original.OriginalServices)
      .WithOnly<IDocumentFactory>(new NoFrameDocuments())
      .WithOnly<IStylingService>(styleSheets ? new LimitedStyleSheets(sheets) : new NoStyleSheets())
      .WithOnly<ICssParser>(context => new LimitedCssParser(css, context));

    var options = library.Options;
    options.OnToken = CheckParser;

    return () =>
    {
      // Um contexto por análise: ele guarda o nome de cada iframe lido, e um só acumularia os nomes de todas as entradas
      var parser = new HtmlParser(options, BrowsingContext.New(configuration));
      parser.Parsed += CheckTree;

      _budget?.Start();

      return parser;
    };
  }

  /// <summary>
  /// Sanitiza o HTML dentro do limite de trabalho.
  /// </summary>
  /// <param name="sanitizer">O sanitizador, com a fábrica de <see cref="ParserFactory"/>.</param>
  /// <param name="html">O HTML a sanitizar.</param>
  /// <returns>O HTML sanitizado, ou vazio se a entrada passar do limite mesmo sem as etiquetas que dão trabalho.</returns>
  public static string Sanitize(HtmlSanitizer sanitizer, string html) =>
    TrySanitize(sanitizer, html)
    ?? TrySanitize(sanitizer, Formatting.Replace(html, Discarded))
    ?? TrySanitize(sanitizer, Costly.Replace(StyleSheets.Replace(html, Discarded), Discarded))
    ?? string.Empty;

  #endregion

  #region Private Methods

  /// <summary>
  /// Sanitiza o HTML, ou devolve nulo se ele passar do limite.
  /// </summary>
  /// <param name="sanitizer">O sanitizador.</param>
  /// <param name="html">O HTML a sanitizar.</param>
  /// <returns>O HTML sanitizado, ou nulo.</returns>
  private static string? TrySanitize(HtmlSanitizer sanitizer, string html)
  {
    _budget = new Budget(html.Length);

    try
    {
      return sanitizer.Sanitize(Shorten(html));
    }
    catch (WorkLimitException)
    {
      return null;
    }
    finally
    {
      _budget = null;
    }
  }

  /// <summary>
  /// Encurta as repetições longas que não mudam a árvore. Como texto ou valor de atributo, elas saem mais curtas.
  /// </summary>
  /// <param name="html">O HTML.</param>
  /// <returns>O HTML com as repetições encurtadas.</returns>
  private static string Shorten(string html) => Repeated.Replace(html, "$1$2");

  /// <summary>
  /// Interrompe a análise que alocou mais memória do que o limite ou que está perto de esgotar a pilha. Roda a cada
  /// etiqueta e a cada trecho de texto.
  /// </summary>
  /// <param name="token">O trecho lido.</param>
  /// <param name="range">A posição do trecho.</param>
  private static void CheckParser(HtmlToken token, TextRange range)
  {
    CheckStack();

    _budget?.CheckMemory();
  }

  /// <summary>
  /// Interrompe se a pilha está perto do fim.
  /// </summary>
  private static void CheckStack()
  {
    if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
    {
      throw new WorkLimitException();
    }
  }

  /// <summary>
  /// Interrompe a sanitização se as etiquetas da árvore passarem do limite.
  /// </summary>
  /// <remarks>
  /// A memória não mostra este caso: as cópias de uma etiqueta reaberta dividem o texto dos atributos, que só se repete
  /// ao sanitizar cada cópia e ao escrever a saída.
  /// </remarks>
  /// <param name="sender">O analisador.</param>
  /// <param name="parsed">O evento de fim da análise.</param>
  private static void CheckTree(object sender, Event parsed)
  {
    var pending = new Stack<INode>();
    pending.Push(((HtmlParseEvent)parsed).Document);

    while (pending.TryPop(out var node))
    {
      if (node is IElement element)
      {
        _budget?.SpendTree(TagLength(element));

        // O documento do iframe liberado é analisado depois, a partir deste atributo
        if (element.GetAttribute(AttributeNames.SrcDoc) is { } document)
        {
          element.SetAttribute(AttributeNames.SrcDoc, Shorten(document));
        }

        // O analisador só lê o estilo de parte dos elementos: o dos outros é lido aqui, dentro do limite
        if (element.HasAttribute(AttributeNames.Style))
        {
          element.GetStyle();
        }
      }

      // O conteúdo do template fica fora dos filhos
      if (node is IHtmlTemplateElement template)
      {
        pending.Push(template.Content);
      }

      for (var child = node.FirstChild; child is not null; child = child.NextSibling)
      {
        if (child is IElement)
        {
          pending.Push(child);
        }
      }
    }

    _budget?.Stop();
  }

  /// <summary>
  /// Tamanho das etiquetas de abertura e de fechamento de um elemento.
  /// </summary>
  /// <param name="element">O elemento.</param>
  /// <returns>O tamanho em caracteres.</returns>
  private static long TagLength(IElement element) =>
    (2L * element.LocalName.Length) + 5 + element.Attributes.Sum(item => (long)item.Name.Length + item.Value.Length + 4);

  /// <summary>
  /// Lê um CSS dentro do limite dele, sem gastar do limite do HTML.
  /// </summary>
  /// <remarks>
  /// Só vale durante a análise. Depois dela, o sanitizador relê o texto que ele mesmo escreveu a partir do que passou por
  /// aqui, e recusar essa leitura deixaria o texto sem conferência.
  /// </remarks>
  /// <typeparam name="T">O tipo do estilo.</typeparam>
  /// <param name="css">O CSS.</param>
  /// <param name="read">A leitura.</param>
  /// <returns>O estilo, ou nulo se ele for recusado.</returns>
  private static T? ReadStyle<T>(string css, Func<T?> read)
    where T : class
  {
    CheckStack();

    if (_budget is not { Parsing: true } budget)
    {
      return read();
    }

    if (budget.StylesAreSpent)
    {
      return null;
    }

    var text = css.Contains('\\') ? Escape.Replace(css, Unescape) : css;
    var costly = CostlyProperty.Count(text);

    if (costly > MaxCostlyProperties
      || (costly > 0 && budget.CostlyStylesAreSpent)
      || ColorFunction.Count(text) > MaxColorFunctions)
    {
      return null;
    }

    var start = GC.GetAllocatedBytesForCurrentThread();
    var style = read();
    budget.SpendStyle(GC.GetAllocatedBytesForCurrentThread() - start, costly > 0);

    return style;
  }

  /// <summary>
  /// Troca um escape do CSS pelo caractere dele. Sem o código em hexadecimal, basta retirar a barra.
  /// </summary>
  /// <param name="match">O escape.</param>
  /// <returns>O caractere, ou vazio.</returns>
  private static string Unescape(Match match) =>
    match.Groups["code"] is { Success: true } code
      ? ((char)Convert.ToInt32(code.Value, 16)).ToString()
      : string.Empty;

  /// <summary>
  /// Cria uma expressão de tempo linear, sem distinguir maiúsculas.
  /// </summary>
  /// <param name="pattern">A expressão.</param>
  /// <returns>A expressão pronta.</returns>
  private static Regex LinearRegex(string pattern) => new(
    pattern,
    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline | RegexOptions.NonBacktracking);

  #endregion

  #region Nested Types

  /// <summary>
  /// O que resta a uma sanitização.
  /// </summary>
  /// <param name="length">O tamanho da entrada, em caracteres.</param>
  private sealed class Budget(int length)
  {
    // Memória que a thread pode ter alocado até o fim da análise em curso, e a que resta para as próximas
    private long _ceiling = long.MaxValue;
    private long _memory = BaseMemory + (MemoryPerCharacter * length);
    private long _tree = BaseTree + (TreePerCharacter * length);
    private long _styles = BaseMemory + (StyleMemoryPerCharacter * length);

    // A dos estilos com propriedade cara de ler é separada, para que eles não levem junto os outros estilos
    private long _costlyStyles = BaseMemory + (StyleMemoryPerCharacter * length);

    // Indica se há uma análise em curso
    public bool Parsing { get; private set; }

    // Indica se a memória do CSS acabou
    public bool StylesAreSpent => _styles <= 0;

    // Indica se a memória dos estilos com propriedade cara de ler acabou
    public bool CostlyStylesAreSpent => _costlyStyles <= 0;

    // Começa a contar a memória de uma análise
    public void Start()
    {
      _ceiling = GC.GetAllocatedBytesForCurrentThread() + _memory;
      Parsing = true;
    }

    // Guarda o que restou da análise que terminou
    public void Stop()
    {
      _memory = _ceiling - GC.GetAllocatedBytesForCurrentThread();
      Parsing = false;
    }

    // Desconta a leitura de um CSS, que não conta na memória da análise em curso
    public void SpendStyle(long memory, bool costly)
    {
      if (costly)
      {
        _costlyStyles -= memory;
      }
      else
      {
        _styles -= memory;
      }

      _ceiling += memory;
    }

    // Interrompe se a análise passou da memória
    public void CheckMemory()
    {
      if (GC.GetAllocatedBytesForCurrentThread() > _ceiling)
      {
        throw new WorkLimitException();
      }
    }

    // Desconta uma etiqueta da árvore e interrompe se ela passou do limite
    public void SpendTree(long characters)
    {
      _tree -= characters;

      if (_tree < 0)
      {
        throw new WorkLimitException();
      }
    }
  }

  /// <summary>
  /// Recusa a abertura do documento de um <c>iframe</c>. O sanitizador não o lê: o <c>srcdoc</c> liberado é analisado
  /// à parte, pela fábrica de <see cref="ParserFactory"/>.
  /// </summary>
  private sealed class NoFrameDocuments : IDocumentFactory
  {
    /// <inheritdoc/>
    public Task<IDocument> CreateAsync(
      IBrowsingContext context,
      CreateDocumentOptions options,
      CancellationToken cancellationToken) =>
      Task.FromCanceled<IDocument>(new CancellationToken(canceled: true));
  }

  /// <summary>
  /// Recusa a leitura das folhas de estilo. O atributo <c>style</c> não passa por aqui.
  /// </summary>
  private sealed class NoStyleSheets : IStylingService
  {
    /// <inheritdoc/>
    public bool SupportsType(string mimeType) => false;

    /// <inheritdoc/>
    public Task<IStyleSheet> ParseStylesheetAsync(
      IResponse response,
      StyleOptions options,
      CancellationToken cancel) =>
      Task.FromCanceled<IStyleSheet>(new CancellationToken(canceled: true));
  }

  /// <summary>
  /// Lê as folhas de estilo dentro do limite. A recusada fica sem regras, e o sanitizador a esvazia.
  /// </summary>
  /// <param name="reader">O leitor da biblioteca.</param>
  private sealed class LimitedStyleSheets(IStylingService reader) : IStylingService
  {
    /// <inheritdoc/>
    public bool SupportsType(string mimeType) => reader.SupportsType(mimeType);

    /// <inheritdoc/>
    public Task<IStyleSheet> ParseStylesheetAsync(
      IResponse response,
      StyleOptions options,
      CancellationToken cancel)
    {
      using var text = new StreamReader(response.Content, leaveOpen: true);
      var css = text.ReadToEnd();
      response.Content.Position = 0;

      return ReadStyle(css, () => reader.ParseStylesheetAsync(response, options, cancel))
        ?? Task.FromCanceled<IStyleSheet>(new CancellationToken(canceled: true));
    }
  }

  /// <summary>
  /// Lê o atributo <c>style</c> dentro do limite. O recusado fica sem declarações, e o sanitizador o retira. As folhas de
  /// estilo passam antes por <see cref="LimitedStyleSheets"/>.
  /// </summary>
  /// <param name="options">As opções do analisador de CSS da biblioteca.</param>
  /// <param name="context">O contexto da análise.</param>
  private sealed class LimitedCssParser(CssParserOptions options, IBrowsingContext context)
    : CssParser(options, context), ICssParser
  {
    /// <inheritdoc/>
    ICssStyleDeclaration? ICssParser.ParseDeclaration(string content) =>
      ReadStyle(content, () => ParseDeclaration(content));
  }

  /// <summary>
  /// Sinal interno de que a entrada passou do limite: não sai do pacote.
  /// </summary>
  private sealed class WorkLimitException : Exception;

  #endregion
}
