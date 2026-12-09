using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Tooark.AspNetCore.ExceptionHandling;
using Tooark.AspNetCore.Internal;
using Tooark.Exceptions;

namespace Tooark.AspNetCore.Injections;

/// <summary>
/// Classe de extensão para adicionar as integrações do ASP.NET Core ao container de injeção de dependência.
/// </summary>
public static partial class TooarkDependencyInjection
{
  /// <summary>
  /// Faz as exceções do Tooark responderem com Problem Details (RFC 9457), no status que cada exceção define,
  /// em controllers e minimal APIs.
  /// </summary>
  /// <remarks>
  /// Registra o <c>AddProblemDetails</c> do ASP.NET Core e o <see cref="TooarkExceptionHandler"/>. Uma
  /// <see cref="TooarkException"/> lançada em qualquer ponto da requisição responde com o status de
  /// <see cref="TooarkException.GetStatusCode"/> e um corpo <c>application/problem+json</c> com <c>status</c>,
  /// <c>title</c>, <c>detail</c>, <c>instance</c> e a lista <c>errors</c>, com código, chave e mensagem
  /// traduzida de cada item de notificação. As demais exceções seguem para o tratamento padrão do ASP.NET Core,
  /// que responde 500 sem detalhes da exceção.
  /// <para>
  /// O manipulador só roda com o <c>app.UseExceptionHandler()</c>, sem argumentos, no pipeline, antes dos
  /// middlewares que podem lançar (autenticação, autorização, endpoints). O <c>AddProblemDetails</c> é o que
  /// permite chamar o <c>UseExceptionHandler</c> sem um caminho de erro.
  /// </para>
  /// <para>
  /// Independe do <see cref="AddTooarkModelStateEnvelope"/>: a falha de validação dos controllers com
  /// <c>[ApiController]</c> continua respondendo o que o envelope define. Este registro cobre as exceções, as
  /// notificações devolvidas pelas minimal APIs com o <c>TooarkResults</c> e, por padrão, as falhas de validação
  /// do ASP.NET Core que não passam pelo envelope
  /// (<see cref="TooarkProblemDetailsOptions.ConvertValidationProblems"/>). Chamar mais de uma vez não repete o
  /// manipulador nem a conversão.
  /// </para>
  /// <para>
  /// As <see cref="TooarkProblemDetailsOptions"/>, configuradas com
  /// <c>services.Configure&lt;TooarkProblemDetailsOptions&gt;(...)</c> ou lidas da configuração pela sobrecarga
  /// <see cref="AddTooarkProblemDetails(IServiceCollection, IConfiguration, Action{TooarkProblemDetailsOptions}?)"/>,
  /// definem o nível do log de cada exceção respondida (por padrão <c>Information</c> para 4xx e <c>Error</c> para 5xx)
  /// e se os problemas de validação do ASP.NET Core saem na lista <c>errors</c> do Tooark (ligado por padrão). Os
  /// níveis das opções finais são conferidos no início da aplicação, de onde quer que venham: um nível que não é um
  /// valor de <c>LogLevel</c> impede o host de subir, com <c>Options.ProblemDetails.LogLevelInvalid</c>.
  /// </para>
  /// <para>
  /// Diferente das opções dos demais pacotes, congeladas no valor conferido no início, estas acompanham a recarga da
  /// configuração, com a mesma conferência: um valor novo que falha é descartado, com um aviso (<c>Warning</c>) no log
  /// da categoria <see cref="TooarkProblemDetailsOptions"/>, e o último conferido continua valendo.
  /// </para>
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configure">
  /// Ação opcional sobre as <see cref="ProblemDetailsOptions"/> do ASP.NET Core, como o
  /// <c>CustomizeProblemDetails</c>, aplicada a todo Problem Details da aplicação.
  /// </param>
  /// <returns>A coleção de serviços com o Problem Details configurado.</returns>
  public static IServiceCollection AddTooarkProblemDetails(
    this IServiceCollection services,
    Action<ProblemDetailsOptions>? configure = null
  )
  {
    // O serviço de Problem Details do ASP.NET Core, com as opções da aplicação quando informadas (nulo não configura
    // nada, como no AddProblemDetails sem argumentos)
    services.AddProblemDetails(configure);

    // As opções do Problem Details são lidas pelo escritor do ASP.NET Core; o host já as registra, mas um
    // container montado à mão não
    services.AddOptions();

    // O manipulador entra uma única vez: o AddExceptionHandler do ASP.NET Core repetiria o registro
    services.TryAddEnumerable(ServiceDescriptor.Singleton<IExceptionHandler, TooarkExceptionHandler>());

    // A conversão dos problemas de validação fica registrada e age enquanto a opção estiver ligada; o MVC escreve
    // os dele pelos formatadores, e os demais passam pelo serviço de Problem Details
    services.TryAddEnumerable(
      ServiceDescriptor.Singleton<IPostConfigureOptions<ProblemDetailsOptions>, ValidationProblemPostConfigure>());
    services.TryAddEnumerable(ServiceDescriptor.Singleton<IConfigureOptions<MvcOptions>, ValidationProblemMvcSetup>());

    // As opções acompanham a recarga da configuração, com a mesma conferência do início: o valor novo que falha é
    // descartado, com um aviso no log, e o último conferido continua valendo. Vem antes da conferência, que assim não
    // congela o valor
    OptionsOnStart.FollowReload<TooarkProblemDetailsOptions>(services, ProblemDetailsReloadRejected);

    // Confere os níveis do log das opções finais no início da aplicação, de onde quer que venham: a seção, a ação da
    // outra sobrecarga ou um services.Configure da aplicação. Um nível inválido quebraria o log da exceção respondida
    OptionsOnStart.Validate<TooarkProblemDetailsOptions>(services, options => options.Validate());

    // Retorna os serviços
    return services;
  }

