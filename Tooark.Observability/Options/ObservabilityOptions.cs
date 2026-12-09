using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Tooark.Observability.Options;

/// <summary>
/// Opções principais de configuração para observabilidade.
/// </summary>
/// <remarks>
/// <para>
/// Num <c>services.Configure</c> ou <c>PostConfigure</c> à parte valem as configurações do exportador OTLP dos traces e
/// das métricas, o intervalo de exportação das métricas, a razão de amostragem, os filtros de caminho e o tratamento
/// de dados sensíveis.
/// </para>
/// <para>
/// As chaves <c>Enabled</c>, a identidade e os atributos do serviço, as fontes, os medidores, as métricas de runtime e
/// de processo, o console, os callbacks e tudo o que os logs usam (inclusive o OTLP dos logs) são decididos no
/// registro: mudados à parte, impedem a aplicação de subir, com <c>Options.Observability.RegistrationOnly;{opção}</c>.
/// </para>
/// </remarks>
public class ObservabilityOptions
{
  #region Section

  /// <summary>
  /// Seção de configuração no appsettings.json.
  /// </summary>
  public const string Section = "Observability";

  #endregion

  #region Properties

  /// <summary>
  /// Liga o OpenTelemetry na aplicação. Padrão: true.
  /// </summary>
  /// <remarks>
  /// Com false, nenhum provedor de traces, métricas ou logs é registrado, qualquer que seja o valor das demais
  /// opções. O <c>TooarkInstrumentation</c> continua registrado, para que o código que cria spans e métricas por
  /// ele funcione sem nada ser coletado.
  /// </remarks>
  public bool Enabled { get; set; } = true;

  /// <summary>
  /// Nome do serviço para identificação nos traces/metrics/logs (<c>service.name</c>).
  /// </summary>
  /// <remarks>
  /// <para>
  /// Ordem de resolução: este valor, a variável de ambiente <c>OTEL_SERVICE_NAME</c>, o nome do assembly de
  /// entrada e, por fim, <c>unknown_service</c>. Valores vazios ou só com espaços passam para a próxima fonte.
  /// </para>
  /// <para>
  /// Depois do registro, o <c>IOptions&lt;ObservabilityOptions&gt;</c> do container carrega o valor resolvido,
  /// e não mais <c>null</c>.
  /// </para>
  /// </remarks>
  public string? ServiceName { get; set; }

  /// <summary>
  /// Versão do serviço para identificação nos traces/metrics/logs (<c>service.version</c>).
  /// </summary>
  /// <remarks>
  /// <para>
  /// Ordem de resolução: este valor, a chave <c>service.version</c> da variável de ambiente
  /// <c>OTEL_RESOURCE_ATTRIBUTES</c>, a <c>AssemblyInformationalVersion</c> do assembly de entrada sem o sufixo
  /// <c>+commit</c> (o <c>&lt;Version&gt;</c> do projeto, como <c>2.3.0</c> ou <c>2.3.0-beta.1</c>), a
  /// <c>AssemblyVersion</c> e, por fim, <c>unknown_version</c>. Valores vazios ou só com espaços passam para a
  /// próxima fonte.
  /// </para>
  /// <para>
  /// Depois do registro, o <c>IOptions&lt;ObservabilityOptions&gt;</c> do container carrega o valor resolvido,
  /// e não mais <c>null</c>.
  /// </para>
  /// </remarks>
  public string? ServiceVersion { get; set; }

  /// <summary>
  /// Identificador da instância do serviço (<c>service.instance.id</c>).
  /// </summary>
  /// <remarks>
  /// Separa, no backend, os dados de cada réplica do mesmo serviço. Ordem de resolução: este valor, a variável de
  /// ambiente <c>OTEL_SERVICE_INSTANCE_ID</c> e, por fim, um GUID novo a cada inicialização. Valores vazios ou só com
  /// espaços passam para a próxima fonte.
  /// </remarks>
  public string? ServiceInstanceId { get; set; }

  /// <summary>
  /// Atributos adicionais a serem adicionados ao Resource do OpenTelemetry.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Útil para atributos como nuvem, região, cluster e tenant. Prefira as chaves das convenções semânticas do
  /// OpenTelemetry, que os backends reconhecem. Exemplo:
  /// {
  ///   "cloud.provider": "aws",
  ///   "cloud.region": "us-east-1",
  ///   "k8s.cluster.name": "cluster-a",
  ///   "tenant.id": "tenant-123"
  /// }
  /// </para>
  /// <para>
  /// As chaves são normalizadas: ficam em minúsculas, espaços viram <c>.</c> e os caracteres fora de letras, números,
  /// <c>.</c>, <c>_</c> e <c>-</c> viram <c>_</c>; chaves em branco são descartadas.
  /// </para>
  /// <para>
  /// A variável de ambiente <c>OTEL_RESOURCE_ATTRIBUTES</c> (<c>chave=valor,chave=valor</c>) também entra no
  /// Resource, sem código. Quando a mesma chave vem das duas fontes, este dicionário vence.
  /// </para>
  /// </remarks>
  public Dictionary<string, string> ResourceAttributes { get; set; } = [];

