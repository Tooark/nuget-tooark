using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Tooark.Exceptions;
using Tooark.Sanitizers.Injections;
using Tooark.Sanitizers.Interfaces;

namespace Tooark.Tests.Sanitizers.Injections;

/// <summary>
/// Testes do registro dos sanitizadores no container de injeção de dependência.
/// </summary>
public class SanitizersInjectionTests
{
  // Monta a configuração a partir dos pares informados
  private static IConfiguration Configuracao(Dictionary<string, string?> valores) =>
    new ConfigurationBuilder().AddInMemoryCollection(valores).Build();

  // Testa se os três sanitizadores são registrados sem configuração
  [Fact]
  public void AddTooarkSanitizers_ShouldRegisterServices_WithoutConfiguration()
  {
    // Arrange
    var services = new ServiceCollection();

    // Act
    services.AddTooarkSanitizers();
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.Equal("<p>ok</p>", provider.GetRequiredService<IHtmlSanitizerService>().Sanitize("<p>ok</p><script>x</script>"));
    Assert.False(provider.GetRequiredService<IUrlSanitizerService>().IsSafe("javascript:alert(1)"));
    Assert.NotNull(provider.GetRequiredService<IWysiwygSanitizerService>().Sanitize("""{"type":"doc"}"""));
  }

  // Testa se as opções são lidas da seção Sanitizers
  [Fact]
  public void AddTooarkSanitizers_ShouldBindOptionsFromConfiguration()
  {
    // Arrange
    var configuracao = Configuracao(new()
    {
      ["Sanitizers:Url:AllowedSchemes:0"] = "https",
      ["Sanitizers:Url:AllowedSchemes:1"] = "mailto",
      ["Sanitizers:Url:AllowRelative"] = "true"
    });
    var services = new ServiceCollection();

    // Act
    services.AddTooarkSanitizers(configuracao);
    using var provider = services.BuildServiceProvider();
    var url = provider.GetRequiredService<IUrlSanitizerService>();

    // Assert
    Assert.True(url.IsSafe("mailto:contato@tooark.com"));
    Assert.True(url.IsSafe("/pagina"));
    Assert.False(url.IsSafe("http://tooark.com"));
  }

  // Testa se o ajuste programático vale por cima da configuração
  [Fact]
  public void AddTooarkSanitizers_ShouldApplyConfigureAfterConfiguration()
  {
    // Arrange
    var configuracao = Configuracao(new() { ["Sanitizers:Url:AllowRelative"] = "true" });
    var services = new ServiceCollection();

    // Act
    services.AddTooarkSanitizers(configuracao, opcoes => opcoes.Url.AllowRelative = false);
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.False(provider.GetRequiredService<IUrlSanitizerService>().IsSafe("/pagina"));
  }

  // Testa se a configuração insegura falha no registro, e não no primeiro uso
  [Fact]
  public void AddTooarkSanitizers_ShouldThrowOnRegistration_WhenConfigurationIsUnsafe()
  {
    // Arrange
    var configuracao = Configuracao(new() { ["Sanitizers:Html:AllowedTags:0"] = "script" });
    var services = new ServiceCollection();

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => services.AddTooarkSanitizers(configuracao));

