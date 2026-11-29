namespace Tooark.Observability.Options;

/// <summary>
/// Opções de override do processador de exportação em lote (Batch) para um sinal específico.
/// </summary>
/// <remarks>
/// Todas as propriedades são anuláveis: valores não informados (null) herdam a configuração
/// OTLP global (<see cref="ObservabilityOptions.Otlp"/>). Os valores informados são validados
/// pelas regras de <see cref="OtlpBatchOptions"/> ao serem aplicados.
/// </remarks>
public class OtlpBatchOverrideOptions
{
  #region Properties

  /// <summary>
  /// Quantos itens podem esperar na fila pelo envio. Null herda do global.
  /// </summary>
  public int? MaxQueueSize { get; set; }

  /// <summary>
  /// Intervalo, em milissegundos, entre dois envios. Null herda do global.
  /// </summary>
  public int? ScheduledDelayMilliseconds { get; set; }

  /// <summary>
  /// Tempo máximo, em milissegundos, de cada envio ao coletor. Null herda do global.
  /// </summary>
  public int? ExporterTimeoutMilliseconds { get; set; }

  /// <summary>
  /// Quantos itens vão, no máximo, em cada envio. Null herda do global.
  /// </summary>
  public int? MaxExportBatchSize { get; set; }

  #endregion
}
