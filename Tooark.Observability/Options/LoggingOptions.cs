namespace Tooark.Observability.Options;

/// <summary>
/// Opções de configuração para logs (Logging) OpenTelemetry.
/// </summary>
/// <remarks>
/// O conteúdo dos logs não passa pela sanitização de <see cref="DataSensitiveOptions"/>, que vale só para os spans:
/// não registre segredos nas mensagens nem nos escopos.
/// </remarks>
public class LoggingOptions
{
  #region Properties

  /// <summary>
  /// Liga o envio dos logs da aplicação pelo OpenTelemetry. Padrão: true.
  /// </summary>
  /// <remarks>
  /// Com true, o OpenTelemetry entra como mais um provedor do <c>ILogger</c>: os logs seguem para o console e para
  /// os demais provedores configurados e passam a ir também para o OTLP (ou para o console de desenvolvimento),
  /// com o TraceId e o SpanId do span corrente. Com false, os logs não passam pelo OpenTelemetry. Os filtros de
  /// nível da seção <c>Logging</c> do <c>appsettings.json</c> valem nos dois casos.
  /// </remarks>
  public bool Enabled { get; set; } = true;

  /// <summary>
  /// Envia o corpo do log com a mensagem já montada, com os valores no texto. Padrão: true.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Para <c>logger.LogInformation("Pedido {PedidoId} do cliente {Cliente}", 7, "Ana")</c>:
  /// </para>
  /// <list type="bullet">
  ///   <item><description>com true, o corpo é <c>Pedido 7 do cliente Ana</c>, e o modelo vai no atributo <c>{OriginalFormat}</c>;</description></item>
  ///   <item><description>com false, o corpo é o modelo, <c>Pedido {PedidoId} do cliente {Cliente}</c>.</description></item>
  /// </list>
  /// <para>
  /// Nos dois casos <c>PedidoId</c> e <c>Cliente</c> vão como atributos, então desligar não esconde dados
  /// sensíveis. Desligue quando a ferramenta de logs agrupa pelo corpo e a mensagem montada atrapalha o agrupamento.
  /// </para>
  /// </remarks>
  public bool IncludeFormattedMessage { get; set; } = true;

  /// <summary>
  /// Inclui nos logs os valores dos escopos abertos com <c>ILogger.BeginScope</c>. Padrão: true.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Com true, cada log de uma requisição leva os escopos do ASP.NET Core (<c>RequestId</c>, <c>RequestPath</c>,
  /// <c>ConnectionId</c>, <c>TraceId</c>, <c>SpanId</c> e <c>ParentId</c>) e os escopos da aplicação, como
  /// atributos. Isso permite filtrar todos os logs de uma requisição ou de um pedido sem repetir o valor em cada
  /// mensagem. Com false, só os atributos da própria mensagem são enviados.
  /// </para>
  /// <para>
  /// Aumenta o tamanho de cada log. No OTLP, um escopo de texto puro (<c>BeginScope("pedido 7")</c>) não é
  /// enviado: use pares chave/valor (<c>BeginScope(new Dictionary&lt;string, object&gt; { ["PedidoId"] = 7 })</c>),
  /// com chaves que não se repetem entre escopos aninhados.
  /// </para>
  /// </remarks>
  public bool IncludeScopes { get; set; } = true;

  /// <summary>
  /// Controla se o objeto de estado original do log fica disponível em <c>LogRecord.State</c>. Padrão: true.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Com true, <c>LogRecord.State</c> fica sempre nulo e os valores ficam só em <c>LogRecord.Attributes</c>. Com
  /// false, <c>State</c> guarda o objeto passado ao <c>ILogger</c>, para processadores ou exportadores que ainda o
  /// leem.
  /// </para>
  /// <para>
  /// Os atributos exportados são os mesmos nos dois casos: um log com modelo de mensagem sempre tem os valores
  /// convertidos em atributos. Só mude se um processador seu lê <c>LogRecord.State</c>.
  /// </para>
  /// </remarks>
  public bool ParseStateValues { get; set; } = true;

  /// <summary>
  /// Ajustes do exportador OTLP só para os logs. Padrão: nenhum (herda tudo de <see cref="ObservabilityOptions.Otlp"/>).
  /// </summary>
  /// <remarks>
  /// Cada campo informado substitui o do OTLP global só para os logs; os não informados herdam. O tipo de
  /// processador e as opções de <c>Batch</c> também valem para os logs.
  /// </remarks>
  public OtlpOverrideOptions? Otlp { get; set; }

  #endregion
}
