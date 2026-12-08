using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Tooark.Exceptions;
using Tooark.Http;
using Tooark.Http.Exceptions;
using Tooark.Http.Injections;
using Tooark.Http.Interfaces;
using Tooark.Http.Options;
using Tooark.Tests.Http.Support;

namespace Tooark.Tests.Http.Injections;

/// <summary>
/// Testes do registro do cliente HTTP e da guarda de saída no container de injeção de dependência.
/// </summary>
public class HttpInjectionTests
{
  // Monta a configuração a partir dos pares informados
  private static IConfiguration Configuracao(Dictionary<string, string?> valores) =>
    new ConfigurationBuilder().AddInMemoryCollection(valores).Build();

  // Roda a conferência das opções que o host faz ao subir
  private static void ValidateOnStart(IServiceCollection services)
  {
    using var provider = services.BuildServiceProvider();
    provider.GetRequiredService<IStartupValidator>().Validate();
  }

  // Testa se o serviço e o cliente nomeado são registrados sem configuração
  [Fact]
  public void AddTooarkHttpClient_ShouldRegisterServiceAndNamedClient_WithoutConfiguration()
  {
    // Arrange
    var services = new ServiceCollection();

    // Act
    services.AddTooarkHttpClient();
    using var provider = services.BuildServiceProvider();
    var service = provider.GetRequiredService<IHttpClientService>();
    using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(HttpClientService.ClientName);

    // Assert
    Assert.IsType<HttpClientService>(service);
    Assert.Same(service, provider.GetRequiredService<IHttpClientService>());
    Assert.Null(client.BaseAddress);
    // Com a resiliência, o tempo limite é o do pipeline e o do serviço, e não o do cliente
    Assert.Equal(Timeout.InfiniteTimeSpan, client.Timeout);
  }

  // Testa se as opções são lidas da seção HttpClient
  [Fact]
  public void AddTooarkHttpClient_ShouldBindOptionsFromConfiguration()
  {
    // Arrange
    var configuracao = Configuracao(new()
    {
      ["HttpClient:BaseAddress"] = "https://api.exemplo.com/v1",
      ["HttpClient:TotalTimeoutSeconds"] = "20",
      ["HttpClient:AttemptTimeoutSeconds"] = "5",
      ["HttpClient:RetryCount"] = "1",
      ["HttpClient:RetryDelayMilliseconds"] = "50",
      ["HttpClient:CircuitBreakerFailureRatio"] = "0.5",
      ["HttpClient:CircuitBreakerMinimumThroughput"] = "10",
      ["HttpClient:CircuitBreakerSamplingSeconds"] = "60",
      ["HttpClient:CircuitBreakerBreakSeconds"] = "15",
      ["HttpClient:Resilience"] = "false",
      ["HttpClient:OutboundGuard:Enabled"] = "true",
      ["HttpClient:OutboundGuard:AllowedHosts:0"] = ".interna.exemplo.com",
      ["HttpClient:OutboundGuard:AllowedNetworks:0"] = "10.20.0.0/16",
      ["HttpClient:OutboundGuard:AllowUnresolvedHostsBehindProxy"] = "true"
    });
    var services = new ServiceCollection();

    // Act
    services.AddTooarkHttpClient(configuracao);
    using var provider = services.BuildServiceProvider();
    var options = provider.GetRequiredService<IOptions<HttpClientOptions>>().Value;
    using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(HttpClientService.ClientName);

    // Assert
    Assert.Equal("https://api.exemplo.com/v1", options.BaseAddress);
    Assert.Equal(20, options.TotalTimeoutSeconds);
    Assert.Equal(5, options.AttemptTimeoutSeconds);
    Assert.Equal(1, options.RetryCount);
    Assert.Equal(50, options.RetryDelayMilliseconds);
    Assert.Equal(0.5, options.CircuitBreakerFailureRatio);
    Assert.Equal(10, options.CircuitBreakerMinimumThroughput);
    Assert.Equal(60, options.CircuitBreakerSamplingSeconds);
    Assert.Equal(15, options.CircuitBreakerBreakSeconds);
    Assert.False(options.Resilience);
    Assert.True(options.OutboundGuard.Enabled);
    Assert.Equal(".interna.exemplo.com", Assert.Single(options.OutboundGuard.AllowedHosts));
    Assert.Equal("10.20.0.0/16", Assert.Single(options.OutboundGuard.AllowedNetworks));
    Assert.True(options.OutboundGuard.AllowUnresolvedHostsBehindProxy);

    // O endereço base ganha a barra final, e sem a resiliência o cliente aplica o tempo limite total
    Assert.Equal("https://api.exemplo.com/v1/", client.BaseAddress?.AbsoluteUri);
    Assert.Equal(TimeSpan.FromSeconds(20), client.Timeout);
  }

