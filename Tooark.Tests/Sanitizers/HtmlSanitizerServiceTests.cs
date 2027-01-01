using Tooark.Exceptions;
using Tooark.Sanitizers;
using Tooark.Sanitizers.Options;

namespace Tooark.Tests.Sanitizers;

/// <summary>
/// Testes do sanitizador de HTML.
/// </summary>
public class HtmlSanitizerServiceTests
{
  // Trechos que não podem sobreviver à sanitização, em qualquer caixa
  private static readonly string[] Proibidos =
    ["<script", "javascript:", "vbscript:", "onerror", "onload", "onclick", "expression(", "data:text"];

  // Cria o serviço com as opções de HTML informadas
  private static HtmlSanitizerService Criar(HtmlOptions? html = null) =>
    new(Microsoft.Extensions.Options.Options.Create(new SanitizerOptions { Html = html ?? new HtmlOptions() }));

  // Testa se os vetores de XSS conhecidos saem sem nenhum trecho executável
  [Theory]
  [InlineData("<script>alert(1)</script><p>ok</p>")]
  [InlineData("<SCRIPT SRC=//evil.com/xss.js></SCRIPT>")]
  [InlineData("<scr<script>ipt>alert(1)</scr</script>ipt>")]
  [InlineData("<img src=x onerror=alert(1)>")]
  [InlineData("<IMG SRC=x OnErRoR=alert(1)>")]
  [InlineData("<body onload=alert(1)>")]
  [InlineData("<svg onload=alert(1)>")]
  [InlineData("<svg><script>alert(1)</script></svg>")]
  [InlineData("<a href=\"javascript:alert(1)\">x</a>")]
  [InlineData("<a href=\" JaVaScRiPt:alert(1)\">x</a>")]
  [InlineData("<a href=\"jav&#x09;ascript:alert(1)\">x</a>")]
  [InlineData("<a href=\"&#106;avascript:alert(1)\">x</a>")]
  [InlineData("<a href=\"&#x6A;&#x61;&#x76;&#x61;&#x73;&#x63;&#x72;&#x69;&#x70;&#x74;&#x3A;alert(1)\">x</a>")]
  [InlineData("<a href=\"vbscript:msgbox(1)\">x</a>")]
  [InlineData("<iframe src=\"data:text/html;base64,PHNjcmlwdD5hbGVydCgxKTwvc2NyaXB0Pg==\"></iframe>")]
  [InlineData("<object data=\"javascript:alert(1)\"></object>")]
  [InlineData("<embed src=\"javascript:alert(1)\">")]
  [InlineData("<form action=\"javascript:alert(1)\"><button>x</button></form>")]
  [InlineData("<div style=\"background:url(javascript:alert(1))\">x</div>")]
  [InlineData("<div style=\"width: expression(alert(1))\">x</div>")]
  [InlineData("<noscript><p title=\"</noscript><img src=x onerror=alert(1)>\"></noscript>")]
  [InlineData("<math><mi xlink:href=\"javascript:alert(1)\">x</mi></math>")]
  [InlineData("<!--<img src=x onerror=alert(1)>-->")]
  [InlineData("<meta http-equiv=\"refresh\" content=\"0;url=javascript:alert(1)\">")]
  [InlineData("<p onclick=\"alert(1)\">x</p>")]
  public void Sanitize_ShouldRemoveExecutableContent_WhenGivenKnownXssVectors(string html)
  {
    // Arrange
    var sanitizador = Criar();

    // Act
    var resultado = sanitizador.Sanitize(html).ToLowerInvariant();

    // Assert
    Assert.All(Proibidos, trecho => Assert.DoesNotContain(trecho, resultado, StringComparison.Ordinal));
  }

  // Testa se o HTML de formatação comum passa sem alteração
  [Theory]
  [InlineData("<p><strong>Negrito</strong> e <em>itálico</em></p>")]
  [InlineData("<p><a href=\"https://tooark.com\">link</a></p>")]
  [InlineData("<ul><li>Item 1</li><li>Item 2</li></ul>")]
  public void Sanitize_ShouldKeepSafeHtml(string html)
  {
    // Arrange
    var sanitizador = Criar();

    // Act
    var resultado = sanitizador.Sanitize(html);

    // Assert
    Assert.Equal(html, resultado);
  }

