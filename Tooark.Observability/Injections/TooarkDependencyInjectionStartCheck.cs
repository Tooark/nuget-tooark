using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Tooark.Exceptions;
using Tooark.Observability.Internal;
using Tooark.Observability.Options;

namespace Tooark.Observability.Injections;

/// <summary>
/// Conferência das opções finais do Observability no início da aplicação.
/// </summary>
public static partial class TooarkDependencyInjection
{
  #region Final options

  /// <summary>
  /// Lê as opções finais do container, que somam a seção, a <c>Action</c> do registro e qualquer
  /// <c>services.Configure</c> ou <c>PostConfigure</c> da aplicação.
  /// </summary>
  /// <param name="services">O provedor de serviços.</param>
  /// <returns>As opções finais, já conferidas.</returns>
  internal static ObservabilityOptions CurrentOptions(IServiceProvider services) =>
    services.GetRequiredService<IOptions<ObservabilityOptions>>().Value;

  /// <summary>
  /// Aplica a uma instância nomeada as configurações sem nome da aplicação, na ordem em que o sistema de options as
  /// aplicaria à instância sem nome.
  /// </summary>
  /// <remarks>
  /// Cada sinal usa as suas opções nomeadas de exportador, que leem as opções finais quando o OpenTelemetry monta o
  /// provedor. Sem esta etapa, um <c>services.Configure&lt;OtlpExporterOptions&gt;</c> sem nome da aplicação (o
  /// <c>HttpClientFactory</c> de um proxy, por exemplo), que chegava aos exportadores do Tooark, passaria a ser
  /// ignorado.
  /// </remarks>
  /// <typeparam name="T">Tipo das opções.</typeparam>
  /// <param name="target">A instância nomeada.</param>
  /// <param name="services">O provedor de serviços.</param>
  internal static void ApplyUnnamedSetups<T>(T target, IServiceProvider services)
    where T : class
  {
    var unnamed = Microsoft.Extensions.Options.Options.DefaultName;

    foreach (var setup in services.GetServices<IConfigureOptions<T>>())
    {
      if (setup is IConfigureNamedOptions<T> named)
      {
        named.Configure(unnamed, target);
      }
      else
      {
        setup.Configure(target);
      }
    }

    foreach (var postSetup in services.GetServices<IPostConfigureOptions<T>>())
    {
      postSetup.PostConfigure(unnamed, target);
    }
  }

  #endregion

  #region Start check

