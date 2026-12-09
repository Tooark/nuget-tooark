using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Instrumentation.AspNetCore;
using OpenTelemetry.Instrumentation.Http;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Tooark.Exceptions;
using Tooark.Observability;
using Tooark.Observability.Enums;
using Tooark.Observability.Injections;
using Tooark.Observability.Options;
using Tooark.Secrets.Configuration;
using Tooark.Secrets.Options;

namespace Tooark.Tests.Observability.Injections;

/// <summary>
/// O protocolo e o processador do OTLP lidos da configuração, e o endereço para onde cada sinal é exportado.
/// </summary>
/// <remarks>
/// Até a 4.8.0 o <c>"Protocol"</c> e o <c>"ExportProcessorType"</c> do <c>appsettings.json</c> eram ignorados em
/// silêncio (os tipos não tinham conversão a partir de texto para o binder), e o HTTP não recebia o caminho do
/// sinal. Os testes de rede fixam o que sai de fato pela conexão: conferir só as opções lidas não pega um
/// <c>POST</c> feito na raiz do coletor.
/// </remarks>
public class OtlpConfigurationTests
{
  #region Helpers

  // Monta a configuração da seção Observability a partir dos pares informados
  private static IConfiguration Configuration(params (string Key, string? Value)[] values) =>
    new ConfigurationBuilder()
      .AddInMemoryCollection(values.ToDictionary(pair => pair.Key, pair => pair.Value))
      .Build();

  // Registra a observabilidade e devolve as opções como o container as entrega
  private static ObservabilityOptions Register(IConfiguration configuration)
  {
    var services = new ServiceCollection();
    services.AddTooarkOpenTelemetry(configuration);

    using var provider = services.BuildServiceProvider();

    return provider.GetRequiredService<IOptions<ObservabilityOptions>>().Value;
  }

  /// <summary>
  /// Coletor de mentira: aceita conexões em uma porta local e guarda a primeira linha e os cabeçalhos de cada
  /// requisição.
  /// </summary>
  private sealed class FakeCollector : IDisposable
  {
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly List<string> _requestLines = [];
    private readonly List<string> _requestHeads = [];

    public FakeCollector()
    {
      _listener.Start();
      Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
      _ = Task.Run(AcceptAsync);
    }

    public int Port { get; }

    public string[] RequestLines
    {
      get
      {
        lock (_requestLines)
        {
          return [.. _requestLines];
        }
      }
    }

    // A linha de requisição e os cabeçalhos de cada requisição, sem o corpo
    public string[] RequestHeads
    {
      get
      {
        lock (_requestLines)
        {
          return [.. _requestHeads];
        }
      }
    }

    // Espera até as linhas recebidas satisfazerem a condição, ou até o tempo limite
    public async Task<string[]> WaitForAsync(Func<string[], bool> condition, CancellationToken cancellationToken)
    {
      for (var attempt = 0; attempt < 100 && !condition(RequestLines); attempt++)
      {
        await Task.Delay(100, cancellationToken);
      }

      return RequestLines;
    }

    private async Task AcceptAsync()
    {
      while (!_stop.IsCancellationRequested)
      {
        try
        {
          using var client = await _listener.AcceptTcpClientAsync(_stop.Token);
          var stream = client.GetStream();
          var buffer = new byte[4096];
          var read = await stream.ReadAsync(buffer, _stop.Token);
          var received = Encoding.ASCII.GetString(buffer, 0, read);
          var line = received.Split('\n')[0].Trim();
          var end = received.IndexOf("\r\n\r\n", StringComparison.Ordinal);

          // Conexão aberta e fechada sem enviar nada não é uma requisição
          if (line.Length == 0)
          {
            continue;
          }

          lock (_requestLines)
          {
            _requestLines.Add(line);
            _requestHeads.Add(end < 0 ? received : received[..end]);
          }

          // Responde só ao HTTP/1.1; a conexão gRPC (HTTP/2) é apenas registrada e fechada
          if (line.EndsWith("HTTP/1.1", StringComparison.Ordinal))
          {
            await stream.WriteAsync("HTTP/1.1 200 OK\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray(), _stop.Token);
          }
        }
        catch (Exception exception) when (exception is OperationCanceledException or IOException or SocketException or ObjectDisposedException)
        {
          // Conexão encerrada pelo exportador ou coletor parado: segue para a próxima
        }
      }
    }

    public void Dispose()
    {
      _stop.Cancel();
      _listener.Stop();
      _stop.Dispose();
    }
  }

  // Registra a observabilidade apontada para o coletor de mentira, gera um trace, uma métrica e um log e
  // devolve a primeira linha das requisições que chegaram
  private static async Task<string[]> ExportAsync(string protocol, string path, Func<string[], bool> expected)
  {
    using var collector = new FakeCollector();

    var services = new ServiceCollection();
    services.AddTooarkOpenTelemetry(Configuration(
      ("Observability:Enabled", "true"),
      ("Observability:ServiceName", "tests"),
      ("Observability:Otlp:Enabled", "true"),
      ("Observability:Otlp:Endpoint", $"http://127.0.0.1:{collector.Port}{path}"),
      ("Observability:Otlp:Protocol", protocol),
      ("Observability:Otlp:ExportProcessorType", "simple")
    ));

    using var provider = services.BuildServiceProvider();

    var tracerProvider = provider.GetRequiredService<TracerProvider>();
    var meterProvider = provider.GetRequiredService<MeterProvider>();
    var instrumentation = provider.GetRequiredService<TooarkInstrumentation>();

    using (var activity = instrumentation.ActivitySource.StartActivity("otlp-wire"))
    {
      activity?.SetTag("test", "wire");
    }

    instrumentation.Meter.CreateCounter<long>("otlp.wire").Add(1);
    provider.GetRequiredService<ILoggerFactory>().CreateLogger("otlp-wire").LogWarning("otlp wire");

    tracerProvider.ForceFlush(5000);
    meterProvider.ForceFlush(5000);

    return await collector.WaitForAsync(expected, TestContext.Current.CancellationToken);
  }

