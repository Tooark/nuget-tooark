using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using Tooark.Exceptions;
using Tooark.Observability.Options;

namespace Tooark.Observability.Injections;

/// <summary>
/// Classe para adicionar configurações de Logging ao OpenTelemetryLoggerOptions.
/// </summary>
public static partial class TooarkDependencyInjection
{
  /// <summary>
  /// Configura o OpenTelemetryLoggerOptions.
  /// </summary>
  /// <remarks>
  /// Adiciona configurações de exportadores com base nas opções fornecidas.
  /// </remarks>
  /// <param name="loggerOptions">OpenTelemetryLoggerOptions a ser configurado.</param>
  /// <param name="options">Opções de Observability.</param>
  /// <param name="resourceBuilder">ResourceBuilder configurado.</param>
  /// <param name="isDevelopment">Indica se está em ambiente de desenvolvimento.</param>
  internal static void ConfigureLogging(
    OpenTelemetryLoggerOptions loggerOptions,
    ObservabilityOptions options,
    ResourceBuilder resourceBuilder,
    bool isDevelopment)
  {
    // Configura o resource
    loggerOptions.SetResourceBuilder(resourceBuilder);

    // Configura opções de logging
    loggerOptions.IncludeFormattedMessage = options.Logging.IncludeFormattedMessage;
    loggerOptions.IncludeScopes = options.Logging.IncludeScopes;
    loggerOptions.ParseStateValues = options.Logging.ParseStateValues;

    // Configura exportadores
    ConfigureLoggingExporters(loggerOptions, options, isDevelopment);

    // Aplica configurações customizadas
    options.ConfigureLogging?.Invoke(loggerOptions);
  }

  /// <summary>
  /// Configura os exportadores de logging.
  /// </summary>
  /// <remarks>
  /// Usa as opções do registro: o provedor de logs é montado junto com o <c>ILoggerFactory</c>, e ler ali as opções
  /// finais travaria a aplicação quando um <c>Configure</c> à parte depende do log. Sem endpoint, falha com
  /// <c>Options.Observability.RegistrationOnly;Otlp.Endpoint</c>; com um endpoint inválido, com
  /// <c>Options.Otlp.Endpoint.Invalid</c>.
  /// </remarks>
  /// <param name="loggerOptions">OpenTelemetryLoggerOptions a ser configurado.</param>
  /// <param name="options">Opções de Observability.</param>
  /// <param name="isDevelopment">Indica se está em ambiente de desenvolvimento.</param>
  internal static void ConfigureLoggingExporters(
    OpenTelemetryLoggerOptions loggerOptions,
    ObservabilityOptions options,
    bool isDevelopment)
  {
    var effectiveOtlpOptions = ResolveOtlpOptions(options, options.Logging.Otlp);

    // Rastreia se algum exportador foi configurado
    var hasOtlpExporter = false;

    // Configura OTLP exporter se habilitado
    if (effectiveOtlpOptions.Enabled)
    {
      // O exportador dos logs usa as opções do registro: um endpoint ausente nelas não pode vir de um Configure à
      // parte, e a mensagem diz onde informá-lo
      if (string.IsNullOrWhiteSpace(effectiveOtlpOptions.Endpoint))
      {
        throw new InternalServerErrorException(
          $"Options.Observability.RegistrationOnly;{nameof(ObservabilityOptions.Otlp)}.{nameof(OtlpOptions.Endpoint)}");
      }

      // Valida o endpoint de forma eager (independente do timing do callback do OpenTelemetry)
      ValidateOtlpEndpoint(effectiveOtlpOptions);

      // Configura OTLP exporter
      loggerOptions.AddOtlpExporter(exporterOptions =>
      {
        ConfigureOtlpExporter(exporterOptions, effectiveOtlpOptions, OtlpLogsPath);
      });

      hasOtlpExporter = true;
    }

    // Console exporter em desenvolvimento se não houver OTLP configurado
    if (isDevelopment && options.UseConsoleExporterInDevelopment && !hasOtlpExporter)
    {
      loggerOptions.AddConsoleExporter();
    }
  }
}
