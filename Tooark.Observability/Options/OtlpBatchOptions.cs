namespace Tooark.Observability.Options;

/// <summary>
/// Opções do processador de exportação em lote (Batch) para OTLP.
/// </summary>
/// <remarks>
/// Valem para traces e logs quando <see cref="OtlpOptions.ExportProcessorType"/> é <c>batch</c>. Os spans e os logs
/// entram numa fila em memória e uma thread de fundo os envia em lotes. Com
/// <see cref="OtlpOptions.ServerlessOptimized"/>, os valores não informados aqui seguem os padrões serverless.
/// </remarks>
public class OtlpBatchOptions
{
  #region Constants

  /// <summary>
  /// Valor padrão de <see cref="MaxQueueSize"/>.
  /// </summary>
  internal const int DefaultMaxQueueSize = 2048;

  /// <summary>
  /// Valor padrão de <see cref="ScheduledDelayMilliseconds"/>.
  /// </summary>
  internal const int DefaultScheduledDelayMilliseconds = 5000;

  /// <summary>
  /// Valor padrão de <see cref="ExporterTimeoutMilliseconds"/>.
  /// </summary>
  internal const int DefaultExporterTimeoutMilliseconds = 10000;

  /// <summary>
  /// Valor padrão de <see cref="MaxExportBatchSize"/>.
  /// </summary>
  internal const int DefaultMaxExportBatchSize = 512;

  #endregion

  #region Private properties

  /// <summary>
  /// Valor customizado de <see cref="MaxQueueSize"/>. Null quando não informado (usa o padrão).
  /// </summary>
  private int? _maxQueueSize;

  /// <summary>
  /// Valor customizado de <see cref="ScheduledDelayMilliseconds"/>. Null quando não informado (usa o padrão).
  /// </summary>
  private int? _scheduledDelayMilliseconds;

  /// <summary>
  /// Valor customizado de <see cref="ExporterTimeoutMilliseconds"/>. Null quando não informado (usa o padrão).
  /// </summary>
  private int? _exporterTimeoutMilliseconds;

  /// <summary>
  /// Valor customizado de <see cref="MaxExportBatchSize"/>. Null quando não informado (usa o padrão).
  /// </summary>
  private int? _maxExportBatchSize;

  #endregion

  #region Internal properties

  /// <summary>
  /// Indica se <see cref="MaxQueueSize"/> foi customizado com um valor válido.
  /// </summary>
  internal bool HasCustomMaxQueueSize => _maxQueueSize.HasValue;

  /// <summary>
  /// Indica se <see cref="ScheduledDelayMilliseconds"/> foi customizado com um valor válido.
  /// </summary>
  internal bool HasCustomScheduledDelay => _scheduledDelayMilliseconds.HasValue;

  /// <summary>
  /// Indica se <see cref="MaxExportBatchSize"/> foi customizado com um valor válido.
  /// </summary>
  internal bool HasCustomMaxExportBatchSize => _maxExportBatchSize.HasValue;

  #endregion

  #region Properties

  /// <summary>
  /// Quantos itens podem esperar na fila pelo envio. Padrão: 2048.
  /// </summary>
  /// <remarks>
  /// Quando a fila enche, porque o coletor está lento ou fora do ar, os itens novos são descartados até abrir
  /// espaço; a aplicação não espera nem falha. Aumente para absorver picos, ao custo de mais memória. Valores
  /// menores ou iguais a zero aplicam o padrão.
  /// </remarks>
  public int MaxQueueSize
  {
    get => _maxQueueSize ?? DefaultMaxQueueSize;
    set => _maxQueueSize = (value > 0) ? value : null;
  }

  /// <summary>
  /// Intervalo, em milissegundos, entre dois envios. Padrão: 5000.
  /// </summary>
  /// <remarks>
  /// A fila também é enviada antes do intervalo quando junta <see cref="MaxExportBatchSize"/> itens. Um intervalo
  /// menor faz os dados aparecerem antes no backend e reduz o que se perde num encerramento abrupto, com mais
  /// envios. Zero e valores negativos aplicam o padrão: o intervalo mínimo do processador em lote é 1.
  /// </remarks>
  public int ScheduledDelayMilliseconds
  {
    get => _scheduledDelayMilliseconds ?? DefaultScheduledDelayMilliseconds;
    set => _scheduledDelayMilliseconds = (value > 0) ? value : null;
  }

  /// <summary>
  /// Tempo máximo, em milissegundos, de cada envio ao coletor. Padrão: 10000.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Passado esse tempo, o envio é cancelado e conta como falha: os itens daquele lote não são reenviados. O tempo
  /// inclui montar o lote e esperar a resposta do coletor. Aumente para um coletor distante ou lento; diminua para
  /// a thread de envio não ficar presa quando o coletor não responde.
  /// </para>
  /// <para>
  /// Vale para traces e logs com <see cref="OtlpOptions.ExportProcessorType"/> <c>batch</c>. Valores menores ou
  /// iguais a zero aplicam o padrão.
  /// </para>
  /// </remarks>
  public int ExporterTimeoutMilliseconds
  {
    get => _exporterTimeoutMilliseconds ?? DefaultExporterTimeoutMilliseconds;
    set => _exporterTimeoutMilliseconds = (value > 0) ? value : null;
  }

  /// <summary>
  /// Quantos itens vão, no máximo, em cada envio. Padrão: 512.
  /// </summary>
  /// <remarks>
  /// Lotes maiores fazem menos envios e cada envio maior; se o coletor ou o provedor limita o tamanho da
  /// requisição, diminua. Um valor maior que <see cref="MaxQueueSize"/> fica limitado a ele, qualquer que seja a
  /// ordem em que as duas propriedades são definidas. Valores menores ou iguais a zero aplicam o padrão.
  /// </remarks>
  public int MaxExportBatchSize
  {
    get => Math.Min(_maxExportBatchSize ?? DefaultMaxExportBatchSize, MaxQueueSize);
    set => _maxExportBatchSize = (value > 0) ? value : null;
  }

  #endregion

  #region Internal Methods

  /// <summary>
  /// Cria uma cópia preservando a distinção entre valores customizados e padrões.
  /// </summary>
  /// <returns>Cópia das opções.</returns>
  internal OtlpBatchOptions Clone()
  {
    var clone = new OtlpBatchOptions
    {
      _maxQueueSize = _maxQueueSize,
      _scheduledDelayMilliseconds = _scheduledDelayMilliseconds,
      _exporterTimeoutMilliseconds = _exporterTimeoutMilliseconds,
      _maxExportBatchSize = _maxExportBatchSize
    };

    return clone;
  }

  #endregion
}
