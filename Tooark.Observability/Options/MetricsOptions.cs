namespace Tooark.Observability.Options;

/// <summary>
/// Opções de configuração para métricas (Metrics) OpenTelemetry.
/// </summary>
public class MetricsOptions
{
  #region Constants

  /// <summary>
  /// Intervalo padrão (em ms) de exportação de métricas.
  /// </summary>
  internal const int DefaultExportIntervalMilliseconds = 60000;

  /// <summary>
  /// Intervalo (em ms) de exportação de métricas aplicado quando o OTLP efetivo tem ServerlessOptimized habilitado.
  /// </summary>
  internal const int ServerlessExportIntervalMilliseconds = 5000;

  #endregion

  #region Properties

  /// <summary>
  /// Liga a coleta de métricas. Padrão: true.
  /// </summary>
  /// <remarks>
  /// Com true, coleta as métricas das requisições recebidas (ASP.NET Core) e enviadas (HttpClient), as dos medidores
  /// registrados e, conforme as opções abaixo, as de runtime e de processo. Com false, nenhuma métrica é coletada
  /// nem exportada. Traces e logs não são afetados.
  /// </remarks>
  public bool Enabled { get; set; } = true;

  /// <summary>
  /// Intervalo, em milissegundos, entre dois envios de métricas pelo OTLP. Padrão: 60000, ou 5000 com
  /// <see cref="OtlpOptions.ServerlessOptimized"/>.
  /// </summary>
  /// <remarks>
  /// <para>
  /// A cada intervalo, o valor acumulado de cada métrica é lido e enviado. Um intervalo menor deixa os painéis mais
  /// próximos do tempo real e reduz o que se perde quando a instância é encerrada sem aviso, ao custo de mais
  /// envios ao coletor. Valores menores ou iguais a zero aplicam o padrão.
  /// </para>
  /// <para>
  /// As opções de <c>Otlp:Batch</c> não valem para as métricas, que não usam o processador em lote.
  /// </para>
  /// </remarks>
  public int? ExportIntervalMilliseconds { get; set; }

  /// <summary>
  /// Coleta as métricas do runtime .NET. Padrão: true.
  /// </summary>
  /// <remarks>
  /// Coletas de lixo e memória gerenciada, thread pool, compilação JIT, exceções lançadas e locks disputados. Úteis
  /// para diagnosticar consumo de memória e travamentos. Desligue para reduzir o volume de séries no backend.
  /// </remarks>
  public bool RuntimeMetricsEnabled { get; set; } = true;

  /// <summary>
  /// Coleta as métricas do processo. Padrão: true.
  /// </summary>
  /// <remarks>
  /// Tempo de CPU, memória física e virtual e número de threads do processo, vistos pelo sistema operacional.
  /// Desligue para reduzir o volume de séries quando a plataforma (Kubernetes, ECS, Cloud Run) já mede o contêiner.
  /// </remarks>
  public bool ProcessMetricsEnabled { get; set; } = true;

  /// <summary>
  /// Nome do Meter principal registrado nas métricas, o mesmo de <c>TooarkInstrumentation.Meter</c>.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Ordem de resolução: o valor informado aqui (diferente do padrão <c>Tooark</c>), o <c>service.name</c>
  /// resolvido quando ele veio de uma fonte real (opções, <c>OTEL_SERVICE_NAME</c> ou assembly de entrada) e,
  /// por fim, <c>Tooark</c>. O nome <c>Tooark</c> continua sempre registrado como medidor adicional.
  /// </para>
  /// <para>
  /// Depois do registro, o <c>IOptions&lt;ObservabilityOptions&gt;</c> do container carrega o nome resolvido.
  /// </para>
  /// </remarks>
  public string MeterName { get; set; } = "Tooark";

  /// <summary>
  /// Nomes de <c>Meter</c> adicionais coletados. Padrão: nenhum.
  /// </summary>
  /// <remarks>
  /// Uma métrica criada por um <c>Meter</c> que não está registrado não é coletada. Informe aqui os medidores da
  /// aplicação e de bibliotecas que publicam métricas próprias (por exemplo <c>"MyCompany.MyProduct"</c>).
  /// </remarks>
  public string[] AdditionalMeters { get; set; } = [];

  /// <summary>
  /// Ajustes do exportador OTLP só para as métricas. Padrão: nenhum (herda tudo de <see cref="ObservabilityOptions.Otlp"/>).
  /// </summary>
  /// <remarks>
  /// Cada campo informado substitui o do OTLP global só para as métricas; os não informados herdam. As opções de
  /// <c>Batch</c> não valem para as métricas.
  /// </remarks>
  public OtlpOverrideOptions? Otlp { get; set; }

  #endregion
}
