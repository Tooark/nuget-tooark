namespace Tooark.Observability.Options;

/// <summary>
/// Opções de configuração para rastreamento (Tracing) OpenTelemetry.
/// </summary>
public class TracingOptions
{
  #region Private properties

  /// <summary>
  /// Taxa de amostragem interna para traces (0.0 a 1.0). Padrão: 1.0 (100% dos traces).
  /// </summary>
  private double _samplingRatio = 1.0;

  #endregion

  #region Properties

  /// <summary>
  /// Liga o tracing. Padrão: true.
  /// </summary>
  /// <remarks>
  /// Com false, nenhum span é coletado nem exportado, nem os das instrumentações de ASP.NET Core e HttpClient, nem
  /// os das fontes da aplicação. Métricas e logs não são afetados.
  /// </remarks>
  public bool Enabled { get; set; } = true;

  /// <summary>
  /// Fração dos traces novos que é gravada, de 0.0 a 1.0. Padrão: 1.0.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Decide só os traces que começam nesta aplicação. Uma requisição que chega com <c>traceparent</c> segue a decisão
  /// de quem chamou: se o chamador gravou, esta aplicação grava; se não gravou, esta também não grava, qualquer que
  /// seja a taxa. Assim um trace não fica com partes faltando entre os serviços.
  /// </para>
  /// <list type="bullet">
  ///   <item><description><c>1.0</c>: grava todos os traces novos;</description></item>
  ///   <item><description><c>0.25</c>: grava cerca de um em cada quatro, escolhidos pelo TraceId;</description></item>
  ///   <item><description><c>0.0</c>: não grava traces novos, mas continua gravando os que chegam marcados como gravados.</description></item>
  /// </list>
  /// <para>
  /// Valores abaixo de 0.0 viram 0.0, e acima de 1.0 viram 1.0. Não afeta métricas nem logs.
  /// </para>
  /// </remarks>
  public double SamplingRatio
  {
    get => _samplingRatio;
    set
    {
      // Garante que o valor seja no mínimo 0.0
      if (value < 0.0)
      {
        _samplingRatio = 0.0;
        return;
      }

      // Garante que o valor seja no máximo 1.0
      if (value > 1.0)
      {
        _samplingRatio = 1.0;
        return;
      }

      _samplingRatio = value;
    }
  }

  /// <summary>
  /// Prefixo colocado antes de cada caminho de <see cref="IgnorePaths"/>. Padrão: nenhum.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Para aplicações publicadas sob um caminho base. Com <c>"/api"</c>, o <c>"/health"</c> da lista passa a
  /// ignorar <c>/api/health</c>, e o <c>/health</c> sem o prefixo volta a ser rastreado. As barras nas pontas são
  /// ajustadas: <c>"api/"</c> e <c>"/api"</c> têm o mesmo efeito.
  /// </para>
  /// </remarks>
  public string? IgnorePathPrefix { get; set; }

  /// <summary>
  /// Caminhos das requisições recebidas que não geram span.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Serve para tirar do tracing as chamadas de infraestrutura (sondas de saúde, coleta de métricas), que são
  /// frequentes e não dizem nada sobre o uso da aplicação. Só vale para as requisições recebidas pelo ASP.NET Core;
  /// as métricas e os logs dessas requisições continuam.
  /// </para>
  /// <para>
  /// A comparação é por segmento inteiro e não diferencia maiúsculas de minúsculas: <c>"/health"</c> ignora
  /// <c>/health</c>, <c>/health/</c> e <c>/health/live</c>, mas não <c>/healthcare</c>. Entradas em branco são
  /// descartadas. Lista padrão:
  /// </para>
  /// <list type="bullet">
  ///   <item><description>sondas de saúde: <c>/health</c>, <c>/healthz</c>, <c>/livez</c>, <c>/ready</c>, <c>/readyz</c>, <c>/alive</c> e <c>/ping</c>;</description></item>
  ///   <item><description>coleta de telemetria: <c>/metrics</c>, <c>/traces</c> e <c>/logs</c>;</description></item>
  ///   <item><description>arquivos pedidos por navegadores e robôs: <c>/favicon.ico</c> e <c>/robots.txt</c>.</description></item>
  /// </list>
  /// <para>
  /// Itens informados no <c>appsettings.json</c> são somados a essa lista, e não a substituem. Para trocar a lista
  /// inteira, por exemplo quando a aplicação tem uma rota de negócio em <c>/logs</c>, atribua o array pela
  /// sobrecarga com <c>Action&lt;ObservabilityOptions&gt;</c>. Veja também <see cref="IgnorePathPrefix"/>.
  /// </para>
  /// </remarks>
  public string[] IgnorePaths { get; set; } =
  [
    "/health",
    "/healthz",
    "/livez",
    "/ready",
    "/readyz",
    "/alive",
    "/ping",
    "/metrics",
    "/traces",
    "/logs",
    "/favicon.ico",
    "/robots.txt"
  ];

  /// <summary>
  /// Nome do ActivitySource principal registrado no tracing, o mesmo de <c>TooarkInstrumentation.ActivitySource</c>.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Ordem de resolução: o valor informado aqui (diferente do padrão <c>Tooark</c>), o <c>service.name</c>
  /// resolvido quando ele veio de uma fonte real (opções, <c>OTEL_SERVICE_NAME</c> ou assembly de entrada) e,
  /// por fim, <c>Tooark</c>. O nome <c>Tooark</c> continua sempre registrado como fonte adicional.
  /// </para>
  /// <para>
  /// Depois do registro, o <c>IOptions&lt;ObservabilityOptions&gt;</c> do container carrega o nome resolvido.
  /// </para>
  /// </remarks>
  public string ActivitySourceName { get; set; } = "Tooark";

  /// <summary>
  /// Nomes de <c>ActivitySource</c> adicionais coletados pelo tracing. Padrão: nenhum.
  /// </summary>
  /// <remarks>
  /// Um span criado por um <c>ActivitySource</c> que não está registrado não é gravado. Informe aqui as fontes da
  /// aplicação e de bibliotecas que criam spans próprios (por exemplo <c>"orders-api.billing"</c> ou
  /// <c>"MyCompany.MyLib"</c>). As instrumentações de ASP.NET Core e HttpClient já vêm registradas.
  /// </remarks>
  public string[] AdditionalSources { get; set; } = [];

  /// <summary>
  /// Tratamento da query string e dos cabeçalhos sensíveis nos spans. Veja <see cref="DataSensitiveOptions"/>.
  /// </summary>
  public DataSensitiveOptions DataSensitive { get; set; } = new();

  /// <summary>
  /// Ajustes do exportador OTLP só para os traces. Padrão: nenhum (herda tudo de <see cref="ObservabilityOptions.Otlp"/>).
  /// </summary>
  /// <remarks>
  /// Cada campo informado substitui o do OTLP global só para os traces; os não informados herdam. Exemplo: um
  /// endpoint próprio para traces, ou <c>Enabled</c> em false para não exportar traces.
  /// </remarks>
  public OtlpOverrideOptions? Otlp { get; set; }

  #endregion
}