  /// <summary>
  /// Confere que as opções decididas no registro não mudaram à parte.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Estas opções decidem o que o registro monta: os provedores e os exportadores de cada sinal, as fontes e os
  /// medidores, a instrumentação de runtime e de processo, o resource e os callbacks de cada provedor. Valem a seção e
  /// a <c>Action</c> do registro; num <c>Configure</c> à parte, seriam ignoradas.
  /// </para>
  /// <para>
  /// Os callbacks são comparados pelo método, e não pela instância: a <c>Action</c> do registro roda de novo nas
  /// opções do container e pode criar outro delegate para a mesma lambda.
  /// </para>
  /// </remarks>
  /// <param name="registered">As opções do registro, com a identidade e os nomes já resolvidos.</param>
  /// <param name="identity">A identidade do serviço resolvida no registro.</param>
  /// <param name="final">As opções finais.</param>
  /// <exception cref="InternalServerErrorException">
  /// Quando uma opção decidida no registro mudou à parte (<c>Options.Observability.RegistrationOnly;{opção}</c>).
  /// </exception>
  internal static void CheckRegistrationOnly(ObservabilityOptions registered, ServiceIdentity identity, ObservabilityOptions final)
  {
    var finalIdentity = ResolveServiceIdentity(final, Environment.GetEnvironmentVariable, Assembly.GetEntryAssembly());

    Same(registered.Enabled == final.Enabled, nameof(ObservabilityOptions.Enabled));
    Same(string.Equals(identity.Name, finalIdentity.Name, StringComparison.Ordinal), nameof(ObservabilityOptions.ServiceName));
    Same(string.Equals(identity.Version, finalIdentity.Version, StringComparison.Ordinal), nameof(ObservabilityOptions.ServiceVersion));
    Same(
      string.Equals(FirstNonBlank(registered.ServiceInstanceId), FirstNonBlank(final.ServiceInstanceId), StringComparison.Ordinal),
      nameof(ObservabilityOptions.ServiceInstanceId));
    Same(SameAttributes(registered.ResourceAttributes, final.ResourceAttributes), nameof(ObservabilityOptions.ResourceAttributes));
    Same(registered.ConfigureResource?.Method == final.ConfigureResource?.Method, nameof(ObservabilityOptions.ConfigureResource));
    Same(
      registered.UseConsoleExporterInDevelopment == final.UseConsoleExporterInDevelopment,
      nameof(ObservabilityOptions.UseConsoleExporterInDevelopment));
    Same(registered.Otlp.Enabled == final.Otlp.Enabled, $"{nameof(ObservabilityOptions.Otlp)}.{nameof(OtlpOptions.Enabled)}");

    // Tracing
    Same(registered.Tracing.Enabled == final.Tracing.Enabled, $"{nameof(ObservabilityOptions.Tracing)}.{nameof(TracingOptions.Enabled)}");
    Same(
      string.Equals(registered.Tracing.ActivitySourceName, final.Tracing.ActivitySourceName, StringComparison.Ordinal),
      $"{nameof(ObservabilityOptions.Tracing)}.{nameof(TracingOptions.ActivitySourceName)}");
    Same(
      SameNames(registered.Tracing.AdditionalSources, final.Tracing.AdditionalSources),
      $"{nameof(ObservabilityOptions.Tracing)}.{nameof(TracingOptions.AdditionalSources)}");
    Same(
      registered.Tracing.Otlp?.Enabled == final.Tracing.Otlp?.Enabled,
      $"{nameof(ObservabilityOptions.Tracing)}.{nameof(TracingOptions.Otlp)}.{nameof(OtlpOverrideOptions.Enabled)}");
    Same(registered.ConfigureTracing?.Method == final.ConfigureTracing?.Method, nameof(ObservabilityOptions.ConfigureTracing));

    // Metrics
    Same(registered.Metrics.Enabled == final.Metrics.Enabled, $"{nameof(ObservabilityOptions.Metrics)}.{nameof(MetricsOptions.Enabled)}");
    Same(
      registered.Metrics.RuntimeMetricsEnabled == final.Metrics.RuntimeMetricsEnabled,
      $"{nameof(ObservabilityOptions.Metrics)}.{nameof(MetricsOptions.RuntimeMetricsEnabled)}");
    Same(
      registered.Metrics.ProcessMetricsEnabled == final.Metrics.ProcessMetricsEnabled,
      $"{nameof(ObservabilityOptions.Metrics)}.{nameof(MetricsOptions.ProcessMetricsEnabled)}");
    Same(
      string.Equals(registered.Metrics.MeterName, final.Metrics.MeterName, StringComparison.Ordinal),
      $"{nameof(ObservabilityOptions.Metrics)}.{nameof(MetricsOptions.MeterName)}");
    Same(
      SameNames(registered.Metrics.AdditionalMeters, final.Metrics.AdditionalMeters),
      $"{nameof(ObservabilityOptions.Metrics)}.{nameof(MetricsOptions.AdditionalMeters)}");
    Same(
      registered.Metrics.Otlp?.Enabled == final.Metrics.Otlp?.Enabled,
      $"{nameof(ObservabilityOptions.Metrics)}.{nameof(MetricsOptions.Otlp)}.{nameof(OtlpOverrideOptions.Enabled)}");
    Same(registered.ConfigureMetrics?.Method == final.ConfigureMetrics?.Method, nameof(ObservabilityOptions.ConfigureMetrics));

    // Logging: o provedor de logs é montado junto com o ILoggerFactory, com as opções do registro
    Same(registered.Logging.Enabled == final.Logging.Enabled, $"{nameof(ObservabilityOptions.Logging)}.{nameof(LoggingOptions.Enabled)}");
    Same(
      registered.Logging.IncludeFormattedMessage == final.Logging.IncludeFormattedMessage,
      $"{nameof(ObservabilityOptions.Logging)}.{nameof(LoggingOptions.IncludeFormattedMessage)}");
    Same(
      registered.Logging.IncludeScopes == final.Logging.IncludeScopes,
      $"{nameof(ObservabilityOptions.Logging)}.{nameof(LoggingOptions.IncludeScopes)}");
    Same(
      registered.Logging.ParseStateValues == final.Logging.ParseStateValues,
      $"{nameof(ObservabilityOptions.Logging)}.{nameof(LoggingOptions.ParseStateValues)}");
    Same(
      registered.Logging.Otlp?.Enabled == final.Logging.Otlp?.Enabled,
      $"{nameof(ObservabilityOptions.Logging)}.{nameof(LoggingOptions.Otlp)}.{nameof(OtlpOverrideOptions.Enabled)}");
    Same(registered.ConfigureLogging?.Method == final.ConfigureLogging?.Method, nameof(ObservabilityOptions.ConfigureLogging));

    CheckLoggingExporter(registered, final);
  }

