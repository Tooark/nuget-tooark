using System.Net;
using Tooark.Sanitizers;
using Tooark.Sanitizers.Options;

namespace Tooark.Tests.Sanitizers;

/// <summary>
/// Testes do limite de trabalho do sanitizador de HTML: o HTML comum não muda com ele.
/// </summary>
public class HtmlSanitizerServiceWorkLimitTests
{
  // Cria o serviço com as opções de HTML informadas
  private static HtmlSanitizerService Criar(HtmlOptions? html = null) =>
    new(Microsoft.Extensions.Options.Options.Create(new SanitizerOptions { Html = html ?? new HtmlOptions() }));

  // Repete um trecho
  private static string Repetir(string trecho, int vezes) => string.Concat(Enumerable.Repeat(trecho, vezes));

  // Testa se o srcdoc liberado, que é analisado à parte, continua sanitizado
  [Fact]
  public void Sanitize_ShouldSanitizeAllowedSrcdoc()
  {
    // Arrange
    var html = $"<p>fora</p><iframe srcdoc=\"{WebUtility.HtmlEncode("<p>dentro</p><script>alert(1)</script>")}\"></iframe>";
    var opcoes = new HtmlOptions { SafeMode = false, AllowedTags = ["p", "iframe"], AllowedAttributes = ["srcdoc"] };

    // Act
    var resultado = Criar(opcoes).Sanitize(html);

    // Assert
    Assert.Equal("<p>fora</p><iframe srcdoc=\"<p>dentro</p>\"></iframe>", WebUtility.HtmlDecode(resultado));
  }

  // Testa se o conteúdo do template liberado, que o analisador guarda fora dos filhos, continua sanitizado
  [Fact]
  public void Sanitize_ShouldSanitizeTemplateContent_WhenTagIsAllowed()
  {
    // Arrange
    var opcoes = new HtmlOptions { AllowedTags = ["p", "template"] };

    // Act
    var resultado = Criar(opcoes).Sanitize("<template><p onclick=\"x()\">dentro</p><script>alert(1)</script></template>");

    // Assert
    Assert.Equal("<template><p>dentro</p></template>", resultado);
  }

  // Testa se o e-mail antigo, com font e b sem fechar, continua com a formatação repetida em cada bloco, como o
  // navegador mostra
  [Fact]
  public void Sanitize_ShouldKeepReopenedFormatting_WhenLegacyMarkupLeavesTagsOpen()
  {
    // Arrange
    var html = "<p><font color=\"#333333\"><b><i>" + Repetir("<p>Olá", 500);

    // Act
    var resultado = Criar().Sanitize(html);

    // Assert
    Assert.Equal(501, resultado.Split("<font color=\"#333333\"><b><i>").Length - 1);
  }

  // Testa se a tabela grande com um estilo em cada célula sai inteira: o CSS custa mais do que o HTML e não gasta do
  // limite dele
  [Fact]
  public void Sanitize_ShouldKeepEverything_WhenEveryCellHasStyle()
  {
    // Arrange
    var html = "<table><tbody><tr>" + Repetir("<td style=\"border: 0\">x</td>", 3_000) + "</tr></tbody></table>";

    // Act
    var resultado = Criar().Sanitize(html);

    // Assert
    Assert.Equal(3_001, resultado.Split("<td style=\"border: ").Length);
    Assert.Equal(3_000, resultado.Count(letra => letra == 'x'));
  }

  // Testa se a folha de estilo grande, quando a etiqueta é liberada, sai com todas as regras
  [Fact]
  public void Sanitize_ShouldKeepEveryRule_WhenAllowedStyleSheetIsLarge()
  {
    // Arrange
    var html = "<style>" + Repetir("p{border:0}", 3_000) + "</style><p>x</p>";

    // Act
    var resultado = Criar(new HtmlOptions { AllowedTags = ["p", "style"] }).Sanitize(html);

    // Assert
    Assert.Equal(3_000, resultado.Count(letra => letra == '{'));
    Assert.EndsWith("<p>x</p>", resultado, StringComparison.Ordinal);
  }

  // Testa se o esquema de cores do e-mail, que sai por não estar na lista de propriedades, não tira o resto do documento
  [Fact]
  public void Sanitize_ShouldKeepTheRest_WhenStyleHasColorScheme()
  {
    // Act
    var resultado = Criar().Sanitize(
      "<p style=\"color-scheme: light only\"><b>x</b></p><p style=\"color: red\">y</p>");

    // Assert
    Assert.Equal("<p><b>x</b></p><p style=\"color: rgba(255, 0, 0, 1)\">y</p>", resultado);
  }

  // Testa se o estilo com muitas cores continua igual
  [Fact]
  public void Sanitize_ShouldKeepStyle_WhenItHasManyColors()
  {
    // Arrange
    var sombras = string.Join(", ", Enumerable.Range(1, 200).Select(i => $"{i}px 0 0 rgba(1, 2, 3, 0.5)"));

    // Act
    var resultado = Criar().Sanitize($"<p style=\"box-shadow: {sombras}\">x</p>");

    // Assert
    Assert.Equal(201, resultado.Split("rgba(1, 2, 3, 0.5)").Length);
  }

  // Testa se o estilo que repete demais a mesma propriedade sai sozinho: a etiqueta, o texto e os outros estilos ficam
  [Theory]
  [InlineData("color-scheme:light;")]
  [InlineData("\\63olor-scheme:light;")]
  [InlineData("color\\-scheme:light;")]
  public void Sanitize_ShouldDropOnlyTheStyle_WhenItRepeatsTooMuch(string declaracao)
  {
    // Arrange
    var html = $"<p title=\"a\" style=\"color:red;{Repetir(declaracao, 100)}\">x</p><p style=\"color:red\">y</p>";

    // Act
    var resultado = Criar().Sanitize(html);

    // Assert
    Assert.Equal("<p title=\"a\">x</p><p style=\"color: rgba(255, 0, 0, 1)\">y</p>", resultado);
  }

  // Testa se a folha de estilo que repete demais a mesma propriedade sai vazia, e não sem conferência
  [Fact]
  public void Sanitize_ShouldEmptyTheStyleSheet_WhenItRepeatsTooMuch()
  {
    // Arrange
    var html = "<p>x</p><style>" + Repetir("p{color-scheme:light}", 100) + "</style>";

    // Act
    var resultado = Criar(new HtmlOptions { AllowedTags = ["p", "style"] }).Sanitize(html);

    // Assert
    Assert.Equal("<p>x</p><style></style>", resultado);
  }

  // Testa se o estilo do SVG liberado, que o analisador só lê depois, continua sanitizado
  [Fact]
  public void Sanitize_ShouldSanitizeSvgStyle_WhenTagIsAllowed()
  {
    // Arrange
    var opcoes = new HtmlOptions { AllowedTags = ["svg"], AllowedAttributes = ["style"], AllowedCssProperties = ["color"] };

    // Act
    var resultado = Criar(opcoes).Sanitize("<svg style=\"color:red;width:1px\"></svg>");

    // Assert
    Assert.Equal("<svg style=\"color: rgba(255, 0, 0, 1)\"></svg>", resultado);
  }
}