  // Testa se o ajuste programático vale por cima da configuração
  [Fact]
  public void AddTooarkHttpClient_ShouldApplyConfigureAfterConfiguration()
  {
    // Arrange
    var configuracao = Configuracao(new() { ["HttpClient:RetryCount"] = "1" });
    var services = new ServiceCollection();

    // Act
    services.AddTooarkHttpClient(configuracao, options => options.RetryCount = 5);
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.Equal(5, provider.GetRequiredService<IOptions<HttpClientOptions>>().Value.RetryCount);
  }

  // Testa se a configuração inválida impede o início da aplicação, e não falha só na primeira requisição
  [Theory]
  [InlineData("HttpClient:RetryCount", "99", "Options.HttpClient.RetryCountInvalid;0;10")]
  [InlineData("HttpClient:BaseAddress", "api.exemplo.com", "Options.HttpClient.BaseAddressInvalid")]
  [InlineData("HttpClient:AttemptTimeoutSeconds", "20", "Options.HttpClient.CircuitBreakerSamplingInvalid;40;86400")]
  [InlineData("HttpClient:OutboundGuard:AllowedNetworks:0", "10.0.0.0/40", "Options.HttpClient.OutboundGuard.AllowedNetworkInvalid;10.0.0.0/40")]
  public void AddTooarkHttpClient_ShouldThrowOnStart_WhenConfigurationIsInvalid(string chave, string valor, string mensagem)
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkHttpClient(Configuracao(new() { [chave] = valor }));

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Contains(mensagem, ex.GetErrorMessages());
  }

  // Testa se o ajuste programático inválido também impede o início da aplicação
  [Fact]
  public void AddTooarkHttpClient_ShouldThrowOnStart_WhenConfigureIsInvalid()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkHttpClient(options => options.TotalTimeoutSeconds = 0);

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Contains("Options.HttpClient.TotalTimeoutInvalid;1;3600", ex.GetErrorMessages());
  }

  // Testa se o registro repetido não duplica o serviço nem empilha outro handler de resiliência
  [Fact]
  public async Task AddTooarkHttpClient_ShouldNotStackHandlers_WhenCalledTwice()
  {
    // Arrange
    var handler = new FakeHttpMessageHandler(_ => FakeHttpMessageHandler.Empty(HttpStatusCode.ServiceUnavailable));
    var services = new ServiceCollection();

    // Act
    services.AddTooarkHttpClient(options => options.RetryDelayMilliseconds = 1);
    services.AddTooarkHttpClient(options => options.RetryDelayMilliseconds = 1);
    services.AddHttpClient(HttpClientService.ClientName).ConfigurePrimaryHttpMessageHandler(() => handler);
    using var provider = services.BuildServiceProvider();

    await Assert.ThrowsAsync<HttpRequestFailedException>(() =>
      provider.Service().GetAsync<string>("https://api.exemplo.com/", TestContext.Current.CancellationToken));

    // Assert: uma chamada e três novas tentativas; dois handlers de resiliência dariam dezesseis
    Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IHttpClientService));
    Assert.Equal(4, handler.Calls);
  }

  // Testa se o segundo registro ainda confere a própria seção, e falha no registro com uma chave desconhecida
  [Fact]
  public void AddTooarkHttpClient_ShouldCheckTheSection_WhenCalledTwice()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkHttpClient();

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() =>
      services.AddTooarkHttpClient(Configuracao(new() { ["HttpClient:Tentativas"] = "1" })));

    // Assert
    Assert.Equal("Options.Configuration.UnknownKey;HttpClient;Tentativas", ex.Message);
  }

  // Testa se a ação inválida de um segundo registro, que não chega às opções, não impede o início da aplicação
  [Fact]
  public void AddTooarkHttpClient_ShouldIgnoreTheActionOfTheSecondCall_OnStart()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkHttpClient(options => options.RetryCount = 2);
    services.AddTooarkHttpClient(options => options.RetryCount = -1);

    // Act
    var ex = Record.Exception(() => ValidateOnStart(services));
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.Null(ex);
    Assert.Equal(2, provider.GetRequiredService<IOptions<HttpClientOptions>>().Value.RetryCount);
  }

  // Testa se o endereço base informado num Configure ou PostConfigure à parte, antes ou depois do registro, chega ao
  // cliente; na 5.0.0, o cliente usava o endereço das opções conferidas no registro
  [Theory]
  [InlineData(false, false)]
  [InlineData(false, true)]
  [InlineData(true, false)]
  [InlineData(true, true)]
  public void AddTooarkHttpClient_WithBaseAddressFromASeparateConfigure_ShouldReachTheClient(bool postConfigure, bool before)
  {
    // Arrange
    void Informar(IServiceCollection services)
    {
      if (postConfigure)
      {
        services.PostConfigure<HttpClientOptions>(options => options.BaseAddress = "https://api.cofre.exemplo.com/v2");
      }
      else
      {
        services.Configure<HttpClientOptions>(options => options.BaseAddress = "https://api.cofre.exemplo.com/v2");
      }
    }

    var services = new ServiceCollection();

    if (before)
    {
      Informar(services);
    }

    services.AddTooarkHttpClient(Configuracao(new() { ["HttpClient:RetryCount"] = "1" }));

    if (!before)
    {
      Informar(services);
    }

    // Act
    ValidateOnStart(services);
    using var provider = services.BuildServiceProvider();
    using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(HttpClientService.ClientName);

    // Assert
    Assert.Equal(new Uri("https://api.cofre.exemplo.com/v2/"), client.BaseAddress);
  }

  // Testa a ordem das opções: um Configure registrado antes do registro roda antes da seção, que fica por cima dele;
  // um PostConfigure roda depois de todos e fica por cima da seção
  [Fact]
  public void AddTooarkHttpClient_WithTheSameValueInTheSection_ShouldFollowTheOptionsOrder()
  {
    // Arrange
    var secao = Configuracao(new() { ["HttpClient:BaseAddress"] = "https://secao.exemplo.com" });
    var antes = new ServiceCollection();
    antes.Configure<HttpClientOptions>(options => options.BaseAddress = "https://antes.exemplo.com");
    antes.AddTooarkHttpClient(secao);
    var depois = new ServiceCollection();
    depois.AddTooarkHttpClient(secao);
    depois.PostConfigure<HttpClientOptions>(options => options.BaseAddress = "https://depois.exemplo.com");

    // Act
    using var provedorAntes = antes.BuildServiceProvider();
    using var provedorDepois = depois.BuildServiceProvider();

    // Assert
    Assert.Equal("https://secao.exemplo.com", provedorAntes.GetRequiredService<IOptions<HttpClientOptions>>().Value.BaseAddress);
    Assert.Equal("https://depois.exemplo.com", provedorDepois.GetRequiredService<IOptions<HttpClientOptions>>().Value.BaseAddress);
  }

  // Testa se as novas tentativas informadas num PostConfigure à parte chegam ao handler de resiliência
  [Fact]
  public async Task AddTooarkHttpClient_WithRetryCountFromAPostConfigure_ShouldReachTheResilienceHandler()
  {
    // Arrange
    var handler = new FakeHttpMessageHandler(_ => FakeHttpMessageHandler.Empty(HttpStatusCode.ServiceUnavailable));
    var services = new ServiceCollection();
    services.AddTooarkHttpClient(options => options.RetryDelayMilliseconds = 1);
    services.PostConfigure<HttpClientOptions>(options => options.RetryCount = 0);
    services.AddHttpClient(HttpClientService.ClientName).ConfigurePrimaryHttpMessageHandler(() => handler);
    using var provider = services.BuildServiceProvider();

    // Act
    await Assert.ThrowsAsync<HttpRequestFailedException>(() =>
      provider.Service().GetAsync<string>("https://api.exemplo.com/", TestContext.Current.CancellationToken));

    // Assert: sem novas tentativas, uma chamada; com as três do padrão, seriam quatro
    Assert.Equal(1, handler.Calls);
  }

  // Testa se o tempo limite total informado num PostConfigure à parte chega ao cliente sem resiliência
  [Fact]
  public void AddTooarkHttpClient_WithTotalTimeoutFromAPostConfigure_ShouldReachTheClient()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkHttpClient(Configuracao(new() { ["HttpClient:Resilience"] = "false" }));
    services.PostConfigure<HttpClientOptions>(options => options.TotalTimeoutSeconds = 45);
    using var provider = services.BuildServiceProvider();

    // Act
    using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(HttpClientService.ClientName);

    // Assert
    Assert.Equal(TimeSpan.FromSeconds(45), client.Timeout);
  }

  // Testa se a rede liberada informada num PostConfigure à parte chega à guarda de saída
  [Fact]
  public async Task AddTooarkHttpClient_WithAllowedNetworkFromAPostConfigure_ShouldReachTheGuard()
  {
    // Arrange
    var handler = new FakeHttpMessageHandler(_ => FakeHttpMessageHandler.Empty(HttpStatusCode.OK));
    ServiceProvider Montar(bool liberar)
    {
      var services = new ServiceCollection();
      services.AddTooarkHttpClient(Configuracao(new()
      {
        ["HttpClient:Resilience"] = "false",
        ["HttpClient:OutboundGuard:Enabled"] = "true"
      }));

      if (liberar)
      {
        services.PostConfigure<HttpClientOptions>(options => options.OutboundGuard.AllowedNetworks = ["10.20.0.0/16"]);
      }

      services.AddHttpClient(HttpClientService.ClientName).ConfigurePrimaryHttpMessageHandler(() => handler);

      return services.BuildServiceProvider();
    }

    using var bloqueado = Montar(liberar: false);
    using var liberado = Montar(liberar: true);

    // Act
    using var semRede = bloqueado.GetRequiredService<IHttpClientFactory>().CreateClient(HttpClientService.ClientName);
    using var comRede = liberado.GetRequiredService<IHttpClientFactory>().CreateClient(HttpClientService.ClientName);
    var recusa = await Record.ExceptionAsync(() => semRede.GetAsync("http://10.20.0.5/", TestContext.Current.CancellationToken));
    using var resposta = await comRede.GetAsync("http://10.20.0.5/", TestContext.Current.CancellationToken);

    // Assert
    Assert.IsType<OutboundBlockedException>(recusa);
    Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
  }

  // Testa se a resiliência e a guarda, que decidem os handlers no registro, impedem o início quando mudam à parte
  [Theory]
  [InlineData("Resilience")]
  [InlineData("OutboundGuard.Enabled")]
  public void AddTooarkHttpClient_WithRegistrationOnlyOptionChangedApart_ShouldThrowOnStart(string opcao)
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkHttpClient();
    services.PostConfigure<HttpClientOptions>(options =>
    {
      if (opcao == "Resilience")
      {
        options.Resilience = false;
      }
      else
      {
        options.OutboundGuard.Enabled = true;
      }
    });

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Equal($"Options.HttpClient.RegistrationOnly;{opcao}", ex.Message);
  }

  // Testa se, sem host, uma opção inválida falha na primeira injeção do serviço, e não no registro
  [Fact]
  public void AddTooarkHttpClient_WithInvalidOptionAndWithoutHost_ShouldThrowOnFirstUse()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkHttpClient(options => options.RetryCount = 99);
    using var provider = services.BuildServiceProvider();

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => provider.GetRequiredService<IHttpClientService>());

    // Assert
    Assert.Contains("Options.HttpClient.RetryCountInvalid;0;10", ex.GetErrorMessages());
  }

  // Testa se a guarda em um cliente da aplicação falha no registro com uma rede liberada inválida
  [Fact]
  public void AddTooarkOutboundGuard_ShouldThrowOnRegistration_WhenNetworkIsInvalid()
  {
    // Arrange
    var builder = new ServiceCollection().AddHttpClient("webhooks");

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() =>
      builder.AddTooarkOutboundGuard(options => options.AllowedNetworks = ["rede-interna"]));

    // Assert
    Assert.Contains("Options.HttpClient.OutboundGuard.AllowedNetworkInvalid;rede-interna", ex.GetErrorMessages());
  }

  // Testa se a guarda em um cliente da aplicação entra ligada e troca o handler primário por um SocketsHttpHandler com o ConnectCallback
  [Fact]
  public void AddTooarkOutboundGuard_ShouldInstallConnectCallback()
  {
    // Arrange
    var services = new ServiceCollection();
    SocketsHttpHandler? primario = null;

    // Act
    services.AddHttpClient("webhooks")
      .AddTooarkOutboundGuard()
      .ConfigurePrimaryHttpMessageHandler((handler, _) => primario = handler as SocketsHttpHandler);
    using var provider = services.BuildServiceProvider();
    using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("webhooks");

    // Assert
    Assert.NotNull(primario?.ConnectCallback);
  }

  // Testa se um SocketsHttpHandler já configurado pela aplicação é mantido, só com o ConnectCallback da guarda
  [Fact]
  public void AddTooarkOutboundGuard_ShouldKeepConfiguredSocketsHttpHandler()
  {
    // Arrange
    var services = new ServiceCollection();
    var configurado = new SocketsHttpHandler { MaxConnectionsPerServer = 7, AllowAutoRedirect = false };
    HttpMessageHandler? primario = null;

    // Act
    services.AddHttpClient("webhooks")
      .ConfigurePrimaryHttpMessageHandler(() => configurado)
      .AddTooarkOutboundGuard()
      .ConfigurePrimaryHttpMessageHandler((handler, _) => primario = handler);
    using var provider = services.BuildServiceProvider();
    using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("webhooks");

    // Assert
    Assert.Same(configurado, primario);
    Assert.Equal(7, configurado.MaxConnectionsPerServer);
    Assert.False(configurado.AllowAutoRedirect);
    Assert.NotNull(configurado.ConnectCallback);
  }

  // Testa se um handler primário de outro tipo é substituído, porque só o SocketsHttpHandler tem o ConnectCallback
  [Fact]
  public void AddTooarkOutboundGuard_ShouldReplaceOtherPrimaryHandlerTypes()
  {
    // Arrange
    var services = new ServiceCollection();
    using var configurado = new HttpClientHandler();
    HttpMessageHandler? primario = null;

    // Act
    services.AddHttpClient("webhooks")
      .ConfigurePrimaryHttpMessageHandler(() => configurado)
      .AddTooarkOutboundGuard()
      .ConfigurePrimaryHttpMessageHandler((handler, _) => primario = handler);
    using var provider = services.BuildServiceProvider();
    using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("webhooks");

    // Assert
    Assert.NotNull(Assert.IsType<SocketsHttpHandler>(primario).ConnectCallback);
  }

  // Testa se a guarda desligada explicitamente não mexe no cliente
  [Fact]
  public void AddTooarkOutboundGuard_ShouldLeaveClientUntouched_WhenDisabled()
  {
    // Arrange
    var services = new ServiceCollection();
    var builder = services.AddHttpClient("webhooks");
    var antes = services.Count;

    // Act
    builder.AddTooarkOutboundGuard(options => options.Enabled = false);

    // Assert
    Assert.Equal(antes, services.Count);
  }
}
