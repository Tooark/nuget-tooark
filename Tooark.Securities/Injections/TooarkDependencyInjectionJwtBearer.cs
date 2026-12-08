using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Tooark.Exceptions;
using Tooark.Securities.Internal;
using Tooark.Securities.Options;

namespace Tooark.Securities.Injections;

/// <summary>
/// Classe para adicionar o esquema de autenticação dos tokens JWT emitidos pelo próprio serviço.
/// </summary>
public static partial class TooarkDependencyInjection
{
  /// <summary>
  /// Adiciona o esquema de autenticação <c>Bearer</c> que valida os tokens emitidos por
  /// <see cref="JwtTokenService"/>, lendo a mesma seção <c>Jwt</c> e aplicando os mesmos parâmetros de validação.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Evita repetir chave, emissor e destinatário em um <c>AddJwtBearer</c> escrito à mão. A seção é conferida aqui,
  /// no registro. A chave pública (ou o segredo HMAC) é conferida no início da aplicação (<c>ValidateOnStart</c>),
  /// com as opções finais do JWT, que incluem um <c>services.Configure&lt;JwtOptions&gt;</c> ou <c>PostConfigure</c>
  /// da aplicação: sem uma chave de validação válida, o host não sobe. <c>MapInboundClaims</c> fica desligado, então
  /// as claims chegam ao <c>ClaimsPrincipal</c> com os nomes do token (<c>id</c>, <c>sub</c>, <c>login</c>), e não
  /// com os URIs do <c>ClaimTypes</c>.
  /// </para>
  /// <para>
  /// O esquema <c>Bearer</c> vira o esquema padrão de autenticação, a menos que a aplicação já tenha definido um.
  /// A aplicação ainda precisa de <c>app.UseAuthentication()</c> e <c>app.UseAuthorization()</c>.
  /// </para>
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <param name="configure">Ação opcional para ajustar o handler <c>JwtBearer</c>, executada por último.</param>
  /// <returns>A coleção de serviços com o esquema de autenticação adicionado.</returns>
  /// <exception cref="InternalServerErrorException">Quando a seção traz uma chave desconhecida, com a configuração estrita ligada, ou um algoritmo desconhecido. A chave de validação é conferida no início da aplicação.</exception>
  public static IServiceCollection AddTooarkJwtBearer(
    this IServiceCollection services,
    IConfiguration configuration,
    Action<JwtBearerOptions>? configure = null
  ) => AddTooarkJwtBearer(services, configuration, configureJwt: null, configureBearer: configure);

  /// <summary>
  /// Adiciona o esquema de autenticação <c>Bearer</c> que valida os tokens emitidos por
  /// <see cref="JwtTokenService"/>, com as opções da seção <c>Jwt</c> ajustadas por código.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Faz o mesmo que <see cref="AddTooarkJwtBearer(IServiceCollection, IConfiguration, Action{JwtBearerOptions})"/>,
  /// com <paramref name="configureJwt"/> aplicado às opções do JWT depois da leitura da seção. Os parâmetros de
  /// validação do handler são montados com as opções finais do JWT, as mesmas que o <see cref="JwtTokenService"/>
  /// recebe: a seção, as ações de todos os registros e um <c>Configure</c> ou <c>PostConfigure</c> da aplicação. O
  /// token emitido pelo serviço é aceito pelo esquema sem repetir a ação nos dois métodos.
  /// </para>
  /// <para>
  /// A ação também é acrescentada às opções do JWT registradas no container, que leem a seção uma única vez. Como
  /// ela roda uma vez por chamada nas mesmas opções, deve atribuir valores, e não acrescentar itens a um array.
  /// </para>
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <param name="configureJwt">Ação para configurar programaticamente as opções do JWT, executada depois da leitura da seção.</param>
  /// <param name="configureBearer">Ação para ajustar o handler <c>JwtBearer</c>, executada por último.</param>
  /// <returns>A coleção de serviços com o esquema de autenticação adicionado.</returns>
  /// <exception cref="InternalServerErrorException">Quando a seção traz uma chave desconhecida, com a configuração estrita ligada, ou um algoritmo desconhecido. A chave de validação é conferida no início da aplicação.</exception>
  public static IServiceCollection AddTooarkJwtBearer(
    this IServiceCollection services,
    IConfiguration configuration,
    Action<JwtOptions>? configureJwt,
    Action<JwtBearerOptions>? configureBearer
  )
  {
    // Confere a seção no registro; as chaves dependem das opções finais, que um Configure à parte ainda completa
    StrictConfiguration.Bind(configuration, JwtOptions.Section, new JwtOptions());

    // Registra as opções do JWT a partir da configuração, como AddTooarkJwtToken
    AddSectionOptions(services, configuration, JwtOptions.Section, configureJwt);

    // Confere a chave de validação no início da aplicação, com as opções finais, e não na primeira requisição
    services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<JwtOptions>, JwtValidationKeyValidator>());
    services.AddOptions<JwtOptions>().ValidateOnStart();

    var builder = services.AddAuthentication();

    // Esquema padrão: só quando a aplicação ainda não definiu
    services.Configure<AuthenticationOptions>(authentication =>
    {
      authentication.DefaultScheme ??= JwtBearerDefaults.AuthenticationScheme;
    });

    // Parâmetros montados com as opções finais do JWT, as mesmas do JwtTokenService; registrados antes do handler,
    // para que o ajuste do consumidor rode por último
    services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
      .Configure<IOptions<JwtOptions>>((bearer, jwt) =>
      {
        var options = jwt.Value;

        bearer.TokenValidationParameters = JwtValidation.BuildParameters(options, JwtSigningKeys.Load(options).ValidationKey!);
        bearer.MapInboundClaims = false;
      });

    builder.AddJwtBearer(JwtBearerDefaults.AuthenticationScheme, bearer => configureBearer?.Invoke(bearer));

    return services;
  }
}
