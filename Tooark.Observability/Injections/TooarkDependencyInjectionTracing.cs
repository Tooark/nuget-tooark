using System.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Exporter;
using OpenTelemetry.Instrumentation.AspNetCore;
using OpenTelemetry.Instrumentation.Http;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Tooark.Observability.Options;

namespace Tooark.Observability.Injections;

/// <summary>
/// Classe para adicionar configurações de Tracing ao TracerProviderBuilder.
/// </summary>
public static partial class TooarkDependencyInjection
{
  #region Configure Tracing

  /// <summary>
  /// Configura o TracerProviderBuilder.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Adiciona instrumentations, sources, sampling e exportadores conforme as opções fornecidas.
  /// </para>
  /// <para>
  /// O que é registrado (as fontes, os exportadores e o callback <c>ConfigureTracing</c>) vem de
  /// <paramref name="options"/>. O sampler, os filtros e o tratamento de dados sensíveis da instrumentação e as
  /// configurações do exportador OTLP vêm de <paramref name="current"/> quando o OpenTelemetry monta o provedor.
  /// </para>
  /// </remarks>
  /// <param name="builder">TracerProviderBuilder a ser configurado.</param>
  /// <param name="options">Opções de Observability do registro.</param>
  /// <param name="resourceBuilder">ResourceBuilder configurado.</param>
  /// <param name="isDevelopment">Indica se está em ambiente de desenvolvimento.</param>
  /// <param name="current">
  /// Leitura das opções finais no provedor de serviços; sem ela, valem as <paramref name="options"/>.
  /// </param>
  internal static void ConfigureTracing(
    TracerProviderBuilder builder,
    ObservabilityOptions options,
    ResourceBuilder resourceBuilder,
    bool isDevelopment,
    Func<IServiceProvider, ObservabilityOptions>? current = null
  )
  {
    current ??= _ => options;

    // Configura o resource
    builder.SetResourceBuilder(resourceBuilder);

    // Adiciona instrumentação padrão (ASP.NET Core e HTTP Client), com as opções lidas das opções finais
    builder.AddAspNetCoreInstrumentation();
    builder.AddHttpClientInstrumentation();
    builder.ConfigureServices(services =>
    {
      services.AddOptions<AspNetCoreTraceInstrumentationOptions>()
        .Configure<IServiceProvider>((aspNetOptions, provider) => ConfigureAspNetCoreInstrumentation(aspNetOptions, current(provider)));
      services.AddOptions<HttpClientTraceInstrumentationOptions>()
        .Configure<IServiceProvider>((httpClientOptions, provider) => ConfigureHttpClientInstrumentation(httpClientOptions, current(provider)));
    });

    // Adiciona sources padrão e customizadas
    builder.AddSource(options.Tracing.ActivitySourceName);

    // O nome padrão segue registrado quando a fonte principal recebeu outro nome (o do serviço, por exemplo):
    // um ActivitySource("Tooark") criado pela aplicação continua sendo capturado
    if (!string.Equals(options.Tracing.ActivitySourceName, TooarkInstrumentation.DefaultName, StringComparison.Ordinal))
    {
      builder.AddSource(TooarkInstrumentation.DefaultName);
    }

    foreach (var source in options.Tracing.AdditionalSources)
    {
      builder.AddSource(source);
    }

    // Configura sampling, com a razão das opções finais
    builder.SetSampler(provider => CreateSampler(current(provider)));

    // Configura exportadores
    ConfigureTracingExporters(builder, options, isDevelopment, current);

    // Aplica configurações customizadas
    options.ConfigureTracing?.Invoke(builder);
  }

  /// <summary>
  /// Configura a instrumentação do ASP.NET Core.
  /// </summary>
  /// <param name="aspNetOptions">Opções da instrumentação.</param>
  /// <param name="options">Opções de Observability.</param>
  internal static void ConfigureAspNetCoreInstrumentation(AspNetCoreTraceInstrumentationOptions aspNetOptions, ObservabilityOptions options)
  {
    // Registra exceções como evento + tags no span
    aspNetOptions.RecordException = true;

    // Habilita suporte a SignalR e Blazor
    aspNetOptions.EnableAspNetCoreSignalRSupport = true;
    aspNetOptions.EnableRazorComponentsSupport = true;

    // Filtra paths conforme configuração
    aspNetOptions.Filter = BuildAspNetCoreFilter(options);

    // Remove dados sensíveis dos atributos
    aspNetOptions.EnrichWithHttpRequest = BuildAspNetCoreEnricher(options);
  }

  /// <summary>
  /// Configura a instrumentação do HTTP Client.
  /// </summary>
  /// <param name="httpClientOptions">Opções da instrumentação.</param>
  /// <param name="options">Opções de Observability.</param>
  internal static void ConfigureHttpClientInstrumentation(HttpClientTraceInstrumentationOptions httpClientOptions, ObservabilityOptions options)
  {
    // Registra exceções como evento + tags no span
    httpClientOptions.RecordException = true;

    // Remove dados sensíveis dos atributos
    httpClientOptions.EnrichWithHttpRequestMessage = BuildHttpClientEnricher(options);
  }