  // Testa se entrada nula ou em branco vira texto vazio
  [Theory]
  [InlineData(null)]
  [InlineData("")]
  [InlineData("   ")]
  public void Sanitize_ShouldReturnEmpty_WhenInputIsNullOrWhiteSpace(string? html)
  {
    // Arrange
    var sanitizador = Criar();

    // Act
    var resultado = sanitizador.Sanitize(html);

    // Assert
    Assert.Equal(string.Empty, resultado);
  }

  // Testa se a lista de tags e atributos configurada substitui a padrão
  [Fact]
  public void Sanitize_ShouldApplyConfiguredAllowlist()
  {
    // Arrange
    var sanitizador = Criar(new HtmlOptions { AllowedTags = ["p", "a"], AllowedAttributes = ["href"] });

    // Act
    var resultado = sanitizador.Sanitize("<p class=\"x\"><em>fora</em><a href=\"https://a.com\" title=\"t\">link</a></p>");

    // Assert
    Assert.Equal("<p><a href=\"https://a.com\">link</a></p>", resultado);
  }

  // Testa se o conteúdo de uma tag removida fica quando configurado
  [Fact]
  public void Sanitize_ShouldKeepChildNodes_WhenConfigured()
  {
    // Arrange
    var sanitizador = Criar(new HtmlOptions { AllowedTags = ["p"], KeepChildNodes = true });

    // Act
    var resultado = sanitizador.Sanitize("<p><em>texto</em></p>");

    // Assert
    Assert.Equal("<p>texto</p>", resultado);
  }

  // Testa se os esquemas configurados valem nos atributos de URL
  [Fact]
  public void Sanitize_ShouldApplyConfiguredSchemes()
  {
    // Arrange
    var sanitizador = Criar(new HtmlOptions { AllowedSchemes = ["https", "mailto:"] });

    // Act
    var mailto = sanitizador.Sanitize("<a href=\"mailto:contato@tooark.com\">e-mail</a>");
    var http = sanitizador.Sanitize("<a href=\"http://tooark.com\">site</a>");

    // Assert
    Assert.Equal("<a href=\"mailto:contato@tooark.com\">e-mail</a>", mailto);
    Assert.Equal("<a>site</a>", http);
  }

  // Testa se só as classes configuradas ficam no atributo class
  [Fact]
  public void Sanitize_ShouldKeepOnlyConfiguredClasses()
  {
    // Arrange
    var sanitizador = Criar(new HtmlOptions { AllowedClasses = ["destaque"] });

    // Act
    var resultado = sanitizador.Sanitize("<p class=\"destaque perigosa\">x</p>");

    // Assert
    Assert.Equal("<p class=\"destaque\">x</p>", resultado);
  }

  // Testa se o name sai dos elementos que o navegador expõe no document (DOM clobbering), mesmo liberado
  [Theory]
  [InlineData("<img name=\"getElementById\" src=\"https://tooark.com/a.png\">", "<img src=\"https://tooark.com/a.png\">")]
  [InlineData("<form name=\"f\"><input name=\"q\"></form>", "<form><input name=\"q\"></form>")]
  public void Sanitize_ShouldRemoveNameFromNamedPropertyTags_EvenWhenAllowed(string html, string esperado)
  {
    // Arrange: formulários só passam com o modo seguro desligado
    var padrao = Criar(new HtmlOptions { SafeMode = false });
    var liberado = Criar(new HtmlOptions { SafeMode = false, AllowedTags = ["img", "form", "input"], AllowedAttributes = ["src", "name"] });

    // Act
    var resultadoPadrao = padrao.Sanitize(html);
    var resultadoLiberado = liberado.Sanitize(html);

    // Assert
    Assert.Equal(esperado, resultadoPadrao);
    Assert.Equal(esperado, resultadoLiberado);
  }

  // Testa se o modo seguro, ligado por padrão, tira da lista padrão um formulário que imitaria o login da página
  [Fact]
  public void Sanitize_ShouldRemovePhishingForm_ByDefault()
  {
    // Arrange
    const string html = "<p>Entre:</p><form action=\"https://site-malicioso.example/login\" method=\"post\"><input type=\"password\" name=\"senha\"><button>Entrar</button></form>";

    // Act
    var padrao = Criar().Sanitize(html);
    var mantendoConteudo = Criar(new HtmlOptions { KeepChildNodes = true }).Sanitize(html);

    // Assert
    Assert.Equal("<p>Entre:</p>", padrao);
    Assert.Equal("<p>Entre:</p>Entrar", mantendoConteudo);
  }

