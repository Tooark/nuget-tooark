using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Tooark.Caching.Injections;
using Tooark.Caching.Options;
using Tooark.Exceptions;

namespace Tooark.Tests.Caching;

/// <summary>
/// Testes das opções do cache: padrões, validação e leitura da seção Cache.
/// </summary>
public class CacheOptionsTests
{
  // Monta a configuração a partir dos pares
  private static IConfiguration Configuracao(params (string Chave, string Valor)[] valores) =>
    new ConfigurationBuilder()
      .AddInMemoryCollection(valores.Select(par => new KeyValuePair<string, string?>(par.Chave, par.Valor)))
      .Build();

  // Testa os padrões documentados: só o tempo padrão não tem valor
  [Fact]
  public void Defaults_ShouldMatchDocumentation()
  {
    // Arrange & Act
    var options = new CacheOptions();

    // Assert
    Assert.Equal("Cache", CacheOptions.Section);
    Assert.Equal(0, options.DefaultDurationSeconds);
    Assert.Equal(30, options.NegativeDurationSeconds);
    Assert.Equal(0.1, options.JitterRatio);
    Assert.False(options.EagerRefresh);
    Assert.Equal(0.9, options.EagerRefreshThreshold);
    Assert.True(options.FailSafe.Enabled);
    Assert.Equal(3600, options.FailSafe.MaxStaleSeconds);
    Assert.Equal(30, options.FailSafe.ThrottleSeconds);
    Assert.True(options.TenantScope);
    Assert.False(options.Bloom.Enabled);
    Assert.Equal(1_000_000, options.Bloom.ExpectedItems);
    Assert.Equal(0.01, options.Bloom.FalsePositiveRate);
  }

  // Testa se o tempo padrão ausente falha apontando a chave, e não a faixa
  [Fact]
  public void Validate_ShouldRequireDefaultDuration()
  {
    // Arrange
    var options = new CacheOptions();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(options.Validate);

    // Assert
    Assert.Equal("Options.Cache.DefaultDurationRequired", exception.Message);
  }

  // Testa cada faixa validada, com a chave de mensagem e os limites
  [Theory]
  [InlineData("DefaultDurationSeconds", -1, "Options.Cache.DefaultDurationInvalid;1;31536000")]
  [InlineData("DefaultDurationSeconds", 31_536_001, "Options.Cache.DefaultDurationInvalid;1;31536000")]
  [InlineData("NegativeDurationSeconds", 0, "Options.Cache.NegativeDurationInvalid;1;86400")]
  [InlineData("NegativeDurationSeconds", 86_401, "Options.Cache.NegativeDurationInvalid;1;86400")]
  [InlineData("JitterRatio", -0.1, "Options.Cache.JitterRatioInvalid")]
  [InlineData("JitterRatio", 0.6, "Options.Cache.JitterRatioInvalid")]
  [InlineData("JitterRatio", double.NaN, "Options.Cache.JitterRatioInvalid")]
  [InlineData("EagerRefreshThreshold", 0, "Options.Cache.EagerRefreshThresholdInvalid")]
  [InlineData("EagerRefreshThreshold", 1, "Options.Cache.EagerRefreshThresholdInvalid")]
  [InlineData("FailSafe.MaxStaleSeconds", 0, "Options.Cache.FailSafe.MaxStaleInvalid;1;604800")]
  [InlineData("FailSafe.MaxStaleSeconds", 604_801, "Options.Cache.FailSafe.MaxStaleInvalid;1;604800")]
  [InlineData("FailSafe.ThrottleSeconds", 0, "Options.Cache.FailSafe.ThrottleInvalid;1;3600")]
  [InlineData("FailSafe.ThrottleSeconds", 3_601, "Options.Cache.FailSafe.ThrottleInvalid;1;3600")]
  [InlineData("Bloom.ExpectedItems", 0, "Options.Cache.Bloom.ExpectedItemsInvalid;1;100000000")]
  [InlineData("Bloom.ExpectedItems", 100_000_001, "Options.Cache.Bloom.ExpectedItemsInvalid;1;100000000")]
  [InlineData("Bloom.FalsePositiveRate", 0.00001, "Options.Cache.Bloom.FalsePositiveRateInvalid;0.0001;0.5")]
  [InlineData("Bloom.FalsePositiveRate", 0.6, "Options.Cache.Bloom.FalsePositiveRateInvalid;0.0001;0.5")]
  public void Validate_ShouldRejectValuesOutOfRange(string opcao, double valor, string chave)
  {
    // Arrange
    var options = new CacheOptions { DefaultDurationSeconds = 60 };

    switch (opcao)
    {
      case "DefaultDurationSeconds": options.DefaultDurationSeconds = (int)valor; break;
      case "NegativeDurationSeconds": options.NegativeDurationSeconds = (int)valor; break;
      case "JitterRatio": options.JitterRatio = valor; break;
      case "EagerRefreshThreshold": options.EagerRefreshThreshold = valor; break;
      case "FailSafe.MaxStaleSeconds": options.FailSafe.MaxStaleSeconds = (int)valor; break;
      case "FailSafe.ThrottleSeconds": options.FailSafe.ThrottleSeconds = (int)valor; break;
      case "Bloom.ExpectedItems": options.Bloom.ExpectedItems = (int)valor; break;
      case "Bloom.FalsePositiveRate": options.Bloom.FalsePositiveRate = valor; break;
    }

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(options.Validate);

    // Assert
    Assert.Equal(chave, exception.Message);
  }

