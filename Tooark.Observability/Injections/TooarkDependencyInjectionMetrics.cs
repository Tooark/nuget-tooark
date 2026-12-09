using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using Tooark.Observability.Options;

namespace Tooark.Observability.Injections;

/// <summary>
/// Classe para adicionar configurações de Metrics ao MeterProviderBuilder.
/// </summary>
public static partial class TooarkDependencyInjection
{
  #region Configure Metrics

  /// <summary>
  /// Configura o MeterProviderBuilder.
  /// </summary>
  /// <remarks>
  /// Adiciona instrumentations, meters e exportadores conforme as opções fornecidas.
  /// </remarks>
  /// <param name="builder">MeterProviderBuilder a ser configurado.</param>
  /// <param name="options">Opções de Observability do registro.</param>
  /// <param name="resourceBuilder">ResourceBuilder configurado.</param>
  /// <param name="isDevelopment">Indica se está em ambiente de desenvolvimento.</param>
  /// <param name="current">
  /// Leitura das opções finais no provedor de serviços, para o exportador OTLP; sem ela, valem as
  /// <paramref name="options"/>.
  /// </param>
  internal static void ConfigureMetrics(
    MeterProviderBuilder builder,
    ObservabilityOptions options,
    ResourceBuilder resourceBuilder,
    bool isDevelopment,
    Func<IServiceProvider, ObservabilityOptions>? current = null
  )
  {
    // Configura o resource
    builder.SetResourceBuilder(resourceBuilder);

    // Adiciona instrumentation padrão
    builder.AddAspNetCoreInstrumentation();
    builder.AddHttpClientInstrumentation();

    // Adiciona métricas de runtime se habilitado
    if (options.Metrics.RuntimeMetricsEnabled)
    {
      builder.AddRuntimeInstrumentation();
    }

    // Adiciona métricas de processo se habilitado
    if (options.Metrics.ProcessMetricsEnabled)
    {
      builder.AddProcessInstrumentation();
    }

    // Adiciona meters padrão e customizados
    builder.AddMeter(options.Metrics.MeterName);

    // O nome padrão segue registrado quando o medidor principal recebeu outro nome (o do serviço, por exemplo):
    // um Meter("Tooark") criado pela aplicação continua sendo coletado
    if (!string.Equals(options.Metrics.MeterName, TooarkInstrumentation.DefaultName, StringComparison.Ordinal))
    {
      builder.AddMeter(TooarkInstrumentation.DefaultName);
    }

    foreach (var meter in options.Metrics.AdditionalMeters)
    {
      builder.AddMeter(meter);
    }

    // Configura exportadores
    ConfigureMetricsExporters(builder, options, isDevelopment, current);

    // Aplica configurações customizadas
    options.ConfigureMetrics?.Invoke(builder);
  }

  #endregion

  #region Configure OTLP Exporter

  /// <summary>
  /// Configura os exportadores de metrics.
  /// </summary>
  /// <remarks>
  /// Se o exportador OTLP é registrado vem de <paramref name="options"/>. As configurações dele e o intervalo de
  /// exportação vêm das opções finais, lidas quando o OpenTelemetry monta o provedor; o endpoint inválido falha ali,
  /// ou antes, na conferência do início da aplicação.
  /// </remarks>
  /// <param name="builder">MeterProviderBuilder a ser configurado.</param>
  /// <param name="options">Opções de Observability do registro.</param>
  /// <param name="isDevelopment">Indica se está em ambiente de desenvolvimento.</param>
  /// <param name="current">
  /// Leitura das opções finais no provedor de serviços; sem ela, valem as <paramref name="options"/>.
  /// </param>
  internal static void ConfigureMetricsExporters(
    MeterProviderBuilder builder,
    ObservabilityOptions options,
    bool isDevelopment,
    Func<IServiceProvider, ObservabilityOptions>? current = null
  )
  {
    current ??= _ => options;

    var effectiveOtlpOptions = ResolveOtlpOptions(options, options.Metrics.Otlp);

    // Rastreia se algum exportador foi configurado
    var hasOtlpExporter = false;

    // Configura OTLP exporter se habilitado, com opções nomeadas que leem as opções finais
    if (effectiveOtlpOptions.Enabled)
    {
      builder.AddOtlpExporter(OtlpMetricsExporterName, configure: null);
      builder.ConfigureServices(services =>
      {
        services.AddOptions<OtlpExporterOptions>(OtlpMetricsExporterName)
          .Configure<IServiceProvider>((exporterOptions, provider) =>
          {
            ApplyUnnamedSetups(exporterOptions, provider);

            var final = current(provider);
            ConfigureOtlpExporter(exporterOptions, ResolveOtlpOptions(final, final.Metrics.Otlp), OtlpMetricsPath);
          });

        // Métricas usam reader periódico (não o processador Batch): configura o intervalo de exportação
        services.AddOptions<MetricReaderOptions>(OtlpMetricsExporterName)
          .Configure<IServiceProvider>((readerOptions, provider) =>
          {
            ApplyUnnamedSetups(readerOptions, provider);

            var final = current(provider);
            readerOptions.PeriodicExportingMetricReaderOptions.ExportIntervalMilliseconds =
              ResolveMetricsExportInterval(final.Metrics, ResolveOtlpOptions(final, final.Metrics.Otlp));
          });
      });

      hasOtlpExporter = true;
    }

    // Console exporter em desenvolvimento se não houver OTLP configurado
    if (isDevelopment && options.UseConsoleExporterInDevelopment && !hasOtlpExporter)
    {
      builder.AddConsoleExporter();
    }
  }

  /// <summary>
  /// Resolve o intervalo efetivo (em ms) de exportação de métricas.
  /// </summary>
  /// <param name="metrics">Opções de métricas.</param>
  /// <param name="effectiveOtlp">Opções OTLP efetivas do sinal de métricas.</param>
  /// <returns>Intervalo de exportação em milissegundos.</returns>
  internal static int ResolveMetricsExportInterval(MetricsOptions metrics, OtlpOptions effectiveOtlp)
  {
    // Valor explícito do usuário tem prioridade (valores inválidos são ignorados)
    if (metrics.ExportIntervalMilliseconds is int interval && interval > 0)
    {
      return interval;
    }

    // Em serverless, exporta com mais frequência para reduzir perda em scale-to-zero
    return effectiveOtlp.ServerlessOptimized
      ? MetricsOptions.ServerlessExportIntervalMilliseconds
      : MetricsOptions.DefaultExportIntervalMilliseconds;
  }

  #endregion
}