  #endregion

  #region Binding - Protocol and ExportProcessorType

  // O protocolo e o processador do OTLP global vêm da configuração
  [Theory]
  [InlineData("http", "simple")]
  [InlineData("grpc", "batch")]
  [InlineData("HTTP", "Simple")]
  [InlineData(" http ", " simple ")]
  public void AddTooarkOpenTelemetry_ShouldReadProtocolAndProcessor_FromConfiguration(string protocol, string processor)
  {
    // Arrange
    var configuration = Configuration(
      ("Observability:Enabled", "false"),
      ("Observability:Otlp:Protocol", protocol),
      ("Observability:Otlp:ExportProcessorType", processor)
    );

    // Act
    var options = Register(configuration);

    // Assert
    Assert.Same((EProtocolOtlp)protocol.Trim(), options.Otlp.Protocol);
    Assert.Same((EProcessorType)processor.Trim(), options.Otlp.ExportProcessorType);
  }

  // Sem as chaves, valem os padrões: gRPC e lote
  [Fact]
  public void AddTooarkOpenTelemetry_ShouldKeepDefaults_WhenProtocolAndProcessorAreNotSet()
  {
    // Arrange
    var configuration = Configuration(("Observability:Enabled", "false"));

    // Act
    var options = Register(configuration);

    // Assert
    Assert.Same(EProtocolOtlp.Grpc, options.Otlp.Protocol);
    Assert.Same(EProcessorType.Batch, options.Otlp.ExportProcessorType);
    Assert.Null(options.Tracing.Otlp?.Protocol);
  }

  // O nome do protocolo como o OpenTelemetry o escreve também é aceito
  [Fact]
  public void AddTooarkOpenTelemetry_ShouldAcceptHttpProtobuf_AsHttp()
  {
    // Arrange
    var configuration = Configuration(
      ("Observability:Enabled", "false"),
      ("Observability:Otlp:Protocol", "http/protobuf")
    );

    // Act
    var options = Register(configuration);

    // Assert
    Assert.Same(EProtocolOtlp.Http, options.Otlp.Protocol);
  }

  // O protocolo e o processador de um sinal vêm da configuração e valem só para ele
  [Fact]
  public void AddTooarkOpenTelemetry_ShouldReadSignalOverrides_FromConfiguration()
  {
    // Arrange
    var configuration = Configuration(
      ("Observability:Enabled", "false"),
      ("Observability:Otlp:Endpoint", "http://localhost:4317"),
      ("Observability:Tracing:Otlp:Protocol", "http"),
      ("Observability:Tracing:Otlp:Endpoint", "http://localhost:4318"),
      ("Observability:Metrics:Otlp:ExportProcessorType", "simple"),
      ("Observability:Logging:Otlp:Protocol", "grpc")
    );

    // Act
    var options = Register(configuration);
    var tracing = TooarkDependencyInjection.ResolveOtlpOptions(options, options.Tracing.Otlp);
    var metrics = TooarkDependencyInjection.ResolveOtlpOptions(options, options.Metrics.Otlp);
    var logging = TooarkDependencyInjection.ResolveOtlpOptions(options, options.Logging.Otlp);

    // Assert
    Assert.Same(EProtocolOtlp.Grpc, options.Otlp.Protocol);
    Assert.Same(EProtocolOtlp.Http, tracing.Protocol);
    Assert.Same(EProcessorType.Batch, tracing.ExportProcessorType);
    Assert.Same(EProtocolOtlp.Grpc, metrics.Protocol);
    Assert.Same(EProcessorType.Simple, metrics.ExportProcessorType);
    Assert.Same(EProtocolOtlp.Grpc, logging.Protocol);
  }

  // Um valor que não existe falha no registro com a exceção do Tooark, com ou sem a configuração estrita
  [Theory]
  [InlineData("Observability:Otlp:Protocol", "htp", null)]
  [InlineData("Observability:Otlp:Protocol", "htp", "false")]
  [InlineData("Observability:Otlp:Protocol", "htp", "true")]
  [InlineData("Observability:Otlp:Protocol", "HttpProtobuf", null)]
  [InlineData("Observability:Otlp:ExportProcessorType", "lote", null)]
  [InlineData("Observability:Otlp:ExportProcessorType", "lote", "true")]
  [InlineData("Observability:Tracing:Otlp:Protocol", "htp", null)]
  [InlineData("Observability:Tracing:Otlp:Protocol", "htp", "true")]
  [InlineData("Observability:Metrics:Otlp:ExportProcessorType", "lote", "false")]
  [InlineData("Observability:Logging:Otlp:Protocol", "htp", "true")]
  public void AddTooarkOpenTelemetry_ShouldFailWithTooarkException_WhenValueIsInvalid(string key, string value, string? strict)
  {
    // Arrange
    var services = new ServiceCollection();
    var configuration = Configuration(
      ("Tooark:StrictConfiguration", strict),
      ("Observability:Enabled", "false"),
      (key, value)
    );

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => services.AddTooarkOpenTelemetry(configuration));

    // Assert
    Assert.Equal($"Invalid.Parameter;{value}", exception.Message);
  }

  // O conversor que o binder usa só converte a partir de texto
  [Theory]
  [InlineData(typeof(EProtocolOtlp))]
  [InlineData(typeof(EProcessorType))]
  public void TypeConverter_ShouldConvertOnlyFromText(Type type)
  {
    // Arrange
    var converter = TypeDescriptor.GetConverter(type);

    // Act & Assert
    Assert.True(converter.CanConvertFrom(typeof(string)));
    Assert.False(converter.CanConvertFrom(typeof(int)));
    Assert.Throws<NotSupportedException>(() => converter.ConvertFrom(1));
  }

  #endregion

  #region ResolveOtlpEndpoint

