using Microsoft.Extensions.Logging;
using Tooark.Exceptions;

namespace Tooark.AspNetCore.ExceptionHandling;

/// <summary>
/// Opções do Problem Details do Tooark: o nível do log de cada exceção respondida pelo
/// <see cref="TooarkExceptionHandler"/> e a conversão dos problemas de validação do ASP.NET Core.
/// </summary>
/// <remarks>
/// <para>
/// Configure com <c>services.Configure&lt;TooarkProblemDetailsOptions&gt;(...)</c>, antes ou depois do
/// <c>AddTooarkProblemDetails</c>, ou pela seção <see cref="Section"/> da configuração, com a sobrecarga do
/// <c>AddTooarkProblemDetails</c> que recebe o <c>IConfiguration</c> (desde a v5.1.0). As opções são lidas do container
/// da requisição a cada resposta.
/// </para>
/// <para>
/// Com o <c>AddTooarkProblemDetails</c>, elas acompanham a recarga da configuração, conferida como no início: um valor
/// novo que falha é descartado, com um aviso no log desta categoria, e o último conferido continua valendo. As opções dos
/// demais pacotes do Tooark ficam com o valor conferido no início até a aplicação reiniciar.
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
  #region Constants

  /// <summary>
  /// Seção de configuração lida pelo <c>AddTooarkProblemDetails</c> que recebe o <c>IConfiguration</c>.
  /// </summary>
  public const string Section = "ProblemDetails";

  #endregion

  #region Properties

  /// <summary>
  /// Nível do log de uma exceção do Tooark respondida com status de erro do cliente (4xx). Padrão:
  /// <see cref="LogLevel.Information"/>.
  /// </summary>
  /// <remarks>
  /// <para>
  /// O log leva o status e a mensagem, sem a exceção e sem a pilha de chamadas. O nível passa pelos filtros da seção
  /// <c>Logging</c>: com <c>Information</c> aqui e <c>"Default": "Warning"</c> em produção, os 4xx não são escritos,
  /// a menos que a categoria do manipulador seja liberada. <see cref="LogLevel.None"/> não registra nenhum 4xx.
  /// </para>
  /// <para>
  /// Um 404 ou um 409 faz parte da operação normal; suba para <see cref="LogLevel.Warning"/> para acompanhar os
  /// erros do cliente, ou use <see cref="StatusCodeLogLevels"/> para um status só. Até a 4.x o padrão era
  /// <see cref="LogLevel.Warning"/>.
  /// </para>
  /// </remarks>
  public LogLevel ClientErrorLogLevel { get; set; } = LogLevel.Information;

  /// <summary>
  /// Nível do log de uma exceção do Tooark respondida com status de erro do servidor (5xx). Padrão:
  /// <see cref="LogLevel.Error"/>.
  /// </summary>
  /// <remarks>
  /// O log de um 5xx leva a exceção, com a pilha de chamadas, qualquer que seja o nível. O <c>UseExceptionHandler</c>
  /// não registra a exceção que um <c>IExceptionHandler</c> tratou, então este é o único registro dela:
  /// <see cref="LogLevel.None"/> deixa os 5xx sem log nenhum.
  /// </remarks>
  public LogLevel ServerErrorLogLevel { get; set; } = LogLevel.Error;

  /// <summary>
  /// Nível do log por status, que vence o nível da faixa do status. Padrão: vazio.
  /// </summary>
  /// <remarks>
  /// A propriedade só tem leitura: acrescente as entradas ao dicionário. Por exemplo, <c>[401] = LogLevel.Warning</c>
  /// para acompanhar as falhas de autenticação, ou <c>[404] = LogLevel.Debug</c> para tirar os não encontrados do
  /// log de produção. <see cref="LogLevel.None"/> tira o status do log. Um 5xx continua levando a exceção, com a
  /// pilha de chamadas, no nível que vier daqui.
  /// </remarks>
  public IDictionary<int, LogLevel> StatusCodeLogLevels { get; } = new Dictionary<int, LogLevel>();

  /// <summary>
  /// Responde as falhas de validação do ASP.NET Core na lista <c>errors</c> do Tooark. Padrão: true.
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
  /// <c>ValidationProblem()</c> dos controllers, para a validação das minimal APIs e para o
  /// <c>Results.ValidationProblem</c>. A conversão é registrada pelo <c>AddTooarkProblemDetails</c>: com o
  /// <see cref="TooarkExceptionHandler"/> registrado sozinho, nada é convertido. Na 4.x, onde a opção surgiu
  /// (v4.10.0), o padrão era false.
  /// </para>
  /// </remarks>
  public bool ConvertValidationProblems { get; set; } = true;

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

  /// <summary>
  /// Confere os níveis do log: cada um precisa ser um valor de <see cref="LogLevel"/>.
  /// </summary>
  /// <remarks>
  /// O binder de configuração aceita um número no lugar do nome do nível, mesmo fora dos valores de
  /// <see cref="LogLevel"/> (<c>"ClientErrorLogLevel": 9</c>), e esse nível quebraria o log da exceção respondida. O
  /// <c>AddTooarkProblemDetails</c> chama este método no início da aplicação, com as opções finais: a seção, a ação e
  /// qualquer <c>services.Configure&lt;TooarkProblemDetailsOptions&gt;</c> da aplicação.
  /// </remarks>
  /// <exception cref="InternalServerErrorException">
  /// Quando um nível não é um valor de <see cref="LogLevel"/>, com <c>Options.ProblemDetails.LogLevelInvalid</c>, a
  /// propriedade (ou <c>StatusCodeLogLevels:{status}</c>) e o valor.
  /// </exception>
  public void Validate()
  {
    ValidateLogLevel(nameof(ClientErrorLogLevel), ClientErrorLogLevel);
    ValidateLogLevel(nameof(ServerErrorLogLevel), ServerErrorLogLevel);

    foreach (var (statusCode, logLevel) in StatusCodeLogLevels)
    {
      ValidateLogLevel($"{nameof(StatusCodeLogLevels)}:{statusCode}", logLevel);
    }
  }

  #endregion

  #region Private Methods

  /// <summary>
  /// Confere se o nível é um valor de <see cref="LogLevel"/>.
  /// </summary>
  /// <param name="name">Nome da opção, para a mensagem.</param>
  /// <param name="logLevel">Nível informado.</param>
  /// <exception cref="InternalServerErrorException">Quando o nível não é um valor de <see cref="LogLevel"/>.</exception>
  private static void ValidateLogLevel(string name, LogLevel logLevel)
  {
    if (!Enum.IsDefined(logLevel))
    {
      throw new InternalServerErrorException($"Options.ProblemDetails.LogLevelInvalid;{name};{(int)logLevel}");
    }
  }

  #endregion
}