  // Testa se os limites das faixas são aceitos
  [Fact]
  public void Validate_ShouldAcceptBoundaries()
  {
    // Arrange
    var options = new CacheOptions
    {
      DefaultDurationSeconds = CacheOptions.MaximumDurationSeconds,
      NegativeDurationSeconds = 1,
      JitterRatio = 0,
      EagerRefreshThreshold = 0.01,
      FailSafe = new CacheFailSafeOptions { MaxStaleSeconds = CacheFailSafeOptions.MaximumMaxStaleSeconds, ThrottleSeconds = 1 },
      Bloom = new CacheBloomOptions { ExpectedItems = 1, FalsePositiveRate = CacheBloomOptions.MaximumFalsePositiveRate }
    };

    // Act
    var exception = Record.Exception(options.Validate);

    // Assert
    Assert.Null(exception);
  }

  // Testa se as subseções nulas no JSON voltam ao padrão em vez de quebrar a validação
  [Fact]
  public void Validate_ShouldRestoreNullSubsections()
  {
    // Arrange
    var options = new CacheOptions { DefaultDurationSeconds = 60, FailSafe = null!, Bloom = null! };

    // Act
    options.Validate();

    // Assert
    Assert.True(options.FailSafe.Enabled);
    Assert.False(options.Bloom.Enabled);
  }

  // Testa se a seção Cache é lida inteira, com as subseções, e se a Action vale por cima dela
  [Fact]
  public void AddTooarkCache_ShouldBindSectionAndApplyActionOnTop()
  {
    // Arrange
    var configuracao = Configuracao(
      ("Cache:DefaultDurationSeconds", "300"),
      ("Cache:NegativeDurationSeconds", "10"),
      ("Cache:JitterRatio", "0.2"),
      ("Cache:EagerRefresh", "true"),
      ("Cache:EagerRefreshThreshold", "0.8"),
      ("Cache:FailSafe:MaxStaleSeconds", "600"),
      ("Cache:TenantScope", "false"),
      ("Cache:Bloom:Enabled", "true"));
    var services = new ServiceCollection();

    // Act
    services.AddTooarkCache(configuracao, options => options.NegativeDurationSeconds = 5);
    using var provider = services.BuildServiceProvider();
    var options = provider.GetRequiredService<IOptions<CacheOptions>>().Value;

    // Assert
    Assert.Equal(300, options.DefaultDurationSeconds);
    Assert.Equal(5, options.NegativeDurationSeconds);
    Assert.Equal(0.2, options.JitterRatio);
    Assert.True(options.EagerRefresh);
    Assert.Equal(0.8, options.EagerRefreshThreshold);
    Assert.Equal(600, options.FailSafe.MaxStaleSeconds);
    Assert.False(options.TenantScope);
    Assert.True(options.Bloom.Enabled);
  }

  // Confere as opções como o host faz ao subir (ValidateOnStart)
  private static void ValidateOnStart(IServiceCollection services)
  {
    using var provider = services.BuildServiceProvider();
    provider.GetRequiredService<IStartupValidator>().Validate();
  }