  /// <summary>
  /// Confere que as configurações do exportador OTLP dos logs não mudaram à parte, quando os logs exportam por OTLP.
  /// </summary>
  /// <remarks>
  /// Os traces e as métricas leem essas configurações das opções finais; os logs, das opções do registro. Com os logs
  /// exportando por OTLP, uma configuração global (<c>Otlp.Headers</c>, por exemplo) trocada num <c>Configure</c> à
  /// parte chegaria aos traces e às métricas, e não aos logs. A mensagem aponta a chave do sinal
  /// (<c>Logging.Otlp.*</c>) quando foi ela que mudou, e a global (<c>Otlp.*</c>) nos demais casos.
  /// </remarks>
  /// <param name="registered">As opções do registro.</param>
  /// <param name="final">As opções finais.</param>
  private static void CheckLoggingExporter(ObservabilityOptions registered, ObservabilityOptions final)
  {
    if (!registered.Enabled || !registered.Logging.Enabled)
    {
      return;
    }

    var before = ResolveOtlpOptions(registered, registered.Logging.Otlp);

    if (!before.Enabled)
    {
      return;
    }

    var after = ResolveOtlpOptions(final, final.Logging.Otlp);
    var beforeOverride = registered.Logging.Otlp;
    var afterOverride = final.Logging.Otlp;

    SameLogs(Equals(before.Protocol, after.Protocol), Equals(beforeOverride?.Protocol, afterOverride?.Protocol), nameof(OtlpOptions.Protocol));
    SameLogs(
      string.Equals(before.Endpoint, after.Endpoint, StringComparison.Ordinal),
      string.Equals(beforeOverride?.Endpoint, afterOverride?.Endpoint, StringComparison.Ordinal),
      nameof(OtlpOptions.Endpoint));
    SameLogs(
      Equals(before.ExportProcessorType, after.ExportProcessorType),
      Equals(beforeOverride?.ExportProcessorType, afterOverride?.ExportProcessorType),
      nameof(OtlpOptions.ExportProcessorType));
    SameLogs(
      before.ServerlessOptimized == after.ServerlessOptimized,
      beforeOverride?.ServerlessOptimized == afterOverride?.ServerlessOptimized,
      nameof(OtlpOptions.ServerlessOptimized));
    SameLogs(
      string.Equals(before.Headers, after.Headers, StringComparison.Ordinal),
      string.Equals(beforeOverride?.Headers, afterOverride?.Headers, StringComparison.Ordinal),
      nameof(OtlpOptions.Headers));

    // O lote guarda se cada valor foi informado: com o ServerlessOptimized, o não informado usa o padrão serverless
    var batch = $"{nameof(OtlpOptions.Batch)}.";
    SameLogs(
      before.Batch.MaxQueueSize == after.Batch.MaxQueueSize && before.Batch.HasCustomMaxQueueSize == after.Batch.HasCustomMaxQueueSize,
      beforeOverride?.Batch.MaxQueueSize == afterOverride?.Batch.MaxQueueSize,
      batch + nameof(OtlpBatchOptions.MaxQueueSize));
    SameLogs(
      before.Batch.ScheduledDelayMilliseconds == after.Batch.ScheduledDelayMilliseconds
        && before.Batch.HasCustomScheduledDelay == after.Batch.HasCustomScheduledDelay,
      beforeOverride?.Batch.ScheduledDelayMilliseconds == afterOverride?.Batch.ScheduledDelayMilliseconds,
      batch + nameof(OtlpBatchOptions.ScheduledDelayMilliseconds));
    SameLogs(
      before.Batch.ExporterTimeoutMilliseconds == after.Batch.ExporterTimeoutMilliseconds,
      beforeOverride?.Batch.ExporterTimeoutMilliseconds == afterOverride?.Batch.ExporterTimeoutMilliseconds,
      batch + nameof(OtlpBatchOptions.ExporterTimeoutMilliseconds));
    SameLogs(
      before.Batch.MaxExportBatchSize == after.Batch.MaxExportBatchSize
        && before.Batch.HasCustomMaxExportBatchSize == after.Batch.HasCustomMaxExportBatchSize,
      beforeOverride?.Batch.MaxExportBatchSize == afterOverride?.Batch.MaxExportBatchSize,
      batch + nameof(OtlpBatchOptions.MaxExportBatchSize));
  }