  /// <summary>
  /// Desliga a sanitização dos spans feita pelo Tooark. Padrão: false.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Com true, as opções de <see cref="TracingOptions.DataSensitive"/> deixam de ser aplicadas: a query string fica
  /// nos spans e os cabeçalhos sensíveis não são marcados. Com false, elas valem.
  /// </para>
  /// <para>
  /// Mesmo com true, os valores da query continuam mascarados pela própria instrumentação do OpenTelemetry, a menos
  /// que a aplicação desligue esse mascaramento pelas variáveis de ambiente descritas em
  /// <see cref="DataSensitiveOptions.HideQueryParameters"/>. A opção não afeta os logs, que o Tooark nunca sanitiza.
  /// </para>
  /// </remarks>
  public bool AllowSensitiveData { get; set; } = false;

  /// <summary>
  /// Em desenvolvimento, escreve no console os sinais que não vão para o OTLP. Padrão: true.
  /// </summary>
  /// <remarks>
  /// Vale quando o ambiente (<c>ASPNETCORE_ENVIRONMENT</c> ou <c>DOTNET_ENVIRONMENT</c>) é <c>Development</c> ou
  /// <c>Dev</c>, para cada sinal separadamente: um sinal com o OTLP desligado é escrito no console, e um com o OTLP
  /// ligado não é.
  /// Serve para ver spans, métricas e logs sem um coletor. Em outros ambientes, nada é escrito no console.
  /// </remarks>
  public bool UseConsoleExporterInDevelopment { get; set; } = true;

  #endregion

  #region Sub-Options

  /// <summary>
  /// Exportador OTLP compartilhado pelos três sinais. Veja <see cref="OtlpOptions"/>.
  /// </summary>
  public OtlpOptions Otlp { get; set; } = new();

  /// <summary>
  /// Opções de configuração para rastreamento (Tracing) OpenTelemetry.
  /// </summary>
  public TracingOptions Tracing { get; set; } = new();

  /// <summary>
  /// Opções de configuração para métricas (Metrics) OpenTelemetry.
  /// </summary>
  public MetricsOptions Metrics { get; set; } = new();

  /// <summary>
  /// Opções de configuração para logs (Logging) OpenTelemetry.
  /// </summary>
  public LoggingOptions Logging { get; set; } = new();

  #endregion

  #region Callbacks

  /// <summary>
  /// Configuração adicional do tracing, executada depois da do Tooark: instrumentações, processadores e
  /// exportadores extras. Só pode ser definida por código.
  /// </summary>
  public Action<TracerProviderBuilder>? ConfigureTracing { get; set; }

  /// <summary>
  /// Configuração adicional das métricas, executada depois da do Tooark: instrumentações, views e leitores
  /// extras. Só pode ser definida por código.
  /// </summary>
  public Action<MeterProviderBuilder>? ConfigureMetrics { get; set; }

  /// <summary>
  /// Configuração adicional dos logs, executada depois da do Tooark: processadores e exportadores extras ou outro
  /// valor para as opções de <see cref="LoggingOptions"/>. Só pode ser definida por código.
  /// </summary>
  public Action<OpenTelemetryLoggerOptions>? ConfigureLogging { get; set; }

  /// <summary>
  /// Callback para configuração adicional do <see cref="ResourceBuilder"/>, executado por último, depois dos
  /// atributos do Tooark e de <see cref="ResourceAttributes"/>.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Uso típico: instalar os detectores de recurso dos pacotes contrib do OpenTelemetry
  /// (<c>OpenTelemetry.Resources.AWS</c>, <c>.Azure</c>, <c>.Gcp</c>, <c>.Container</c>, <c>.Host</c>,
  /// <c>.Process</c>), que consultam o ambiente na inicialização e preenchem atributos como
  /// <c>cloud.provider</c> e <c>container.id</c>.
  /// </para>
  /// <para>
  /// Opcional. O Tooark não depende desses pacotes e não garante que os atributos que eles adicionam sejam
  /// aplicados: isso depende da versão instalada e do ambiente em que a aplicação roda.
  /// </para>
  /// </remarks>
  public Action<ResourceBuilder>? ConfigureResource { get; set; }

  #endregion
}