  /// <summary>
  /// Faz as exceções do Tooark responderem com Problem Details (RFC 9457), como a outra sobrecarga, com as
  /// <see cref="TooarkProblemDetailsOptions"/> lidas da seção <c>ProblemDetails</c> da configuração.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Registra o mesmo serviço de Problem Details, o mesmo manipulador e a mesma conversão dos problemas de validação que
  /// <see cref="AddTooarkProblemDetails(IServiceCollection, Action{ProblemDetailsOptions}?)"/>, e acrescenta a leitura
  /// das opções do Tooark. Serve para variar os níveis do log por ambiente pelo <c>appsettings.{ambiente}.json</c>.
  /// </para>
  /// <para>
  /// A seção é opcional: sem ela, valem os padrões das opções. Ela é lida aqui, no registro, com a configuração
  /// estrita: uma chave desconhecida falha já na chamada, com <c>Options.Configuration.UnknownKey</c>. Os níveis são
  /// conferidos no início da aplicação (<c>ValidateOnStart</c>), com as opções finais, e não na primeira exceção
  /// respondida: um nível que não é um valor de <c>LogLevel</c> impede o host de subir, com
  /// <c>Options.ProblemDetails.LogLevelInvalid</c>.
  /// </para>
  /// <para>
  /// A recarga da configuração chega às opções, com a mesma leitura estrita e a mesma conferência: um valor novo com
  /// chave desconhecida, nível inválido ou valor que o binder não converte é descartado, com um aviso no log, e o
  /// anterior continua valendo. A recarga nunca derruba a aplicação que está no ar.
  /// </para>
  /// <para>
  /// O <paramref name="configure"/> roda depois da seção. Um <c>services.Configure&lt;TooarkProblemDetailsOptions&gt;</c>
  /// da aplicação continua valendo, na ordem em que foi registrado. As <see cref="ProblemDetailsOptions"/> do ASP.NET
  /// Core, como o <c>CustomizeProblemDetails</c>, continuam pela outra sobrecarga, que pode ser chamada junto com esta,
  /// ou por <c>services.Configure&lt;ProblemDetailsOptions&gt;</c>. Chamar mais de uma vez não repete o manipulador nem
  /// a conversão.
  /// </para>
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <param name="configure">Ação opcional sobre as opções do Tooark, aplicada depois da seção.</param>
  /// <returns>A coleção de serviços com o Problem Details configurado.</returns>
  /// <exception cref="ArgumentNullException">Se a coleção de serviços ou a configuração forem nulas.</exception>
  /// <exception cref="InternalServerErrorException">
  /// Quando a seção traz uma chave desconhecida, com a configuração estrita ligada.
  /// </exception>
  public static IServiceCollection AddTooarkProblemDetails(
    this IServiceCollection services,
    IConfiguration configuration,
    Action<TooarkProblemDetailsOptions>? configure = null
  )
  {
    ArgumentNullException.ThrowIfNull(services);
    ArgumentNullException.ThrowIfNull(configuration);

    // Carrega da configuração e aplica os overrides programáticos por cima
    void Apply(TooarkProblemDetailsOptions options)
    {
      StrictConfiguration.Bind(configuration, TooarkProblemDetailsOptions.Section, options);
      configure?.Invoke(options);
    }

    // Confere a seção no registro: uma chave desconhecida falha aqui. Os níveis dependem das opções finais, que um
    // Configure à parte ainda completa, e são conferidos no início da aplicação
    Apply(new TooarkProblemDetailsOptions());

    // Registra as opções pelo sistema de options, com a mesma leitura da seção
    services.AddOptions<TooarkProblemDetailsOptions>().Configure(Apply);

    // A recarga da configuração avisa o monitor, que lê a seção de novo e confere o valor novo. Uma segunda chamada não
    // repete o aviso
    services.TryAddEnumerable(ServiceDescriptor.Singleton<IOptionsChangeTokenSource<TooarkProblemDetailsOptions>>(
      new ConfigurationChangeTokenSource<TooarkProblemDetailsOptions>(configuration)));

    // O serviço de Problem Details, o manipulador e a conversão, como na outra sobrecarga
    return services.AddTooarkProblemDetails();
  }

  /// <summary>
  /// Registra no log o valor novo das <see cref="TooarkProblemDetailsOptions"/> descartado numa recarga.
  /// </summary>
  /// <param name="provider">O container, de onde vem o log; sem log registrado, nada é escrito.</param>
  /// <param name="exception">A falha do valor novo.</param>
  private static void ProblemDetailsReloadRejected(IServiceProvider provider, Exception exception)
  {
    var logger = provider.GetService<ILogger<TooarkProblemDetailsOptions>>() ?? NullLogger<TooarkProblemDetailsOptions>.Instance;

    logger.LogWarning(
      exception,
      "Tooark Problem Details options reload rejected; the previous options stay in use: {Reason}",
      exception.Message);
  }
}