  // Testa se, com o modo seguro desligado, as tags de formulário voltam à lista padrão
  [Fact]
  public void Sanitize_ShouldKeepForms_WhenSafeModeIsOff()
  {
    // Arrange
    const string html = "<form action=\"https://tooark.com/busca\"><input name=\"q\"><select><option>a</option></select><textarea>t</textarea><button>Ir</button></form>";

    // Act
    var resultado = Criar(new HtmlOptions { SafeMode = false }).Sanitize(html);

    // Assert
    Assert.Contains("<form action=\"https://tooark.com/busca\">", resultado);
    Assert.Contains("<input name=\"q\">", resultado);
    Assert.Contains("<option>a</option>", resultado);
    Assert.Contains("<textarea>t</textarea>", resultado);
    Assert.Contains("<button>Ir</button>", resultado);
  }

  // Testa se listar uma tag de formulário com o modo seguro ligado impede o serviço de ser criado
  [Theory]
  [InlineData("form")]
  [InlineData("input")]
  [InlineData("button")]
  [InlineData("select")]
  [InlineData("textarea")]
  [InlineData("option")]
  [InlineData("optgroup")]
  [InlineData(" FORM ")]
  public void Constructor_ShouldThrow_WhenFormTagIsListedWithSafeMode(string tag)
  {
    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => Criar(new HtmlOptions { AllowedTags = ["p", tag] }));