  /// <summary>
  /// Cria o sampler dos traces: segue a decisão do pai e, sem pai, grava a razão configurada.
  /// </summary>
  /// <param name="options">Opções de Observability.</param>
  /// <returns>O sampler.</returns>
  internal static Sampler CreateSampler(ObservabilityOptions options) =>
    new ParentBasedSampler(new TraceIdRatioBasedSampler(options.Tracing.SamplingRatio));

  #endregion

  #region Configure OTLP Exporter

  /// <summary>
  /// Configura os exportadores de tracing.
  /// </summary>
  /// <remarks>
  /// Se o exportador OTLP é registrado vem de <paramref name="options"/>. As configurações dele (endpoint, protocolo,
  /// cabeçalhos, processador e lote) vêm das opções finais, lidas quando o OpenTelemetry monta o provedor; o endpoint
  /// inválido falha ali, ou antes, na conferência do início da aplicação.
  /// </remarks>
  /// <param name="builder">TracerProviderBuilder a ser configurado.</param>
  /// <param name="options">Opções de Observability do registro.</param>
  /// <param name="isDevelopment">Indica se está em ambiente de desenvolvimento.</param>
  /// <param name="current">
  /// Leitura das opções finais no provedor de serviços; sem ela, valem as <paramref name="options"/>.
  /// </param>
  internal static void ConfigureTracingExporters(
    TracerProviderBuilder builder,
    ObservabilityOptions options,
    bool isDevelopment,
    Func<IServiceProvider, ObservabilityOptions>? current = null
  )
  {
    current ??= _ => options;

    var effectiveOtlpOptions = ResolveOtlpOptions(options, options.Tracing.Otlp);

    // Rastreia se algum exportador foi configurado
    var hasOtlpExporter = false;

    // Configura OTLP exporter se habilitado, com opções nomeadas que leem as opções finais
    if (effectiveOtlpOptions.Enabled)
    {
      builder.AddOtlpExporter(OtlpTracesExporterName, configure: null);
      builder.ConfigureServices(services => services
        .AddOptions<OtlpExporterOptions>(OtlpTracesExporterName)
        .Configure<IServiceProvider>((exporterOptions, provider) =>
        {
          ApplyUnnamedSetups(exporterOptions, provider);

          var final = current(provider);
          ConfigureOtlpExporter(exporterOptions, ResolveOtlpOptions(final, final.Tracing.Otlp), OtlpTracesPath);
        }));

      hasOtlpExporter = true;
    }

    // Console exporter em desenvolvimento se não houver OTLP configurado
    if (isDevelopment && options.UseConsoleExporterInDevelopment && !hasOtlpExporter)
    {
      builder.AddConsoleExporter();
    }
  }

  #endregion

  #region Filters and Enrichers Builders

  /// <summary>
  /// Constrói o filtro para ASP.NET Core.
  /// </summary>
  /// <param name="options">Opções de Observability.</param>
  /// <returns>Função de filtro.</returns>
  internal static Func<HttpContext, bool> BuildAspNetCoreFilter(ObservabilityOptions options)
  {
    // Normaliza o prefixo: sem espaços e sem as barras das pontas, com uma barra no início; só espaços ou só barras
    // valem como sem prefixo, e não como um prefixo que nenhum caminho tem
    var prefix = (options.Tracing.IgnorePathPrefix ?? string.Empty).Trim().Trim('/');
    prefix = prefix.Length == 0 ? string.Empty : "/" + prefix;

    // Pré-computa os paths completos a serem ignorados (uma única vez, não a cada requisição). Entradas em branco
    // são descartadas: virariam "/" e não representam caminho nenhum
    var ignorePaths = options.Tracing.IgnorePaths
      .Where(p => !string.IsNullOrWhiteSpace(p) && !string.IsNullOrWhiteSpace(p.Trim().Trim('/')))
      .Select(p => prefix + "/" + p.Trim().Trim('/'))
      .ToArray();

    // Sem paths a ignorar, rastreia todas as requisições
    if (ignorePaths.Length == 0)
    {
      return _ => true;
    }

    return httpContext =>
    {
      var path = httpContext.Request.Path.Value ?? string.Empty;

      // Retorna true se o path NÃO estiver na lista de ignorados
      return !ignorePaths.Any(ignored => IsSameOrChildPath(path, ignored));
    };
  }

