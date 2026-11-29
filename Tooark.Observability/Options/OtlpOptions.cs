using Tooark.Observability.Enums;

namespace Tooark.Observability.Options;

/// <summary>
/// Opções de configuração para exportador OTLP (OpenTelemetry Protocol).
/// </summary>
public class OtlpOptions
{
  #region Constants

  /// <summary>
  /// Valor de <see cref="OtlpBatchOptions.MaxQueueSize"/> aplicado quando <see cref="ServerlessOptimized"/> está habilitado.
  /// </summary>
  internal const int ServerlessMaxQueueSize = 512;

  /// <summary>
  /// Valor de <see cref="OtlpBatchOptions.MaxExportBatchSize"/> aplicado quando <see cref="ServerlessOptimized"/> está habilitado.
  /// </summary>
  internal const int ServerlessMaxExportBatchSize = 128;

  /// <summary>
  /// Valor de <see cref="OtlpBatchOptions.ScheduledDelayMilliseconds"/> aplicado quando <see cref="ServerlessOptimized"/> está habilitado.
  /// </summary>
  internal const int ServerlessScheduledDelayMilliseconds = 1000;

  #endregion

  #region Properties

  /// <summary>
  /// Liga o envio de traces, métricas e logs para um coletor OTLP. Padrão: false.
  /// </summary>
  /// <remarks>
  /// Com false, nada sai da aplicação pelo OTLP; em <c>Development</c>, os sinais vão para o console (veja
  /// <see cref="ObservabilityOptions.UseConsoleExporterInDevelopment"/>). Com true, <see cref="Endpoint"/> passa a
  /// ser obrigatório. Cada sinal pode ligar ou desligar o seu OTLP no <c>Otlp</c> da própria seção.
  /// </remarks>
  public bool Enabled { get; set; } = false;

  /// <summary>
  /// Protocolo de envio ao coletor. Padrão: <c>grpc</c>.
  /// </summary>
  /// <remarks>
  /// <list type="bullet">
  ///   <item><description><c>grpc</c>: gRPC sobre HTTP/2, normalmente na porta 4317. O endereço é usado como está.</description></item>
  ///   <item><description><c>http</c> (ou <c>http/protobuf</c>): HTTP com corpo em protobuf, normalmente na porta 4318. O caminho de cada sinal é acrescentado ao endereço (veja <see cref="Endpoint"/>). Use quando um proxy ou balanceador no caminho não suporta HTTP/2.</description></item>
  /// </list>
  /// <para>
  /// Um valor que não está na lista impede a aplicação de subir, com <c>Invalid.Parameter;{valor}</c>.
  /// </para>
  /// </remarks>
  public EProtocolOtlp Protocol { get; set; } = "grpc";

  /// <summary>
  /// Endereço do coletor. Obrigatório quando <see cref="Enabled"/> é true.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Exemplos: <c>http://localhost:4317</c> com gRPC e <c>http://localhost:4318</c> com HTTP. No HTTP, informe só o
  /// endereço do coletor ou a URL base do provedor: o caminho do sinal (<c>/v1/traces</c>, <c>/v1/metrics</c> ou
  /// <c>/v1/logs</c>) é acrescentado no envio, e um endereço que já termina no caminho de um sinal é usado como
  /// está.
  /// </para>
  /// <para>
  /// O valor daqui é o que vale: a variável de ambiente <c>OTEL_EXPORTER_OTLP_ENDPOINT</c> não é lida pelo Tooark.
  /// Um endereço ausente ou que não é uma URL absoluta impede a aplicação de subir, com
  /// <c>Options.Otlp.Endpoint.Invalid</c>.
  /// </para>
  /// </remarks>
  public string? Endpoint { get; set; }

  /// <summary>
  /// Como os spans e os logs são entregues ao exportador. Padrão: <c>batch</c>.
  /// </summary>
  /// <remarks>
  /// <list type="bullet">
  ///   <item><description><c>batch</c>: os itens entram numa fila e são enviados em lotes, em segundo plano, conforme <see cref="Batch"/>. A requisição da aplicação não espera o envio. Use em produção.</description></item>
  ///   <item><description><c>simple</c>: cada span ou log é enviado assim que termina, na thread que o terminou, que espera a resposta do coletor. Serve para depuração; em produção deixa as requisições mais lentas.</description></item>
  /// </list>
  /// <para>
  /// Vale para traces e logs. As métricas são enviadas a cada <see cref="MetricsOptions.ExportIntervalMilliseconds"/>,
  /// qualquer que seja este valor.
  /// </para>
  /// </remarks>
  public EProcessorType ExportProcessorType { get; set; } = "batch";

  /// <summary>
  /// Fila, lote e tempo limite do envio em lote. Valem só com <see cref="ExportProcessorType"/> <c>batch</c>.
  /// Veja <see cref="OtlpBatchOptions"/>.
  /// </summary>
  public OtlpBatchOptions Batch { get; set; } = new();

  /// <summary>
  /// Envia com mais frequência, para perder menos dados quando a instância é encerrada de repente. Padrão: false.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Para plataformas que encerram ou congelam a instância sem esperar o envio (AWS Lambda, Cloud Run, ECS com
  /// escala a zero, Azure Container Apps). Com true, o que não foi customizado em <see cref="Batch"/> passa a:
  /// </para>
  /// <list type="bullet">
  ///   <item><description><c>ScheduledDelayMilliseconds</c>: 1000;</description></item>
  ///   <item><description><c>MaxExportBatchSize</c>: 128;</description></item>
  ///   <item><description><c>MaxQueueSize</c>: 512;</description></item>
  ///   <item><description>e o intervalo das métricas (<see cref="MetricsOptions.ExportIntervalMilliseconds"/>), quando não informado: 5000.</description></item>
  /// </list>
  /// <para>
  /// Os valores informados explicitamente continuam valendo. O custo é um número maior de envios ao coletor.
  /// </para>
  /// </remarks>
  public bool ServerlessOptimized { get; set; } = false;

  /// <summary>
  /// Cabeçalhos enviados ao coletor em cada envio, em geral a credencial do provedor de observabilidade.
  /// </summary>
  /// <remarks>
  /// Formato <c>chave1=valor1,chave2=valor2</c>, por exemplo <c>"api-key=abc123,tenant-id=tenant-123"</c>. Cada par
  /// é separado no primeiro <c>=</c>, então o valor pode conter <c>=</c>, como o preenchimento de um Base64
  /// (<c>"Authorization=Basic dXNlcjpzZW5oYQ=="</c>). Os nomes aceitam letras, números, <c>.</c>, <c>_</c> e
  /// <c>-</c>; um par sem nome ou sem valor, ou com quebra de linha, impede a aplicação de subir.
  /// Guarde o valor num cofre de segredos ou numa variável de ambiente, e não no <c>appsettings.json</c>.
  /// </remarks>
  public string? Headers { get; set; }

  #endregion
}