  // No HTTP o caminho do sinal é acrescentado ao endereço; o que já termina no caminho de um sinal não muda
  [Theory]
  [InlineData("http://collector:4318", "http://collector:4318/v1/traces")]
  [InlineData("http://collector:4318/", "http://collector:4318/v1/traces")]
  [InlineData("https://gateway.example.com/otlp", "https://gateway.example.com/otlp/v1/traces")]
  [InlineData("https://gateway.example.com/otlp/", "https://gateway.example.com/otlp/v1/traces")]
  [InlineData("https://gateway.example.com/otlp?tenant=a", "https://gateway.example.com/otlp/v1/traces?tenant=a")]
  [InlineData("http://collector:4318/v1/traces", "http://collector:4318/v1/traces")]
  [InlineData("http://collector:4318/v1/traces/", "http://collector:4318/v1/traces/")]
  [InlineData("http://collector:4318/V1/Traces", "http://collector:4318/V1/Traces")]
  [InlineData("http://collector:4318/v1/metrics", "http://collector:4318/v1/metrics")]
  [InlineData("http://collector:4318/api/v2/otlp/v1/logs", "http://collector:4318/api/v2/otlp/v1/logs")]
  public void ResolveOtlpEndpoint_ShouldCompleteSignalPath_WhenProtocolIsHttp(string endpoint, string expected)
  {
    // Arrange
    var options = new OtlpOptions { Endpoint = endpoint, Protocol = "http" };

    // Act
    var resolved = TooarkDependencyInjection.ResolveOtlpEndpoint(options, TooarkDependencyInjection.OtlpTracesPath);

    // Assert
    Assert.Equal(expected, resolved.AbsoluteUri);
    Assert.Equal(endpoint, options.Endpoint);
  }

  // Cada sinal recebe o seu caminho a partir do mesmo endereço global
  [Theory]
  [InlineData(TooarkDependencyInjection.OtlpTracesPath, "http://collector:4318/v1/traces")]
  [InlineData(TooarkDependencyInjection.OtlpMetricsPath, "http://collector:4318/v1/metrics")]
  [InlineData(TooarkDependencyInjection.OtlpLogsPath, "http://collector:4318/v1/logs")]
  public void ResolveOtlpEndpoint_ShouldUseThePathOfEachSignal(string signalPath, string expected)
  {
    // Arrange
    var options = new OtlpOptions { Endpoint = "http://collector:4318", Protocol = "http" };

    // Act
    var resolved = TooarkDependencyInjection.ResolveOtlpEndpoint(options, signalPath);

    // Assert
    Assert.Equal(expected, resolved.AbsoluteUri);
  }

  // No gRPC o endereço é usado como foi informado
  [Theory]
  [InlineData("http://collector:4317")]
  [InlineData("http://collector:4317/otlp")]
  public void ResolveOtlpEndpoint_ShouldKeepTheEndpoint_WhenProtocolIsGrpc(string endpoint)
  {
    // Arrange
    var options = new OtlpOptions { Endpoint = endpoint, Protocol = "grpc" };

    // Act
    var resolved = TooarkDependencyInjection.ResolveOtlpEndpoint(options, TooarkDependencyInjection.OtlpTracesPath);

    // Assert
    Assert.Equal(new Uri(endpoint), resolved);
  }

  // O endereço inválido continua recusado com a chave de sempre
  [Theory]
  [InlineData(null)]
  [InlineData("/v1/traces")]
  public void ResolveOtlpEndpoint_ShouldFail_WhenEndpointIsInvalid(string? endpoint)
  {
    // Arrange
    var options = new OtlpOptions { Endpoint = endpoint, Protocol = "http" };

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(
      () => TooarkDependencyInjection.ResolveOtlpEndpoint(options, TooarkDependencyInjection.OtlpTracesPath));

    // Assert
    Assert.Equal("Options.Otlp.Endpoint.Invalid", exception.Message);
  }

  // O exportador de cada sinal recebe o endereço completo, e as opções resolvidas não são alteradas
  [Fact]
  public void ConfigureOtlpExporter_ShouldSetTheSignalEndpoint_WithoutChangingTheOptions()
  {
    // Arrange
    var options = new OtlpOptions { Endpoint = "http://collector:4318", Protocol = "http" };
    var traces = new OtlpExporterOptions();
    var metrics = new OtlpExporterOptions();
    var logs = new OtlpExporterOptions();

    // Act
    TooarkDependencyInjection.ConfigureOtlpExporter(traces, options, TooarkDependencyInjection.OtlpTracesPath);
    TooarkDependencyInjection.ConfigureOtlpExporter(metrics, options, TooarkDependencyInjection.OtlpMetricsPath);
    TooarkDependencyInjection.ConfigureOtlpExporter(logs, options, TooarkDependencyInjection.OtlpLogsPath);

    // Assert
    Assert.Equal("http://collector:4318/v1/traces", traces.Endpoint.AbsoluteUri);
    Assert.Equal("http://collector:4318/v1/metrics", metrics.Endpoint.AbsoluteUri);
    Assert.Equal("http://collector:4318/v1/logs", logs.Endpoint.AbsoluteUri);
    Assert.Equal(OtlpExportProtocol.HttpProtobuf, traces.Protocol);
    Assert.Equal("http://collector:4318", options.Endpoint);
  }

  #endregion

  #region Wire

  // Com "Protocol": "http" na configuração, cada sinal é enviado por HTTP para o seu caminho
  [Theory]
  [InlineData("", "/v1/traces", "/v1/metrics", "/v1/logs")]
  [InlineData("/otlp", "/otlp/v1/traces", "/otlp/v1/metrics", "/otlp/v1/logs")]
  public async Task Export_ShouldPostEachSignalToItsPath_WhenProtocolIsHttp(string path, string traces, string metrics, string logs)
  {
    // Arrange
    string[] expected = [$"POST {traces} HTTP/1.1", $"POST {metrics} HTTP/1.1", $"POST {logs} HTTP/1.1"];

    // Act
    var lines = await ExportAsync("http", path, received => expected.All(received.Contains));

    // Assert
    Assert.All(expected, line => Assert.Contains(line, lines));
    Assert.All(lines, line => Assert.Contains(line, expected));
  }