  /// <summary>
  /// Lança a exceção de opção decidida no registro para uma configuração OTLP dos logs.
  /// </summary>
  /// <param name="same">Se o valor efetivo final dos logs é o do registro.</param>
  /// <param name="sameOverride">Se a chave dos logs (<c>Logging.Otlp</c>) é a do registro.</param>
  /// <param name="option">O caminho da configuração dentro do OTLP, como <c>Headers</c>.</param>
  private static void SameLogs(bool same, bool sameOverride, string option)
  {
    var prefix = sameOverride
      ? nameof(ObservabilityOptions.Otlp)
      : $"{nameof(ObservabilityOptions.Logging)}.{nameof(LoggingOptions.Otlp)}";

    Same(same, $"{prefix}.{option}");
  }

  /// <summary>
  /// Confere o endpoint e os cabeçalhos OTLP finais de cada sinal que o registro montou com o exportador OTLP.
  /// </summary>
  /// <param name="registered">As opções do registro, que decidem quais sinais exportam por OTLP.</param>
  /// <param name="final">As opções finais, de onde vêm o endpoint e os cabeçalhos.</param>
  /// <exception cref="InternalServerErrorException">
  /// Quando o endpoint (<c>Options.Otlp.Endpoint.Invalid</c>) ou os cabeçalhos (<c>Options.Otlp.Headers.*</c>) de um
  /// sinal são inválidos.
  /// </exception>
  internal static void CheckExporters(ObservabilityOptions registered, ObservabilityOptions final)
  {
    if (!registered.Enabled)
    {
      return;
    }

    CheckExporter(registered, registered.Tracing.Enabled, registered.Tracing.Otlp, final, final.Tracing.Otlp);
    CheckExporter(registered, registered.Metrics.Enabled, registered.Metrics.Otlp, final, final.Metrics.Otlp);
    CheckExporter(registered, registered.Logging.Enabled, registered.Logging.Otlp, final, final.Logging.Otlp);
  }

  /// <summary>
  /// Confere o endpoint e os cabeçalhos OTLP finais de um sinal, quando o registro o montou com o exportador OTLP.
  /// </summary>
  /// <param name="registered">As opções do registro.</param>
  /// <param name="signalEnabled">Se o sinal foi registrado.</param>
  /// <param name="registeredOverride">O OTLP do sinal no registro.</param>
  /// <param name="final">As opções finais.</param>
  /// <param name="finalOverride">O OTLP final do sinal.</param>
  private static void CheckExporter(
    ObservabilityOptions registered,
    bool signalEnabled,
    OtlpOverrideOptions? registeredOverride,
    ObservabilityOptions final,
    OtlpOverrideOptions? finalOverride
  )
  {
    if (!signalEnabled || !ResolveOtlpOptions(registered, registeredOverride).Enabled)
    {
      return;
    }

    var effective = ResolveOtlpOptions(final, finalOverride);

    ValidateOtlpEndpoint(effective);
    ValidateAndNormalizeOtlpHeaders(effective.Headers);
  }

  /// <summary>
  /// Lança a exceção de opção decidida no registro quando a comparação falha.
  /// </summary>
  /// <param name="same">Se o valor final é o do registro.</param>
  /// <param name="option">O caminho da opção, como <c>Tracing.AdditionalSources</c>.</param>
  /// <exception cref="InternalServerErrorException">Quando o valor final não é o do registro.</exception>
  private static void Same(bool same, string option)
  {
    if (!same)
    {
      throw new InternalServerErrorException($"Options.Observability.RegistrationOnly;{option}");
    }
  }

  /// <summary>
  /// Compara duas listas de nomes, na ordem, diferenciando maiúsculas.
  /// </summary>
  /// <param name="registered">A lista do registro.</param>
  /// <param name="final">A lista final.</param>
  /// <returns>Se as listas são iguais.</returns>
  private static bool SameNames(string[]? registered, string[]? final) =>
    (registered ?? []).SequenceEqual(final ?? [], StringComparer.Ordinal);

  /// <summary>
  /// Compara dois conjuntos de atributos do resource, chave a chave.
  /// </summary>
  /// <param name="registered">Os atributos do registro.</param>
  /// <param name="final">Os atributos finais.</param>
  /// <returns>Se os conjuntos têm as mesmas chaves, com os mesmos valores.</returns>
  private static bool SameAttributes(Dictionary<string, string>? registered, Dictionary<string, string>? final)
  {
    registered ??= [];
    final ??= [];

    return registered.Count == final.Count
      && registered.All(pair => final.TryGetValue(pair.Key, out var value) && string.Equals(pair.Value, value, StringComparison.Ordinal));
  }

  #endregion
}