  /// <summary>
  /// Indica se o caminho da requisição é o caminho ignorado ou fica abaixo dele, comparando segmentos inteiros.
  /// </summary>
  /// <param name="path">Caminho da requisição.</param>
  /// <param name="ignored">Caminho ignorado, já normalizado (com '/' no início e sem '/' no fim).</param>
  /// <returns>
  /// Verdadeiro para <c>/health</c>, <c>/health/</c> e <c>/health/live</c> quando o ignorado é <c>/health</c>;
  /// falso para <c>/healthcare</c>.
  /// </returns>
  internal static bool IsSameOrChildPath(string path, string ignored)
  {
    // O começo precisa conferir, sem diferenciar maiúsculas de minúsculas
    if (!path.StartsWith(ignored, StringComparison.OrdinalIgnoreCase))
    {
      return false;
    }

    // Termina no mesmo ponto ou continua em um novo segmento: "/healthcare" não é "/health"
    return path.Length == ignored.Length || path[ignored.Length] == '/';
  }

  /// <summary>
  /// Constrói o enricher para ASP.NET Core.
  /// </summary>
  /// <param name="options">Opções de Observability.</param>
  /// <returns>Função de enricher.</returns>
  internal static Action<Activity, HttpRequest> BuildAspNetCoreEnricher(ObservabilityOptions options)
  {
    return (activity, request) =>
    {
      // Se estiver configurado para tratar dados sensíveis, não adiciona nada
      if (options.AllowSensitiveData)
      {
        return;
      }

      // Configura remoção de dados sensíveis de Tracing
      var dataSensitive = options.Tracing.DataSensitive;

      // Remove a query string dos atributos do span
      if (dataSensitive.HideQueryParameters)
      {
        // Convenção semântica atual: a query fica no atributo url.query (SetTag com null remove a tag)
        if (activity.GetTagItem("url.query") is not null)
        {
          activity.SetTag("url.query", null);
        }

        // Convenção legada: reescreve http.target quando presente com query
        var safeTarget = request.Path.Value;
        if (!string.IsNullOrWhiteSpace(safeTarget)
          && activity.GetTagItem("http.target") is string currentTarget
          && currentTarget.Contains('?', StringComparison.Ordinal))
        {
          activity.SetTag("http.target", safeTarget);
        }
      }

      // Mascara headers sensíveis (não copia valores reais)
      if (dataSensitive.HideHeaders)
      {
        // Mascara todos os headers sensíveis configurados
        foreach (var headerName in dataSensitive.SensitiveRequestHeaders)
        {
          // Ignora nomes inválidos
          if (string.IsNullOrWhiteSpace(headerName))
          {
            continue;
          }

          // Remove espaços extras
          var trimmed = headerName.Trim();

          // Se o header existir, mascara o valor
          if (request.Headers.ContainsKey(trimmed))
          {
            activity.SetTag($"http.request.header.{trimmed.ToLowerInvariant()}", "[REDACTED]");
          }
        }
      }
    };
  }

  /// <summary>
  /// Constrói o enricher para HttpClient.
  /// </summary>
  /// <param name="options">Opções de Observability.</param>
  /// <returns>Função de enricher.</returns>
  internal static Action<Activity, HttpRequestMessage> BuildHttpClientEnricher(ObservabilityOptions options)
  {
    return (activity, request) =>
    {
      // Se estiver configurado para tratar dados sensíveis, não adiciona nada
      if (options.AllowSensitiveData)
      {
        return;
      }

      // Configura remoção de dados sensíveis de Tracing
      var dataSensitive = options.Tracing.DataSensitive;

      // Remove a query string dos atributos do span
      if (dataSensitive.HideQueryParameters)
      {
        // Convenção semântica atual: url.full carrega a URL completa, incluindo a query
        if (activity.GetTagItem("url.full") is string fullUrl
          && fullUrl.IndexOf('?', StringComparison.Ordinal) is int queryIndex
          && queryIndex >= 0)
        {
          activity.SetTag("url.full", fullUrl[..queryIndex]);
        }

        // Convenção legada: reescreve http.target quando presente com query
        var safeTarget = request.RequestUri?.AbsolutePath;
        if (!string.IsNullOrWhiteSpace(safeTarget)
          && activity.GetTagItem("http.target") is string currentTarget
          && currentTarget.Contains('?', StringComparison.Ordinal))
        {
          activity.SetTag("http.target", safeTarget);
        }
      }

      // Mascara headers sensíveis (não copia valores reais)
      if (dataSensitive.HideHeaders)
      {
        // Mascara todos os headers sensíveis configurados
        foreach (var headerName in dataSensitive.SensitiveRequestHeaders)
        {
          // Ignora nomes inválidos
          if (string.IsNullOrWhiteSpace(headerName))
          {
            continue;
          }

          // Remove espaços extras
          var trimmed = headerName.Trim();

          // Verifica se o header existe na requisição
          if (request.Headers.TryGetValues(trimmed, out _) ||
              (request.Content?.Headers?.TryGetValues(trimmed, out _) == true))
          {
            activity.SetTag($"http.request.header.{trimmed.ToLowerInvariant()}", "[REDACTED]");
          }
        }
      }
    };
  }

  #endregion
}
