using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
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
  /// Evita repetir chave, emissor e destinatário em um <c>AddJwtBearer</c> escrito à mão. A chave pública (ou o
  /// segredo HMAC) é carregada e validada aqui, no startup. <c>MapInboundClaims</c> fica desligado, então as claims
  /// chegam ao <c>ClaimsPrincipal</c> com os nomes do token (<c>id</c>, <c>sub</c>, <c>login</c>), e não com os
  /// URIs do <c>ClaimTypes</c>.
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
  /// <exception cref="InternalServerErrorException">Quando as opções do JWT são inválidas ou não há chave de validação.</exception>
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
  /// validação do handler são montados aqui, com a seção e essa ação; as ações passadas a outras chamadas
  /// (<c>AddTooarkJwtToken</c>) não entram neles. Para o token emitido pelo <see cref="JwtTokenService"/> ser aceito
  /// pelo esquema, passe a mesma ação aos dois métodos.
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
  /// <exception cref="InternalServerErrorException">Quando as opções do JWT são inválidas ou não há chave de validação.</exception>
  public static IServiceCollection AddTooarkJwtBearer(
    this IServiceCollection services,
    IConfiguration configuration,
    Action<JwtOptions>? configureJwt,
    Action<JwtBearerOptions>? configureBearer
  )
  {
    // Carrega e valida as chaves no startup, e não na primeira requisição
    var options = ReadJwtOptions(configuration, configureJwt);
    var keys = JwtSigningKeys.Load(options);

    // Sem chave de validação não há como aceitar token nenhum
    if (!keys.CanValidate)
    {
      throw new InternalServerErrorException("Options.Jwt.KeyNotConfigured;PublicKey");
    }

    // Registra as opções do JWT a partir da configuração, como AddTooarkJwtToken
    AddSectionOptions(services, configuration, JwtOptions.Section, configureJwt);

    var parameters = JwtValidation.BuildParameters(options, keys.ValidationKey!);
    var builder = services.AddAuthentication();

    // Esquema padrão: só quando a aplicação ainda não definiu
    services.Configure<AuthenticationOptions>(authentication =>
    {
      authentication.DefaultScheme ??= JwtBearerDefaults.AuthenticationScheme;
    });

    // Handler com os mesmos parâmetros do JwtTokenService; o consumidor ajusta por último
    builder.AddJwtBearer(JwtBearerDefaults.AuthenticationScheme, bearer =>
    {
      bearer.TokenValidationParameters = parameters;
      bearer.MapInboundClaims = false;

      configureBearer?.Invoke(bearer);
    });

    return services;
  }
}