  // Com "Protocol": "grpc", ou sem a chave, a conexão é HTTP/2 (gRPC), e não um POST em HTTP/1.1
  [Fact]
  public async Task Export_ShouldUseHttp2_WhenProtocolIsGrpc()
  {
    // Act
    var lines = await ExportAsync("grpc", "", received => received.Length > 0);

    // Assert
    Assert.NotEmpty(lines);
    Assert.All(lines, line => Assert.Equal("PRI * HTTP/2.0", line));
  }

  #endregion

  #region Final options

  // Configuração base dos testes das opções finais: OTLP por HTTP, processador simples, sem coletor. Os pares
  // informados somam-se à base ou trocam o valor dela
  private static (string Key, string? Value)[] FinalBase(params (string Key, string? Value)[] extra)
  {
    var values = new Dictionary<string, string?>
    {
      ["Observability:ServiceName"] = "tests",
      ["Observability:ResourceAttributes:team"] = "a",
      ["Observability:Otlp:Enabled"] = "true",
      ["Observability:Otlp:Endpoint"] = "http://127.0.0.1:4318",
      ["Observability:Otlp:Protocol"] = "http",
      ["Observability:Otlp:ExportProcessorType"] = "simple"
    };

    foreach (var (key, value) in extra)
    {
      values[key] = value;
    }

    return [.. values.Select(pair => (pair.Key, pair.Value))];
  }

  // Gera um trace e uma métrica pelo container informado e descarrega os provedores
  private static void EmitTraceAndMetric(ServiceProvider provider)
  {
    var tracerProvider = provider.GetRequiredService<TracerProvider>();
    var meterProvider = provider.GetRequiredService<MeterProvider>();
    var instrumentation = provider.GetRequiredService<TooarkInstrumentation>();

    using (var activity = instrumentation.ActivitySource.StartActivity("otlp-final"))
    {
      activity?.SetTag("test", "final");
    }

    instrumentation.Meter.CreateCounter<long>("otlp.final").Add(1);

    tracerProvider.ForceFlush(5000);
    meterProvider.ForceFlush(5000);
  }

  // O endereço de um PostConfigure à parte vale para os traces e as métricas: nada vai para o endereço da seção
  [Fact]
  public async Task Export_ShouldUseTheEndpointOfASeparatePostConfigure_ForTracesAndMetrics()
  {
    // Arrange
    using var sectionCollector = new FakeCollector();
    using var finalCollector = new FakeCollector();
    string[] expected = ["POST /v1/traces HTTP/1.1", "POST /v1/metrics HTTP/1.1"];
    var services = new ServiceCollection();
    services.AddTooarkOpenTelemetry(Configuration(FinalBase(
      ("Observability:Otlp:Endpoint", $"http://127.0.0.1:{sectionCollector.Port}"),
      ("Observability:Logging:Otlp:Enabled", "false")
    )));
    services.PostConfigure<ObservabilityOptions>(options => options.Otlp.Endpoint = $"http://127.0.0.1:{finalCollector.Port}");

    // Act
    using (var provider = services.BuildServiceProvider())
    {
      EmitTraceAndMetric(provider);
    }

    var lines = await finalCollector.WaitForAsync(received => expected.All(received.Contains), TestContext.Current.CancellationToken);

    // Assert
    Assert.All(expected, line => Assert.Contains(line, lines));
    Assert.Empty(sectionCollector.RequestLines);
  }

  // O intervalo de exportação de um PostConfigure à parte vale: a métrica sai sem o ForceFlush
  [Fact]
  public async Task Export_ShouldUseTheExportIntervalOfASeparatePostConfigure()
  {
    // Arrange
    using var collector = new FakeCollector();
    var services = new ServiceCollection();
    services.AddTooarkOpenTelemetry(Configuration(FinalBase(
      ("Observability:Otlp:Endpoint", $"http://127.0.0.1:{collector.Port}"),
      ("Observability:Tracing:Enabled", "false"),
      ("Observability:Logging:Enabled", "false")
    )));
    services.PostConfigure<ObservabilityOptions>(options => options.Metrics.ExportIntervalMilliseconds = 200);

    // Act
    using var provider = services.BuildServiceProvider();
    provider.GetRequiredService<MeterProvider>();
    provider.GetRequiredService<TooarkInstrumentation>().Meter.CreateCounter<long>("otlp.interval").Add(1);

    var lines = await collector.WaitForAsync(
      received => received.Contains("POST /v1/metrics HTTP/1.1"), TestContext.Current.CancellationToken);

    // Assert
    Assert.Contains("POST /v1/metrics HTTP/1.1", lines);
  }

  // Um Configure<OtlpExporterOptions> sem nome, da aplicação, continua chegando aos exportadores dos três sinais
  [Fact]
  public void Export_ShouldKeepAnUnnamedOtlpExporterConfigure_ForTheThreeSignals()
  {
    // Arrange
    var calls = 0;
    var services = new ServiceCollection();
    services.AddTooarkOpenTelemetry(Configuration(FinalBase()));
    services.Configure<OtlpExporterOptions>(exporter => exporter.HttpClientFactory = () =>
    {
      Interlocked.Increment(ref calls);
      return new HttpClient();
    });

    // Act
    using (var provider = services.BuildServiceProvider())
    {
      provider.GetRequiredService<TracerProvider>();
      provider.GetRequiredService<MeterProvider>();
      provider.GetRequiredService<ILoggerFactory>().CreateLogger("otlp-unnamed");
    }

    // Assert
    Assert.Equal(3, calls);
  }

