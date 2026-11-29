namespace Tooark.Observability.Options;

/// <summary>
/// Opções de configuração para tratamento de dados sensíveis nos spans de tracing.
/// </summary>
/// <remarks>
/// Valem para os spans das requisições recebidas (ASP.NET Core) e das enviadas (HttpClient). Não valem para logs nem
/// para métricas: o conteúdo de um log não é mascarado pelo Tooark. Com
/// <see cref="ObservabilityOptions.AllowSensitiveData"/> em true, nenhuma destas opções é aplicada.
/// </remarks>
public class DataSensitiveOptions
{
  #region Properties

  /// <summary>
  /// Remove a query string dos atributos dos spans. Padrão: true.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Com true, o atributo <c>url.query</c> sai dos spans das requisições recebidas e a query sai do atributo
  /// <c>url.full</c> dos spans das requisições enviadas: nem os nomes nem os valores dos parâmetros ficam
  /// registrados. O atributo legado <c>http.target</c>, quando presente com query, é reescrito só com o caminho.
  /// </para>
  /// <para>
  /// Com false, a query fica nos spans com os nomes dos parâmetros e com os valores mascarados pela própria
  /// instrumentação do OpenTelemetry (<c>?token=Redacted</c>). Os valores só aparecem quando a aplicação desliga
  /// esse mascaramento pelas variáveis de ambiente
  /// <c>OTEL_DOTNET_EXPERIMENTAL_ASPNETCORE_DISABLE_URL_QUERY_REDACTION</c> e
  /// <c>OTEL_DOTNET_EXPERIMENTAL_HTTPCLIENT_DISABLE_URL_QUERY_REDACTION</c>.
  /// </para>
  /// </remarks>
  public bool HideQueryParameters { get; set; } = true;

  /// <summary>
  /// Marca nos spans a presença dos cabeçalhos de <see cref="SensitiveRequestHeaders"/>, sem o valor. Padrão: true.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Com true, para cada cabeçalho da lista presente na requisição, o span recebe o atributo
  /// <c>http.request.header.{nome}</c> com o valor <c>[REDACTED]</c>. Serve para saber, pelo trace, que a chamada
  /// levava credencial, sem expor a credencial.
  /// </para>
  /// <para>
  /// Com false, nada é gravado sobre esses cabeçalhos. A opção não apaga atributos criados por outra
  /// instrumentação ou pela aplicação: o Tooark nunca copia o valor de um cabeçalho para o span.
  /// </para>
  /// </remarks>
  public bool HideHeaders { get; set; } = true;

  /// <summary>
  /// Cabeçalhos de requisição tratados como sensíveis por <see cref="HideHeaders"/>.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Comparados sem diferenciar maiúsculas de minúsculas, nas requisições recebidas e nas enviadas pelo
  /// <c>HttpClient</c>. Só cabeçalhos de requisição são conferidos; cabeçalhos de resposta, como
  /// <c>set-cookie</c>, não entram. Lista padrão:
  /// </para>
  /// <list type="bullet">
  ///   <item><description><c>authorization</c>, <c>proxy-authorization</c> e <c>cookie</c>;</description></item>
  ///   <item><description><c>x-api-key</c>, <c>api-key</c> e <c>apikey</c>;</description></item>
  ///   <item><description><c>x-auth-token</c> e <c>x-access-token</c>;</description></item>
  ///   <item><description><c>x-csrf-token</c> e <c>x-xsrf-token</c> (tokens antifalsificação);</description></item>
  ///   <item><description><c>x-functions-key</c> e <c>ocp-apim-subscription-key</c> (Azure Functions e API Management);</description></item>
  ///   <item><description><c>x-ms-token-aad-access-token</c> e <c>x-ms-token-aad-id-token</c> (autenticação do Azure App Service);</description></item>
  ///   <item><description><c>x-azure-access-token</c>;</description></item>
  ///   <item><description><c>x-amz-security-token</c>, <c>x-amzn-oidc-accesstoken</c> e <c>x-amzn-oidc-data</c> (AWS e autenticação do Application Load Balancer);</description></item>
  ///   <item><description><c>x-goog-api-key</c>, <c>x-goog-iap-jwt-assertion</c> e <c>x-google-oauth-access-token</c> (Google Cloud e Identity-Aware Proxy);</description></item>
  ///   <item><description><c>x-vault-token</c> (HashiCorp Vault, usado pelo <c>Tooark.Secrets.Vault</c>).</description></item>
  /// </list>
  /// <para>
  /// Itens informados no <c>appsettings.json</c> são somados a essa lista, e não a substituem. Para trocar a lista
  /// inteira, atribua o array pela sobrecarga com <c>Action&lt;ObservabilityOptions&gt;</c>.
  /// </para>
  /// </remarks>
  public string[] SensitiveRequestHeaders { get; set; } =
  [
    "authorization",
    "proxy-authorization",
    "cookie",
    "x-api-key",
    "api-key",
    "apikey",
    "x-auth-token",
    "x-access-token",
    "x-csrf-token",
    "x-xsrf-token",
    "x-functions-key",
    "ocp-apim-subscription-key",
    "x-ms-token-aad-access-token",
    "x-ms-token-aad-id-token",
    "x-azure-access-token",
    "x-amz-security-token",
    "x-amzn-oidc-accesstoken",
    "x-amzn-oidc-data",
    "x-goog-api-key",
    "x-goog-iap-jwt-assertion",
    "x-google-oauth-access-token",
    "x-vault-token"
  ];

  #endregion
}