    // Assert
    Assert.Contains($"Options.Sanitizers.Html.TagRequiresSafeModeOff;{tag.Trim()}", ex.GetErrorMessages());
  }

  // Testa se o name continua nas âncoras, que ficam fora da lista de elementos expostos no document
  [Fact]
  public void Sanitize_ShouldKeepNameOnAnchors()
  {
    // Arrange
    var sanitizador = Criar();
    const string html = "<a name=\"secao\" href=\"https://tooark.com\">link</a>";

    // Act
    var resultado = sanitizador.Sanitize(html);

    // Assert
    Assert.Equal(html, resultado);
  }

  // Testa se a lista de CSS que o README recomenda mantém a formatação e tira o que deixa um elemento cobrir a página
  [Fact]
  public void Sanitize_ShouldKeepOnlyFormatting_WithTheRecommendedCssList()
  {
    // Arrange
    var sanitizador = Criar(new HtmlOptions { AllowedCssProperties = ["color", "background-color", "font-weight", "font-style", "text-align"] });
    const string formatacao = "color: rgba(255, 0, 0, 1); background-color: rgba(0, 0, 255, 1); font-weight: bold; font-style: italic; text-align: center";

    // Act
    var resultado = sanitizador.Sanitize($"<p style=\"position: fixed; top: 0; left: 0; width: 100%; height: 100%; z-index: 9; opacity: 0; {formatacao}\">x</p>");

    // Assert
    Assert.Equal($"<p style=\"{formatacao}\">x</p>", resultado);
  }

  // Testa se o contenteditable sai por padrão e só fica quando liberado na lista de atributos
  [Fact]
  public void Sanitize_ShouldRemoveContentEditable_UnlessAllowed()
  {
    // Arrange
    var padrao = Criar();
    var liberado = Criar(new HtmlOptions { AllowedAttributes = ["contenteditable"] });
    const string html = "<div contenteditable=\"true\">x</div>";

    // Act
    var resultadoPadrao = padrao.Sanitize(html);
    var resultadoLiberado = liberado.Sanitize(html);

    // Assert
    Assert.Equal("<div>x</div>", resultadoPadrao);
    Assert.Equal(html, resultadoLiberado);
  }

  // Testa se a configuração que libera uma tag executável é recusada
  [Theory]
  [InlineData("script")]
  [InlineData("SCRIPT")]
  [InlineData("object")]
  [InlineData("embed")]
  [InlineData("base")]
  [InlineData("meta")]
  public void Constructor_ShouldThrow_WhenBlockedTagIsAllowed(string tag)
  {
    // Arrange
    var html = new HtmlOptions { AllowedTags = ["p", tag] };

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => Criar(html));

    // Assert
    Assert.Contains($"Options.Sanitizers.Html.TagNotAllowed;{tag}", ex.GetErrorMessages());
  }

  // Testa se a configuração que libera um atributo de evento é recusada
  [Theory]
  [InlineData("onclick")]
  [InlineData("OnError")]
  public void Constructor_ShouldThrow_WhenEventAttributeIsAllowed(string attribute)
  {
    // Arrange
    var html = new HtmlOptions { AllowedAttributes = ["href", attribute] };

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => Criar(html));

    // Assert
    Assert.Contains($"Options.Sanitizers.Html.AttributeNotAllowed;{attribute}", ex.GetErrorMessages());
  }

  // Testa se a configuração que libera um esquema executável é recusada
  [Theory]
  [InlineData("javascript", "javascript")]
  [InlineData("JavaScript:", "JavaScript")]
  [InlineData("data", "data")]
  [InlineData("vbscript", "vbscript")]
  public void Constructor_ShouldThrow_WhenBlockedSchemeIsAllowed(string scheme, string reported)
  {
    // Arrange
    var html = new HtmlOptions { AllowedSchemes = ["https", scheme] };

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => Criar(html));

    // Assert
    Assert.Contains($"Options.Sanitizers.SchemeNotAllowed;{reported}", ex.GetErrorMessages());
  }

  // Testa se um esquema com sintaxe inválida é recusado
  [Theory]
  [InlineData("java script")]
  [InlineData("1http")]
  public void Constructor_ShouldThrow_WhenSchemeIsInvalid(string scheme)
  {
    // Arrange
    var html = new HtmlOptions { AllowedSchemes = [scheme] };

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => Criar(html));

    // Assert
    Assert.Contains($"Options.Sanitizers.SchemeInvalid;{scheme}", ex.GetErrorMessages());
  }

  // Testa se o curinga sozinho em AllowedClasses aceita qualquer classe
  [Theory]
  [InlineData("*")]
  [InlineData(" * ")]
  public void Sanitize_ShouldKeepAnyClass_WhenClassWildcardIsAlone(string curinga)
  {
    // Arrange
    var sanitizador = Criar(new HtmlOptions { AllowedClasses = [curinga] });
    const string html = "<p class=\"destaque qualquer-outra\">x</p>";

    // Act
    var resultado = sanitizador.Sanitize(html);

    // Assert
    Assert.Equal(html, resultado);
  }

  // Testa se o curinga junto de outras classes é recusado
  [Theory]
  [InlineData("*", "destaque")]
  [InlineData("destaque", " * ")]
  public void Constructor_ShouldThrow_WhenClassWildcardIsNotAlone(string primeira, string segunda)
  {
    // Arrange
    var html = new HtmlOptions { AllowedClasses = [primeira, segunda] };

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => Criar(html));

    // Assert
    Assert.Contains("Options.Sanitizers.Html.ClassWildcardNotAlone", ex.GetErrorMessages());
  }

  // Testa se um item em branco em qualquer lista é recusado, com o nome da opção (um [" "] em AllowedClasses
  // deixava toda classe passar)
  [Theory]
  [InlineData(nameof(HtmlOptions.AllowedTags), "")]
  [InlineData(nameof(HtmlOptions.AllowedTags), " ")]
  [InlineData(nameof(HtmlOptions.AllowedAttributes), null)]
  [InlineData(nameof(HtmlOptions.AllowedSchemes), "")]
  [InlineData(nameof(HtmlOptions.AllowedCssProperties), "\t")]
  [InlineData(nameof(HtmlOptions.AllowedClasses), " ")]
  [InlineData(nameof(HtmlOptions.AllowedClasses), null)]
  public void Constructor_ShouldThrow_WhenListHasEmptyItem(string opcao, string? item)
  {
    // Arrange
    var html = ComLista(opcao, ["p", item!]);

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => Criar(html));

    // Assert
    Assert.Contains($"Options.Sanitizers.Html.ItemEmpty;{opcao}", ex.GetErrorMessages());
  }

  // Testa se a lista vazia de tags não deixa nenhuma tag passar, e só o texto fica
  [Theory]
  [InlineData(false, "ad")]
  [InlineData(true, "abcd")]
  public void Sanitize_ShouldRemoveEveryTag_WhenAllowedTagsIsEmpty(bool manterConteudo, string esperado)
  {
    // Arrange
    var sanitizador = Criar(new HtmlOptions { AllowedTags = [], KeepChildNodes = manterConteudo });

    // Act
    var resultado = sanitizador.Sanitize("a<p>b<strong>c</strong></p>d");

    // Assert
    Assert.Equal(esperado, resultado);
  }

  // Testa se a lista vazia de atributos não deixa nenhum atributo passar
  [Fact]
  public void Sanitize_ShouldRemoveEveryAttribute_WhenAllowedAttributesIsEmpty()
  {
    // Arrange
    var sanitizador = Criar(new HtmlOptions { AllowedAttributes = [] });

    // Act
    var resultado = sanitizador.Sanitize("<a href=\"https://tooark.com\" title=\"t\">x</a>");

    // Assert
    Assert.Equal("<a>x</a>", resultado);
  }

  // Testa se a lista vazia de esquemas recusa toda URL com esquema e mantém as sem esquema
  [Fact]
  public void Sanitize_ShouldRemoveUrlsWithScheme_WhenAllowedSchemesIsEmpty()
  {
    // Arrange
    var sanitizador = Criar(new HtmlOptions { AllowedSchemes = [] });

    // Act
    var resultado = sanitizador.Sanitize("<a href=\"https://tooark.com\">x</a><a href=\"/pagina\">y</a>");

    // Assert
    Assert.Equal("<a>x</a><a href=\"/pagina\">y</a>", resultado);
  }

  // Testa se a lista vazia de propriedades CSS tira o style das tags
  [Fact]
  public void Sanitize_ShouldRemoveStyle_WhenAllowedCssPropertiesIsEmpty()
  {
    // Arrange
    var sanitizador = Criar(new HtmlOptions { AllowedCssProperties = [] });

    // Act
    var resultado = sanitizador.Sanitize("<p style=\"color: red\">x</p>");

    // Assert
    Assert.Equal("<p>x</p>", resultado);
  }

  // Testa se a lista vazia de classes tira o class, mesmo com class na lista de atributos
  [Theory]
  [InlineData(null)]
  [InlineData("class")]
  [InlineData("CLASS")]
  public void Sanitize_ShouldRemoveClass_WhenAllowedClassesIsEmpty(string? atributo)
  {
    // Arrange
    var sanitizador = Criar(new HtmlOptions { AllowedAttributes = atributo is null ? null : [atributo], AllowedClasses = [] });

    // Act
    var resultado = sanitizador.Sanitize("<p class=\"destaque\">x</p>");

    // Assert
    Assert.Equal("<p>x</p>", resultado);
  }

  // Testa se, sem a lista de classes e com class nos atributos, toda classe passa
  [Fact]
  public void Sanitize_ShouldKeepEveryClass_WhenClassAttributeIsAllowedWithoutClassList()
  {
    // Arrange
    var sanitizador = Criar(new HtmlOptions { AllowedAttributes = ["class"] });
    const string html = "<p class=\"destaque outra\">x</p>";

    // Act
    var resultado = sanitizador.Sanitize(html);

    // Assert
    Assert.Equal(html, resultado);
  }

  // Testa se o modo seguro vem ligado por padrão
  [Fact]
  public void SafeMode_ShouldBeOnByDefault()
  {
    // Arrange & Act
    var html = new HtmlOptions();

    // Assert
    Assert.True(html.SafeMode);
  }

  // Testa se o iframe externo sai quando não está na lista, com o modo seguro ligado ou desligado
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void Sanitize_ShouldRemoveIframe_WhenItIsNotListed(bool modoSeguro)
  {
    // Arrange
    var sanitizador = Criar(new HtmlOptions { SafeMode = modoSeguro });

    // Act
    var resultado = sanitizador.Sanitize("<p>a</p><iframe src=\"https://exemplo.com/login\"></iframe>");

    // Assert
    Assert.Equal("<p>a</p>", resultado);
  }

  // Testa se o iframe na lista é recusado com o modo seguro ligado
  [Theory]
  [InlineData("iframe", "iframe")]
  [InlineData(" IFrame ", "IFrame")]
  public void Constructor_ShouldThrow_WhenSafeModeTagIsListed(string tag, string reported)
  {
    // Arrange
    var html = new HtmlOptions { AllowedTags = ["p", tag] };

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => Criar(html));

    // Assert
    Assert.Contains($"Options.Sanitizers.Html.TagRequiresSafeModeOff;{reported}", ex.GetErrorMessages());
  }

  // Testa se o srcdoc na lista é recusado com o modo seguro ligado
  [Theory]
  [InlineData("srcdoc")]
  [InlineData("SRCDOC")]
  public void Constructor_ShouldThrow_WhenSafeModeAttributeIsListed(string attribute)
  {
    // Arrange
    var html = new HtmlOptions { AllowedAttributes = ["src", attribute] };

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => Criar(html));

    // Assert
    Assert.Contains($"Options.Sanitizers.Html.AttributeRequiresSafeModeOff;{attribute}", ex.GetErrorMessages());
  }

  // Testa se, com o modo seguro desligado, o iframe listado passa, e o src continua conferido pelos esquemas
  [Fact]
  public void Sanitize_ShouldKeepListedIframe_WhenSafeModeIsOff()
  {
    // Arrange
    var sanitizador = Criar(new HtmlOptions { SafeMode = false, AllowedTags = ["p", "iframe"], AllowedAttributes = ["src"] });
    const string externo = "<p>vídeo</p><iframe src=\"https://www.youtube.com/embed/abc\"></iframe>";

    // Act
    var resultadoExterno = sanitizador.Sanitize(externo);
    var resultadoScript = sanitizador.Sanitize("<iframe src=\"javascript:alert(1)\"></iframe>");

    // Assert
    Assert.Equal(externo, resultadoExterno);
    Assert.Equal("<iframe></iframe>", resultadoScript);
  }

  // Testa se, com o modo seguro desligado, o conteúdo do srcdoc passa pelas mesmas regras do sanitizador
  [Fact]
  public void Sanitize_ShouldSanitizeSrcdocContent_WhenSafeModeIsOff()
  {
    // Arrange
    var sanitizador = Criar(new HtmlOptions
    {
      SafeMode = false,
      AllowedTags = ["iframe", "p", "img"],
      AllowedAttributes = ["src", "srcdoc"]
    });

    // Act
    var evento = sanitizador.Sanitize("<iframe srcdoc=\"<p>oi <img src=x onerror=alert(1)></p>\"></iframe>");
    var script = sanitizador.Sanitize("<iframe srcdoc=\"&lt;script&gt;alert(1)&lt;/script&gt;\"></iframe>");

    // Assert
    Assert.Equal("<iframe srcdoc=\"&lt;p&gt;oi &lt;img src=&quot;x&quot;&gt;&lt;/p&gt;\"></iframe>", evento);
    Assert.Equal("<iframe srcdoc=\"\"></iframe>", script);
  }

  // Testa se as tags bloqueadas continuam recusadas com o modo seguro desligado
  [Theory]
  [InlineData("script")]
  [InlineData("object")]
  [InlineData("frame")]
  [InlineData("meta")]
  public void Constructor_ShouldThrow_WhenBlockedTagIsAllowed_EvenWithSafeModeOff(string tag)
  {
    // Arrange
    var html = new HtmlOptions { SafeMode = false, AllowedTags = ["p", tag] };

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => Criar(html));

    // Assert
    Assert.Contains($"Options.Sanitizers.Html.TagNotAllowed;{tag}", ex.GetErrorMessages());
  }

  // Testa se os atributos de evento continuam recusados com o modo seguro desligado
  [Fact]
  public void Constructor_ShouldThrow_WhenEventAttributeIsAllowed_EvenWithSafeModeOff()
  {
    // Arrange
    var html = new HtmlOptions { SafeMode = false, AllowedAttributes = ["src", "onload"] };

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => Criar(html));

    // Assert
    Assert.Contains("Options.Sanitizers.Html.AttributeNotAllowed;onload", ex.GetErrorMessages());
  }

  // Monta as opções com a lista informada na opção indicada
  private static HtmlOptions ComLista(string opcao, string[] itens) => opcao switch
  {
    nameof(HtmlOptions.AllowedTags) => new HtmlOptions { AllowedTags = itens },
    nameof(HtmlOptions.AllowedAttributes) => new HtmlOptions { AllowedAttributes = itens },
    nameof(HtmlOptions.AllowedSchemes) => new HtmlOptions { AllowedSchemes = itens },
    nameof(HtmlOptions.AllowedCssProperties) => new HtmlOptions { AllowedCssProperties = itens },
    nameof(HtmlOptions.AllowedClasses) => new HtmlOptions { AllowedClasses = itens },
    _ => throw new ArgumentOutOfRangeException(nameof(opcao), opcao, null)
  };
}