  // Um Configure<ObservabilityOptions> à parte que depende do log não trava a aplicação, e o valor dele chega às
  // opções que os traces leem
  [Fact]
  public async Task Logging_ShouldNotDeadlock_WhenASeparateConfigureDependsOnLogging()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkOpenTelemetry(Configuration(FinalBase(("Observability:Logging:Otlp:Enabled", "false"))));
    services.AddOptions<ObservabilityOptions>()
      .Configure<ILogger<OtlpConfigurationTests>>((options, logger) => options.Otlp.Headers = "x-tenant=a");

    using var provider = services.BuildServiceProvider();

    // Act: com tempo limite, para que um travamento falhe o teste em vez de prender a execução
    var headers = await Task.Run(() =>
    {
      provider.GetRequiredService<ILoggerFactory>().CreateLogger("otlp-deadlock").LogWarning("otlp deadlock");
      provider.GetRequiredService<TracerProvider>();
      provider.GetRequiredService<IStartupValidator>().Validate();

      return provider.GetRequiredService<IOptions<ObservabilityOptions>>().Value.Otlp.Headers;
    }, TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("x-tenant=a", headers);
  }

  // Um Configure<MetricReaderOptions> sem nome, da aplicação, chega às opções nomeadas do leitor de métricas, junto com
  // o intervalo do Tooark
  [Fact]
  public void Export_ShouldKeepAnUnnamedMetricReaderConfigure()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkOpenTelemetry(Configuration(FinalBase(("Observability:Metrics:ExportIntervalMilliseconds", "1500"))));
    services.Configure<MetricReaderOptions>(reader => reader.TemporalityPreference = MetricReaderTemporalityPreference.Delta);

    // Act
    using var provider = services.BuildServiceProvider();
    provider.GetRequiredService<MeterProvider>();
    var reader = provider.GetRequiredService<IOptionsMonitor<MetricReaderOptions>>().Get(TooarkDependencyInjection.OtlpMetricsExporterName);