  // Testa se a seção sem o tempo padrão impede o início da aplicação, e não espera a primeira leitura
  [Fact]
  public void AddTooarkCache_ShouldThrowOnStart_WhenDurationIsMissing()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkCache(Configuracao());

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Equal("Options.Cache.DefaultDurationRequired", exception.Message);
  }

  // Testa se o tempo padrão informado só num Configure ou PostConfigure à parte, antes ou depois do registro, deixa a
  // aplicação subir e chega ao motor
  [Theory]
  [InlineData("antes")]
  [InlineData("depois")]
  [InlineData("post")]
  public void AddTooarkCache_WithDurationFromASeparateConfigure_ShouldStartAndReachTheEngine(string forma)
  {
    // Arrange
    var services = new ServiceCollection();

    if (forma == "antes")
    {
      services.Configure<CacheOptions>(options => options.DefaultDurationSeconds = 90);
    }

    services.AddTooarkCache(Configuracao(("Cache:NegativeDurationSeconds", "10")));

    if (forma == "depois")
    {
      services.Configure<CacheOptions>(options => options.DefaultDurationSeconds = 90);
    }
    else if (forma == "post")
    {
      services.PostConfigure<CacheOptions>(options => options.DefaultDurationSeconds = 90);
    }

    using var provider = services.BuildServiceProvider();

    // Act
    provider.GetRequiredService<IStartupValidator>().Validate();
    var motor = provider.GetRequiredService<Tooark.Caching.Internal.CacheEngine>();

    // Assert
    Assert.Equal(TimeSpan.FromSeconds(90), motor.Cache.DefaultEntryOptions.Duration);
  }

  // Testa se um valor quebrado num PostConfigure à parte impede o início da aplicação
  [Fact]
  public void AddTooarkCache_WithPostConfigureThatBreaksAValue_ShouldThrowOnStart()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkCache(options => options.DefaultDurationSeconds = 60);
    services.PostConfigure<CacheOptions>(options => options.FailSafe.MaxStaleSeconds = -1);

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.StartsWith("Options.Cache.FailSafe.", exception.Message);
  }

  // Testa se, sem host, o tempo padrão ausente falha no primeiro uso do cache, e não no registro
  [Fact]
  public void AddTooarkCache_WithoutDurationAndWithoutHost_ShouldThrowOnFirstUse()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkCache(Configuracao());
    using var provider = services.BuildServiceProvider();
    using var escopo = provider.CreateScope();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(
      () => escopo.ServiceProvider.GetRequiredService<Tooark.Caching.Interfaces.ICacheService>());

    // Assert
    Assert.Equal("Options.Cache.DefaultDurationRequired", exception.Message);
  }

  // Testa se a subseção do nível distribuído não é acusada como chave desconhecida da seção Cache: ela é do
  // Tooark.Caching.Distributed, que a confere com as próprias opções
  [Fact]
  public void AddTooarkCache_ShouldIgnoreDistributedSubsection_WithStrictConfiguration()
  {
    // Arrange
    var configuracao = Configuracao(
      ("Tooark:StrictConfiguration", "true"),
      ("Cache:DefaultDurationSeconds", "300"),
      ("Cache:Distributed:ConnectionString", "localhost:6379"),
      ("Cache:Distributed:Qualquer", "valor"));

    // Act
    var exception = Record.Exception(() => new ServiceCollection().AddTooarkCache(configuracao));

    // Assert
    Assert.Null(exception);
  }

  // Testa se uma chave desconhecida dentro de uma subseção do núcleo continua falhando: só a subseção Distributed fica
  // de fora da conferência
  [Fact]
  public void AddTooarkCache_ShouldRejectUnknownKeyInsideSubsection()
  {
    // Arrange
    var configuracao = Configuracao(
      ("Cache:DefaultDurationSeconds", "300"),
      ("Cache:FailSafe:MaxStale", "10"));

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => new ServiceCollection().AddTooarkCache(configuracao));

    // Assert
    Assert.Equal("Options.Configuration.UnknownKey;Cache;MaxStale", exception.Message);
  }

  // Testa se a visão da configuração repassa à original tudo o que não é a subseção escondida: leitura, gravação,
  // filhos, caminho e aviso de recarga
  [Fact]
  public void ConfigurationView_ShouldPassThroughToOriginal()
  {
    // Arrange
    var original = Configuracao(("Cache:DefaultDurationSeconds", "300"), ("Cache:Distributed:InstanceName", "pedidos"), ("Outra:Chave", "1"));
    var visao = new Tooark.Caching.Internal.CacheConfigurationView(original);

    // Act
    visao["Outra:Chave"] = "2";
    var secao = visao.GetSection("Cache");
    secao["DefaultDurationSeconds"] = "120";
    secao.Value = null;

    // Assert
    Assert.Equal("2", original["Outra:Chave"]);
    Assert.Equal("2", visao["Outra:Chave"]);
    Assert.Equal("120", original["Cache:DefaultDurationSeconds"]);
    Assert.Equal("120", secao["DefaultDurationSeconds"]);
    Assert.Equal("Cache", secao.Key);
    Assert.Equal("Cache", secao.Path);
    Assert.Null(secao.Value);
    Assert.Equal(["DefaultDurationSeconds"], secao.GetChildren().Select(filho => filho.Key));
    Assert.Equal("pedidos", secao.GetSection("Distributed")["InstanceName"]);
    Assert.Equal(original.GetChildren().Select(filho => filho.Key), visao.GetChildren().Select(filho => filho.Key));
    Assert.NotNull(visao.GetReloadToken());
    Assert.NotNull(secao.GetReloadToken());
    Assert.Equal("2", visao.GetSection("Outra")["Chave"]);
  }

  // Testa se uma opção alterada depois do registro, por services.Configure, é conferida também sem host, quando o
  // motor é criado
  [Fact]
  public void Engine_ShouldValidateOptionsChangedAfterRegistration()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkCache(options => options.DefaultDurationSeconds = 60);
    services.Configure<CacheOptions>(options => options.JitterRatio = 2);
    using var provider = services.BuildServiceProvider();
    using var escopo = provider.CreateScope();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(
      () => escopo.ServiceProvider.GetRequiredService<Tooark.Caching.Interfaces.ICacheService>());

    // Assert
    Assert.Equal("Options.Cache.JitterRatioInvalid", exception.Message);
  }
}
