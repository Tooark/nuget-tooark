namespace Tooark.Caching;

/// <summary>
/// Nomes da telemetria emitida pelo cache, para registrar no OpenTelemetry.
/// </summary>
/// <remarks>
/// O cache emite spans e métricas das operações da aplicação: leituras, gravações, remoções e execuções do factory.
/// Nada é coletado até a aplicação registrar os nomes: no <c>Tooark.Observability</c>, em
/// <c>Observability:Tracing:AdditionalSources</c> e <c>Observability:Metrics:AdditionalMeters</c>; sem ele, com
/// <c>AddSource</c> e <c>AddMeter</c>. Use estas constantes em vez do texto: os nomes vêm do motor e acompanham uma
/// troca dele.
/// </remarks>
public static class CacheDiagnostics
{
  /// <summary>
  /// Nome da fonte dos spans do cache (<c>ActivitySource</c>).
  /// </summary>
  public const string ActivitySourceName = "ZiggyCreatures.Caching.Fusion";

  /// <summary>
  /// Nome do medidor das métricas do cache (<c>Meter</c>).
  /// </summary>
  public const string MeterName = "ZiggyCreatures.Caching.Fusion";
}
