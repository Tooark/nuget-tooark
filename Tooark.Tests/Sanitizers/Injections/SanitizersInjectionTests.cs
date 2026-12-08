using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Tooark.Exceptions;
using Tooark.Sanitizers.Injections;
using Tooark.Sanitizers.Interfaces;
using Tooark.Sanitizers.Options;

namespace Tooark.Tests.Sanitizers.Injections;

/// <summary>
/// Testes do registro dos sanitizadores no container de injeção de dependência.
/// </summary>
public class SanitizersInjectionTests
{
  // Monta a configuração a partir dos pares informados
  private static IConfiguration Configuracao(Dictionary<string, string?> valores) =>
    new ConfigurationBuilder().AddInMemoryCollection(valores).Build();

  // Confere as opções como o host faz ao subir (ValidateOnStart)
  private static void ValidateOnStart(IServiceCollection services)
  {
    using var provider = services.BuildServiceProvider();
    provider.GetRequiredService<IStartupValidator>().Validate();
  }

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

  // Testa se a configuração insegura impede o início da aplicação, e não espera o primeiro uso
  [Fact]
  public void AddTooarkSanitizers_ShouldThrowOnStart_WhenConfigurationIsUnsafe()
  {
    // Arrange
    var configuracao = Configuracao(new() { ["Sanitizers:Html:AllowedTags:0"] = "script" });
    var services = new ServiceCollection();
    services.AddTooarkSanitizers(configuracao);

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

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

  // Testa se um item em branco na configuração impede o início da aplicação, com o nome da opção
  [Fact]
  public void AddTooarkSanitizers_ShouldThrowOnStart_WhenListHasEmptyItem()
  {
    // Arrange
    var configuracao = Configuracao(new() { ["Sanitizers:Html:AllowedClasses:0"] = " " });
    var services = new ServiceCollection();
    services.AddTooarkSanitizers(configuracao);

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Contains("Options.Sanitizers.Html.ItemEmpty;AllowedClasses", ex.GetErrorMessages());
  }

  // Testa se o iframe na configuração impede o início da aplicação com o modo seguro ligado, o padrão
  [Fact]
  public void AddTooarkSanitizers_ShouldThrowOnStart_WhenIframeIsListedInSafeMode()
  {
    // Arrange
    var configuracao = Configuracao(new() { ["Sanitizers:Html:AllowedTags:0"] = "iframe" });
    var services = new ServiceCollection();
    services.AddTooarkSanitizers(configuracao);

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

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

  // Testa se o modo seguro desligado num PostConfigure à parte deixa subir o iframe listado na seção, e se chega ao
  // sanitizador
  [Fact]
  public void AddTooarkSanitizers_WithSafeModeOffInAPostConfigure_ShouldStartAndKeepTheIframe()
  {
    // Arrange
    var configuracao = Configuracao(new()
    {
      ["Sanitizers:Html:AllowedTags:0"] = "iframe",
      ["Sanitizers:Html:AllowedAttributes:0"] = "src"
    });
    var services = new ServiceCollection();
    services.AddTooarkSanitizers(configuracao);
    services.PostConfigure<SanitizerOptions>(opcoes => opcoes.Html.SafeMode = false);
    using var provider = services.BuildServiceProvider();
    const string html = "<iframe src=\"https://www.youtube.com/embed/abc\"></iframe>";

    // Act
    provider.GetRequiredService<IStartupValidator>().Validate();
    var resultado = provider.GetRequiredService<IHtmlSanitizerService>().Sanitize(html);

    // Assert
    Assert.Equal(html, resultado);
  }

  // Testa se uma lista insegura num services.Configure à parte impede o início da aplicação, e não espera o primeiro
  // uso do sanitizador
  [Fact]
  public void AddTooarkSanitizers_WithUnsafeListFromASeparateConfigure_ShouldThrowOnStart()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkSanitizers();
    services.Configure<SanitizerOptions>(opcoes => opcoes.Url.AllowedSchemes = ["https", "javascript"]);

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Contains("Options.Sanitizers.SchemeNotAllowed;javascript", ex.GetErrorMessages());
  }

  // Testa se, sem host, a lista insegura falha na primeira injeção do sanitizador, e não no registro
  [Fact]
  public void AddTooarkSanitizers_WithUnsafeListAndWithoutHost_ShouldThrowOnFirstUse()
  {
    // Arrange
    var configuracao = Configuracao(new() { ["Sanitizers:Html:AllowedTags:0"] = "script" });
    var services = new ServiceCollection();
    services.AddTooarkSanitizers(configuracao);
    using var provider = services.BuildServiceProvider();

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => provider.GetRequiredService<IHtmlSanitizerService>());

    // Assert
    Assert.Contains("Options.Sanitizers.Html.TagNotAllowed;script", ex.GetErrorMessages());
  }

  // Testa se uma chave desconhecida na seção continua falhando no registro
  [Fact]
  public void AddTooarkSanitizers_WithUnknownKey_ShouldThrowAtRegistration()
  {
    // Arrange
    var configuracao = Configuracao(new() { ["Sanitizers:Html:Tags:0"] = "p" });
    var services = new ServiceCollection();

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => services.AddTooarkSanitizers(configuracao));

    // Assert
    Assert.Equal("Options.Configuration.UnknownKey;Sanitizers;Tags", ex.Message);
  }

  // Testa se chamar o registro duas vezes deixa uma só conferência das opções
  [Fact]
  public void AddTooarkSanitizers_CalledTwice_ShouldRegisterASingleValidator()
  {
    // Arrange
    var services = new ServiceCollection();

    // Act
    services.AddTooarkSanitizers();
    services.AddTooarkSanitizers();

    // Assert
    Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IValidateOptions<SanitizerOptions>));
  }
}