    // Assert
    Assert.Contains("Options.Sanitizers.Html.TagNotAllowed;script", ex.GetErrorMessages());
  }

  // Testa se um valor vazio na configuração (o que chega de [] no JSON ou de uma variável de ambiente vazia) vira
  // lista vazia, e nenhuma tag passa
  [Fact]
  public void AddTooarkSanitizers_ShouldEmptyAllowedTags_WhenConfigurationValueIsEmpty()
  {
    // Arrange
    var configuracao = Configuracao(new() { ["Sanitizers:Html:AllowedTags"] = "" });
    var services = new ServiceCollection();

    // Act
    services.AddTooarkSanitizers(configuracao);
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.Equal("ac", provider.GetRequiredService<IHtmlSanitizerService>().Sanitize("a<p>b</p>c"));
  }

  // Testa se o valor vazio numa fonte de cima não apaga os itens da fonte de baixo, como o README avisa
  [Fact]
  public void AddTooarkSanitizers_ShouldKeepLowerSourceItems_WhenUpperSourceValueIsEmpty()
  {
    // Arrange
    var configuracao = new ConfigurationBuilder()
      .AddInMemoryCollection(new Dictionary<string, string?>
      {
        ["Sanitizers:Html:AllowedTags:0"] = "p",
        ["Sanitizers:Html:AllowedTags:1"] = "a"
      })
      .AddInMemoryCollection(new Dictionary<string, string?> { ["Sanitizers:Html:AllowedTags"] = "" })
      .Build();
    var services = new ServiceCollection();

    // Act
    services.AddTooarkSanitizers(configuracao);
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.Equal("<p>x</p>", provider.GetRequiredService<IHtmlSanitizerService>().Sanitize("<p>x</p><strong>y</strong>"));
  }

  // Testa se um valor vazio nos esquemas de URL da configuração vira lista vazia, e nenhuma URL absoluta passa
  [Fact]
  public void AddTooarkSanitizers_ShouldRejectAbsoluteUrls_WhenConfiguredUrlSchemesAreEmpty()
  {
    // Arrange
    var configuracao = Configuracao(new()
    {
      ["Sanitizers:Url:AllowedSchemes"] = "",
      ["Sanitizers:Url:AllowRelative"] = "true"
    });
    var services = new ServiceCollection();

    // Act
    services.AddTooarkSanitizers(configuracao);
    using var provider = services.BuildServiceProvider();
    var url = provider.GetRequiredService<IUrlSanitizerService>();

    // Assert
    Assert.False(url.IsSafe("https://tooark.com"));
    Assert.True(url.IsSafe("/pagina"));
  }

  // Testa se um item em branco na configuração falha no registro, com o nome da opção
  [Fact]
  public void AddTooarkSanitizers_ShouldThrowOnRegistration_WhenListHasEmptyItem()
  {
    // Arrange
    var configuracao = Configuracao(new() { ["Sanitizers:Html:AllowedClasses:0"] = " " });
    var services = new ServiceCollection();

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => services.AddTooarkSanitizers(configuracao));

    // Assert
    Assert.Contains("Options.Sanitizers.Html.ItemEmpty;AllowedClasses", ex.GetErrorMessages());
  }

  // Testa se o iframe na configuração falha no registro com o modo seguro ligado, o padrão
  [Fact]
  public void AddTooarkSanitizers_ShouldThrowOnRegistration_WhenIframeIsListedInSafeMode()
  {
    // Arrange
    var configuracao = Configuracao(new() { ["Sanitizers:Html:AllowedTags:0"] = "iframe" });
    var services = new ServiceCollection();

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => services.AddTooarkSanitizers(configuracao));

    // Assert
    Assert.Contains("Options.Sanitizers.Html.TagRequiresSafeModeOff;iframe", ex.GetErrorMessages());
  }

  // Testa se o modo seguro desligado na configuração deixa o iframe listado passar
  [Fact]
  public void AddTooarkSanitizers_ShouldKeepListedIframe_WhenSafeModeIsOffInConfiguration()
  {
    // Arrange
    var configuracao = Configuracao(new()
    {
      ["Sanitizers:Html:SafeMode"] = "false",
      ["Sanitizers:Html:AllowedTags:0"] = "iframe",
      ["Sanitizers:Html:AllowedAttributes:0"] = "src"
    });
    var services = new ServiceCollection();
    const string html = "<iframe src=\"https://www.youtube.com/embed/abc\"></iframe>";

    // Act
    services.AddTooarkSanitizers(configuracao);
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.Equal(html, provider.GetRequiredService<IHtmlSanitizerService>().Sanitize(html));
  }

  // Testa se o registro repetido não duplica os serviços
  [Fact]
  public void AddTooarkSanitizers_ShouldNotDuplicateServices_WhenCalledTwice()
  {
    // Arrange
    var services = new ServiceCollection();

    // Act
    services.AddTooarkSanitizers();
    services.AddTooarkSanitizers();

    // Assert
    Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IHtmlSanitizerService));
    Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IUrlSanitizerService));
    Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IWysiwygSanitizerService));
  }
}
