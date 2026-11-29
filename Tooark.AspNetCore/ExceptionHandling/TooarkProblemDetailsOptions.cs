using Microsoft.Extensions.Logging;

namespace Tooark.AspNetCore.ExceptionHandling;

/// <summary>
/// Opções do Problem Details do Tooark: o nível do log de cada exceção respondida pelo
/// <see cref="TooarkExceptionHandler"/> e a conversão dos problemas de validação do ASP.NET Core.
/// </summary>
/// <remarks>
/// <para>
/// Configure com <c>services.Configure&lt;TooarkProblemDetailsOptions&gt;(...)</c>, antes ou depois do
/// <c>AddTooarkProblemDetails</c>. Não há seção de configuração: as opções são só por código e são lidas do
/// container da requisição a cada resposta.
/// </para>
/// <para>
/// O nível do log de um status vem de <see cref="StatusCodeLogLevels"/> quando o status está lá; senão, de
/// <see cref="ServerErrorLogLevel"/> de 500 em diante e de <see cref="ClientErrorLogLevel"/> abaixo de 500. Os
/// níveis valem só para as exceções do Tooark respondidas pelo <see cref="TooarkExceptionHandler"/>, registradas
/// na categoria <c>Tooark.AspNetCore.ExceptionHandling.TooarkExceptionHandler</c>; os resultados do
/// <c>TooarkResults</c> e as demais exceções não passam por eles.
/// </para>
/// </remarks>
public sealed class TooarkProblemDetailsOptions
{
  #region Properties

  /// <summary>
  /// Nível do log de uma exceção do Tooark respondida com status de erro do cliente (4xx). Padrão:
  /// <see cref="LogLevel.Warning"/>.
  /// </summary>
  /// <remarks>
  /// <para>
  /// O log leva o status e a mensagem, sem a exceção e sem a pilha de chamadas. O nível passa pelos filtros da seção
  /// <c>Logging</c>: com <c>Information</c> aqui e <c>"Default": "Warning"</c> em produção, os 4xx não são escritos,
  /// a menos que a categoria do manipulador seja liberada. <see cref="LogLevel.None"/> não registra nenhum 4xx na
  /// categoria do manipulador; no .NET 8, o registro que o próprio <c>UseExceptionHandler</c> faz de toda exceção,
  /// como <c>Error</c>, continua.
  /// </para>
  /// <para>
  /// Um 404 ou um 409 que faz parte da operação normal enche o log de avisos; desça para
  /// <see cref="LogLevel.Information"/>, ou use <see cref="StatusCodeLogLevels"/> para um status só. A partir da v5
  /// o padrão passa a ser <see cref="LogLevel.Information"/>.
  /// </para>
  /// </remarks>
  public LogLevel ClientErrorLogLevel { get; set; } = LogLevel.Warning;

  /// <summary>
  /// Nível do log de uma exceção do Tooark respondida com status de erro do servidor (5xx). Padrão:
  /// <see cref="LogLevel.Error"/>.
  /// </summary>
  /// <remarks>
  /// <para>
  /// O log de um 5xx leva a exceção, com a pilha de chamadas, qualquer que seja o nível.
  /// </para>
  /// <para>
  /// No .NET 10, o <c>UseExceptionHandler</c> não registra a exceção que um <c>IExceptionHandler</c> tratou, então
  /// este é o único registro dela: <see cref="LogLevel.None"/> deixa os 5xx sem log nenhum. No .NET 8, o middleware
  /// registra toda exceção como <c>Error</c>, na categoria
  /// <c>Microsoft.AspNetCore.Diagnostics.ExceptionHandlerMiddleware</c>, antes de chamar o manipulador, e esse
  /// registro não depende deste nível.
  /// </para>
  /// </remarks>
  public LogLevel ServerErrorLogLevel { get; set; } = LogLevel.Error;

  /// <summary>
  /// Nível do log por status, que vence o nível da faixa do status. Padrão: vazio.
  /// </summary>
  /// <remarks>
  /// A propriedade só tem leitura: acrescente as entradas ao dicionário. Por exemplo, <c>[401] = LogLevel.Warning</c>
  /// para acompanhar as falhas de autenticação, ou <c>[404] = LogLevel.Debug</c> para tirar os não encontrados do
  /// log de produção. <see cref="LogLevel.None"/> tira o status do log do manipulador; no .NET 8, o registro do
  /// <c>UseExceptionHandler</c> continua. Um 5xx continua levando a exceção, com a pilha de chamadas, no nível que
  /// vier daqui.
  /// </remarks>
  public IDictionary<int, LogLevel> StatusCodeLogLevels { get; } = new Dictionary<int, LogLevel>();

  /// <summary>
  /// Responde as falhas de validação do ASP.NET Core na lista <c>errors</c> do Tooark. Padrão: false.
  /// </summary>
  /// <remarks>
  /// <para>
  /// O <c>ValidationProblemDetails</c> do ASP.NET Core traz <c>errors</c> como um objeto com as mensagens por
  /// campo (<c>{ "Email": ["..."] }</c>); o Problem Details do Tooark traz <c>errors</c> como uma lista de
  /// <c>code</c>, <c>key</c> e <c>message</c>. Com true, as falhas de validação saem na lista do Tooark, uma entrada
  /// por mensagem, com o campo em <c>key</c>, o código padrão <c>T.ERR</c> e a mensagem traduzida, e o cliente da
  /// API recebe um único formato em <c>errors</c>. O <c>status</c>, o <c>type</c> e as extensões, como o
  /// <c>traceId</c>, continuam no corpo; o <c>title</c> passa a ser a frase padrão do status. Com false, as falhas de
  /// validação saem no formato do ASP.NET Core.
  /// </para>
  /// <para>
  /// Vale para a validação automática dos controllers com <c>[ApiController]</c> (sem o envelope do
  /// <c>AddTooarkModelStateEnvelope</c>, que responde com o <c>ResponseDto</c>), para o
  /// <c>ValidationProblem()</c> dos controllers e, no .NET 10, para a validação das minimal APIs e o
  /// <c>Results.ValidationProblem</c>. No .NET 8 o <c>Results.ValidationProblem</c> não passa pelo serviço de
  /// Problem Details e não é convertido: use o <c>TooarkResults.ValidationProblem</c>. A conversão é registrada pelo
  /// <c>AddTooarkProblemDetails</c>: com o <see cref="TooarkExceptionHandler"/> registrado sozinho, nada é
  /// convertido. A partir da v5 a conversão vem ligada.
  /// </para>
  /// </remarks>
  public bool ConvertValidationProblems { get; set; }

  #endregion

  #region Methods

  /// <summary>
  /// Resolve o nível do log de um status, pela mesma regra que o <see cref="TooarkExceptionHandler"/> aplica.
  /// </summary>
  /// <remarks>
  /// Serve para conferir a configuração sem capturar o log: num teste da aplicação, por exemplo, que garante que
  /// um 404 fica em <see cref="LogLevel.Debug"/> e que um 500 continua em <see cref="LogLevel.Error"/>.
  /// </remarks>
  /// <param name="statusCode">Status da resposta.</param>
  /// <returns>O nível configurado para o status, ou o da faixa dele.</returns>
  public LogLevel GetLogLevel(int statusCode)
  {
    // O nível do status vence o da faixa
    if (StatusCodeLogLevels.TryGetValue(statusCode, out var logLevel))
    {
      return logLevel;
    }

    return statusCode >= 500 ? ServerErrorLogLevel : ClientErrorLogLevel;
  }

  #endregion
}