    // Assert
    Assert.Equal(MetricReaderTemporalityPreference.Delta, reader.TemporalityPreference);
    Assert.Equal(1500, reader.PeriodicExportingMetricReaderOptions.ExportIntervalMilliseconds);
  }

  // O sampler do ConfigureTracing continua vencendo o do Tooark, que agora lê as opções finais
  [Fact]
  public void Tracing_ShouldKeepTheSamplerOfConfigureTracing()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkOpenTelemetry(
      Configuration(("Observability:ServiceName", $"sampler-{Guid.NewGuid():N}"), ("Observability:Tracing:SamplingRatio", "1")),
      options => options.ConfigureTracing = builder => builder.SetSampler(new AlwaysOffSampler()));

    // Act
    using var provider = services.BuildServiceProvider();
    provider.GetRequiredService<TracerProvider>();
    using var activity = provider.GetRequiredService<TooarkInstrumentation>().ActivitySource.StartActivity("sampled");

    // Assert
    Assert.False(activity?.Recorded ?? false);
  }

  // Uma fonte de configuração que muda os valores depois do registro, antes da primeira leitura: o que os traces leem
  // das opções finais vale, e a chave decidida no registro impede a aplicação de subir, porque o registro já decidiu
  [Fact]
  public void StartCheck_ShouldUseTheFinalValue_AndRejectARegistrationOnlyKey_ChangedInTheConfigurationAfterTheRegistration()
  {
    // Arrange
    var accepted = (IConfigurationRoot)Configuration(FinalBase());
    var rejected = (IConfigurationRoot)Configuration(FinalBase());
    var acceptedServices = new ServiceCollection();
    var rejectedServices = new ServiceCollection();
    acceptedServices.AddTooarkOpenTelemetry(accepted);
    rejectedServices.AddTooarkOpenTelemetry(rejected);
    accepted["Observability:Tracing:SamplingRatio"] = "0.2";
    rejected["Observability:Tracing:AdditionalSources:0"] = "Module";

    using var acceptedProvider = acceptedServices.BuildServiceProvider();
    using var rejectedProvider = rejectedServices.BuildServiceProvider();

    // Act
    acceptedProvider.GetRequiredService<IStartupValidator>().Validate();
    var exception = Assert.Throws<InternalServerErrorException>(() => rejectedProvider.GetRequiredService<IStartupValidator>().Validate());

    // Assert
    Assert.Equal(0.2, acceptedProvider.GetRequiredService<IOptions<ObservabilityOptions>>().Value.Tracing.SamplingRatio);
    Assert.Equal("Options.Observability.RegistrationOnly;Tracing.AdditionalSources", exception.Message);
  }

  // A razão de amostragem de um PostConfigure à parte vale: com zero, o trace novo não é gravado
  [Fact]
  public void Tracing_ShouldUseTheSamplingRatioOfASeparatePostConfigure()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkOpenTelemetry(Configuration(
      ("Observability:ServiceName", $"sampling-{Guid.NewGuid():N}"),
      ("Observability:Tracing:SamplingRatio", "1")
    ));
    services.PostConfigure<ObservabilityOptions>(options => options.Tracing.SamplingRatio = 0);

    // Act
    using var provider = services.BuildServiceProvider();
    provider.GetRequiredService<TracerProvider>();
    using var activity = provider.GetRequiredService<TooarkInstrumentation>().ActivitySource.StartActivity("sampled");

    // Assert
    Assert.False(activity?.Recorded ?? false);
  }

  // Os caminhos ignorados e os cabeçalhos sensíveis de um PostConfigure à parte chegam à instrumentação
  [Fact]
  public void Tracing_ShouldUseTheFiltersAndSensitiveHeadersOfASeparatePostConfigure()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkOpenTelemetry(Configuration(("Observability:ServiceName", "tests")));
    services.PostConfigure<ObservabilityOptions>(options =>
    {
      options.Tracing.IgnorePaths = [.. options.Tracing.IgnorePaths, "/private"];
      options.Tracing.DataSensitive.SensitiveRequestHeaders = [.. options.Tracing.DataSensitive.SensitiveRequestHeaders, "x-tenant-secret"];
    });

    using var provider = services.BuildServiceProvider();
    provider.GetRequiredService<TracerProvider>();
    var aspNet = provider.GetRequiredService<IOptionsMonitor<AspNetCoreTraceInstrumentationOptions>>().Get(Microsoft.Extensions.Options.Options.DefaultName);
    var httpClient = provider.GetRequiredService<IOptionsMonitor<HttpClientTraceInstrumentationOptions>>().Get(Microsoft.Extensions.Options.Options.DefaultName);
    var context = new DefaultHttpContext();
    context.Request.Path = "/private/report";
    using var request = new HttpRequestMessage(HttpMethod.Get, "http://localhost/");
    request.Headers.Add("x-tenant-secret", "s3cr3t");
    using var activity = new Activity("enrich").Start();

    // Act
    var traced = aspNet.Filter!(context);
    httpClient.EnrichWithHttpRequestMessage!(activity, request);

    // Assert
    Assert.False(traced);
    Assert.Equal("[REDACTED]", activity.GetTagItem("http.request.header.x-tenant-secret"));
  }

  // O endpoint ou os cabeçalhos inválidos de um PostConfigure à parte impedem a aplicação de subir
  [Theory]
  [InlineData("endpoint", "Options.Otlp.Endpoint.Invalid")]
  [InlineData("headers", "Options.Otlp.Headers.Invalid;1")]
  public void StartCheck_ShouldRejectAnInvalidExporterValue_FromASeparatePostConfigure(string value, string expected)
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkOpenTelemetry(Configuration(FinalBase(("Observability:Logging:Otlp:Enabled", "false"))));
    services.PostConfigure<ObservabilityOptions>(options =>
    {
      if (value == "endpoint")
      {
        options.Otlp.Endpoint = "not-a-uri";
      }
      else
      {
        options.Otlp.Headers = "sem-igual";
      }
    });

    using var provider = services.BuildServiceProvider();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => provider.GetRequiredService<IStartupValidator>().Validate());

    // Assert
    Assert.Equal(expected, exception.Message);
  }

  // Sem host, o registro sem endpoint não falha: a falha chega quando o provedor de traces é montado
  [Fact]
  public void StartCheck_WithoutHost_ShouldFailWhenTheTracerProviderIsBuilt_WhenTheEndpointIsMissing()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkOpenTelemetry(Configuration(
      ("Observability:ServiceName", "tests"),
      ("Observability:Otlp:Enabled", "true"),
      ("Observability:Logging:Enabled", "false")
    ));

    using var provider = services.BuildServiceProvider();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => provider.GetRequiredService<TracerProvider>());

    // Assert
    Assert.Equal("Options.Otlp.Endpoint.Invalid", exception.Message);
  }

  // Os logs usam as opções do registro: sem endpoint nelas, a falha diz onde informá-lo
  [Fact]
  public void Logging_ShouldFailWithRegistrationOnly_WhenTheEndpointIsMissingAtRegistration()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkOpenTelemetry(Configuration(
      ("Observability:ServiceName", "tests"),
      ("Observability:Otlp:Enabled", "true"),
      ("Observability:Tracing:Enabled", "false"),
      ("Observability:Metrics:Enabled", "false")
    ));
    services.PostConfigure<ObservabilityOptions>(options => options.Otlp.Endpoint = "http://127.0.0.1:4318");

    using var provider = services.BuildServiceProvider();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => provider.GetRequiredService<ILoggerFactory>());

    // Assert
    Assert.Equal("Options.Observability.RegistrationOnly;Otlp.Endpoint", exception.Message);
  }

  // Mudanças à parte nas opções decididas no registro, pelo caminho da opção na mensagem
  private static readonly Dictionary<string, Action<ObservabilityOptions>> RegistrationOnlyChanges = new()
  {
    ["Enabled"] = options => options.Enabled = false,
    ["ServiceName"] = options => options.ServiceName = "other",
    ["ServiceVersion"] = options => options.ServiceVersion = "9.9.9",
    ["ServiceInstanceId"] = options => options.ServiceInstanceId = "instance-2",
    ["ResourceAttributes"] = options => options.ResourceAttributes["team"] = "b",
    ["ConfigureResource"] = options => options.ConfigureResource = _ => { },
    ["UseConsoleExporterInDevelopment"] = options => options.UseConsoleExporterInDevelopment = false,
    ["Otlp.Enabled"] = options => options.Otlp.Enabled = false,
    ["Tracing.Enabled"] = options => options.Tracing.Enabled = false,
    ["Tracing.ActivitySourceName"] = options => options.Tracing.ActivitySourceName = "Other",
    ["Tracing.AdditionalSources"] = options => options.Tracing.AdditionalSources = ["Module"],
    ["Tracing.Otlp.Enabled"] = options => options.Tracing.Otlp = new OtlpOverrideOptions { Enabled = false },
    ["ConfigureTracing"] = options => options.ConfigureTracing = _ => { },
    ["Metrics.Enabled"] = options => options.Metrics.Enabled = false,
    ["Metrics.RuntimeMetricsEnabled"] = options => options.Metrics.RuntimeMetricsEnabled = false,
    ["Metrics.ProcessMetricsEnabled"] = options => options.Metrics.ProcessMetricsEnabled = false,
    ["Metrics.MeterName"] = options => options.Metrics.MeterName = "Other",
    ["Metrics.AdditionalMeters"] = options => options.Metrics.AdditionalMeters = ["Module"],
    ["Metrics.Otlp.Enabled"] = options => options.Metrics.Otlp = new OtlpOverrideOptions { Enabled = false },
    ["ConfigureMetrics"] = options => options.ConfigureMetrics = _ => { },
    ["Logging.Enabled"] = options => options.Logging.Enabled = false,
    ["Logging.IncludeFormattedMessage"] = options => options.Logging.IncludeFormattedMessage = false,
    ["Logging.IncludeScopes"] = options => options.Logging.IncludeScopes = false,
    ["Logging.ParseStateValues"] = options => options.Logging.ParseStateValues = false,
    ["Logging.Otlp.Enabled"] = options => options.Logging.Otlp = new OtlpOverrideOptions { Enabled = false },
    ["ConfigureLogging"] = options => options.ConfigureLogging = _ => { },
    ["Otlp.Protocol"] = options => options.Otlp.Protocol = "grpc",
    ["Otlp.Endpoint"] = options => options.Otlp.Endpoint = "http://127.0.0.1:4319",
    ["Otlp.ExportProcessorType"] = options => options.Otlp.ExportProcessorType = "batch",
    ["Otlp.ServerlessOptimized"] = options => options.Otlp.ServerlessOptimized = true,
    ["Otlp.Headers"] = options => options.Otlp.Headers = "x-tenant=a",
    ["Otlp.Batch.MaxQueueSize"] = options => options.Otlp.Batch.MaxQueueSize = 100,
    ["Otlp.Batch.ScheduledDelayMilliseconds"] = options => options.Otlp.Batch.ScheduledDelayMilliseconds = 100,
    ["Otlp.Batch.ExporterTimeoutMilliseconds"] = options => options.Otlp.Batch.ExporterTimeoutMilliseconds = 100,
    ["Otlp.Batch.MaxExportBatchSize"] = options => options.Otlp.Batch.MaxExportBatchSize = 100,
    ["Logging.Otlp.Headers"] = options => options.Logging.Otlp = new OtlpOverrideOptions { Headers = "x-tenant=a" },
    ["Logging.Otlp.Endpoint"] = options => options.Logging.Otlp = new OtlpOverrideOptions { Endpoint = "http://127.0.0.1:4319" },
  };

  public static TheoryData<string> RegistrationOnlyOptions => [.. RegistrationOnlyChanges.Keys];

  // Uma opção decidida no registro, mudada num PostConfigure à parte, impede a aplicação de subir com o nome dela
  [Theory]
  [MemberData(nameof(RegistrationOnlyOptions))]
  public void StartCheck_ShouldRejectARegistrationOnlyOption_ChangedInASeparatePostConfigure(string option)
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkOpenTelemetry(Configuration(FinalBase()));
    services.PostConfigure(RegistrationOnlyChanges[option]);

    using var provider = services.BuildServiceProvider();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => provider.GetRequiredService<IStartupValidator>().Validate());

    // Assert
    Assert.Equal($"Options.Observability.RegistrationOnly;{option}", exception.Message);
  }

  // As configurações do exportador mudadas à parte valem quando os logs não exportam por OTLP
  [Fact]
  public void StartCheck_ShouldAcceptExporterSettings_FromASeparatePostConfigure_WhenLogsDoNotExportByOtlp()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkOpenTelemetry(Configuration(FinalBase(("Observability:Logging:Otlp:Enabled", "false"))));
    services.PostConfigure<ObservabilityOptions>(options =>
    {
      options.Otlp.Endpoint = "http://127.0.0.1:4319";
      options.Otlp.Headers = "x-tenant=a";
      options.Otlp.ExportProcessorType = "batch";
      options.Otlp.Batch.MaxQueueSize = 100;
      options.Metrics.ExportIntervalMilliseconds = 1000;
      options.Tracing.SamplingRatio = 0.5;
      options.AllowSensitiveData = true;
    });

    using var provider = services.BuildServiceProvider();

    // Act
    var exception = Record.Exception(() => provider.GetRequiredService<IStartupValidator>().Validate());

    // Assert
    Assert.Null(exception);
  }

  // Repetir à parte os mesmos valores do registro, ou um nome com espaços na seção, não é mudança
  [Fact]
  public void StartCheck_ShouldAcceptTheSameValues_AndAServiceNameWithSpaces()
  {
    // Arrange
    var calls = 0;
    var services = new ServiceCollection();
    services.AddTooarkOpenTelemetry(
      Configuration(FinalBase(("Observability:ServiceName", " api "), ("Observability:Tracing:AdditionalSources:0", "Module"))),
      options => options.ConfigureTracing = _ => calls++);
    services.PostConfigure<ObservabilityOptions>(options =>
    {
      options.Tracing.AdditionalSources = ["Module"];
      options.ResourceAttributes = new Dictionary<string, string> { ["team"] = "a" };
    });

    using var provider = services.BuildServiceProvider();

    // Act
    var exception = Record.Exception(() => provider.GetRequiredService<IStartupValidator>().Validate());

    // Assert
    Assert.Null(exception);
    Assert.Equal("api", provider.GetRequiredService<TooarkInstrumentation>().ServiceName);
  }

  // Depois da conferência do início, a recarga da seção não chega às opções: o monitor segue entregando o valor
  // conferido, sem lançar a exceção de um endpoint inválido ou de uma chave desconhecida
  [Fact]
  public void StartCheck_ShouldKeepTheCheckedValue_WhenTheSectionReloads()
  {
    // Arrange
    var configuration = (IConfigurationRoot)Configuration(FinalBase());
    var services = new ServiceCollection();
    services.AddTooarkOpenTelemetry(configuration);

    using var provider = services.BuildServiceProvider();
    provider.GetRequiredService<IStartupValidator>().Validate();
    var monitor = provider.GetRequiredService<IOptionsMonitor<ObservabilityOptions>>();

    // Act
    var started = monitor.CurrentValue;
    configuration["Observability:Otlp:Endpoint"] = "not-a-uri";
    configuration["Observability:Tracing:Enabled"] = "false";
    configuration["Observability:Desconhecida"] = "valor";
    var reload = Record.Exception(configuration.Reload);
    var exception = Record.Exception(() => monitor.CurrentValue);

    // Assert
    Assert.Null(reload);
    Assert.Null(exception);
    Assert.Same(started, monitor.CurrentValue);
    Assert.NotEqual("not-a-uri", monitor.CurrentValue.Otlp.Endpoint);
    Assert.True(monitor.CurrentValue.Tracing.Enabled);
  }

  // Com o services.Configure<ObservabilityOptions>(seção) da aplicação, o change token da seção avisa o monitor a cada
  // recarga. A leitura estrita da seção, que lançaria a chave desconhecida dentro do aviso, não roda de novo: o monitor
  // e um IOptionsSnapshot de um escopo novo entregam o valor conferido no início
  [Fact]
  public void StartCheck_ShouldNotThrowFromTheReload_WhenTheApplicationBindsTheSectionAndAnUnknownKeyArrives()
  {
    // Arrange
    var configuration = (IConfigurationRoot)Configuration(FinalBase(("Observability:Tracing:SamplingRatio", "0.5")));
    var services = new ServiceCollection();
    services.AddTooarkOpenTelemetry(configuration);
    services.Configure<ObservabilityOptions>(configuration.GetSection(ObservabilityOptions.Section));

    using var provider = services.BuildServiceProvider();
    provider.GetRequiredService<IStartupValidator>().Validate();
    var monitor = provider.GetRequiredService<IOptionsMonitor<ObservabilityOptions>>();
    var started = monitor.CurrentValue;
    var changes = 0;
    using var listener = monitor.OnChange(_ => changes++);

    // Act
    configuration["Observability:SampligRatio"] = "1";
    configuration["Observability:Tracing:SamplingRatio"] = "0.25";
    var reload = Record.Exception(configuration.Reload);
    using var scope = provider.CreateScope();
    var snapshot = Record.Exception(() => scope.ServiceProvider.GetRequiredService<IOptionsSnapshot<ObservabilityOptions>>().Value);

    // Assert
    Assert.Null(reload);
    Assert.Null(snapshot);
    Assert.Equal(1, changes);
    Assert.Same(started, monitor.CurrentValue);
    Assert.Same(started, scope.ServiceProvider.GetRequiredService<IOptionsSnapshot<ObservabilityOptions>>().Value);
    Assert.Equal(0.5, monitor.CurrentValue.Tracing.SamplingRatio);
  }

  #endregion

  #region Collector credential from a Tooark.Secrets source

  /// <summary>
  /// Cofre de mentira sobre a base das fontes do Tooark.Secrets, com as entradas já sem o prefixo, como os provedores
  /// as entregam.
  /// </summary>
  /// <param name="entries">As entradas do cofre.</param>
  private sealed class FakeVaultSource(params SecretEntry[] entries)
    : SecretsConfigurationProvider(new SecretsOptions(), "Falso"), IConfigurationSource
  {
    public IConfigurationProvider Build(IConfigurationBuilder builder) => this;

    protected override Task<IReadOnlyList<SecretEntry>> LoadEntriesAsync(CancellationToken cancellationToken) =>
      Task.FromResult<IReadOnlyList<SecretEntry>>(entries);
  }

  // A credencial do coletor numa fonte do Tooark.Secrets adicionada antes do registro chega à seção e sai no envio dos
  // logs, que usam as opções do registro: o caminho indicado para os cabeçalhos com os logs exportando por OTLP
  [Fact]
  public async Task Export_ShouldSendTheHeadersOfATooarkSecretsSourceAddedBeforeTheRegistration_WithTheLogs()
  {
    // Arrange
    using var collector = new FakeCollector();
    var configuration = new ConfigurationBuilder()
      .AddInMemoryCollection(FinalBase(
        ("Observability:Otlp:Endpoint", $"http://127.0.0.1:{collector.Port}"),
        ("Observability:Tracing:Enabled", "false"),
        ("Observability:Metrics:Enabled", "false")
      ).ToDictionary(pair => pair.Key, pair => pair.Value))
      .Add(new FakeVaultSource(new SecretEntry("Observability/Otlp/Headers", "x-api-key=do-cofre")))
      .Build();

    var services = new ServiceCollection();
    services.AddTooarkOpenTelemetry(configuration);

    // Act
    using (var provider = services.BuildServiceProvider())
    {
      provider.GetRequiredService<IStartupValidator>().Validate();
      provider.GetRequiredService<ILoggerFactory>().CreateLogger("otlp-secrets").LogWarning("otlp secrets");
    }

    await collector.WaitForAsync(
      received => received.Contains("POST /v1/logs HTTP/1.1"), TestContext.Current.CancellationToken);

    // Assert
    var logs = Assert.Single(collector.RequestHeads, head => head.StartsWith("POST /v1/logs HTTP/1.1", StringComparison.Ordinal));
    Assert.Contains("x-api-key: do-cofre", logs, StringComparison.OrdinalIgnoreCase);
  }

  // A mesma fonte adicionada depois do registro não chega aos logs, já montados com a seção anterior: a aplicação não
  // sobe, com a opção na mensagem, em vez de exportar sem a credencial
  [Fact]
  public void StartCheck_ShouldRejectTheHeadersOfATooarkSecretsSourceAddedAfterTheRegistration_WhenLogsExportByOtlp()
  {
    // Arrange
    var configuration = new ConfigurationManager();
    configuration.AddInMemoryCollection(FinalBase().ToDictionary(pair => pair.Key, pair => pair.Value));

    var services = new ServiceCollection();
    services.AddTooarkOpenTelemetry(configuration);
    ((IConfigurationBuilder)configuration).Add(new FakeVaultSource(new SecretEntry("Observability/Otlp/Headers", "x-api-key=do-cofre")));

    using var provider = services.BuildServiceProvider();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => provider.GetRequiredService<IStartupValidator>().Validate());

    // Assert
    Assert.Equal("Options.Observability.RegistrationOnly;Otlp.Headers", exception.Message);
  }

  #endregion
}
