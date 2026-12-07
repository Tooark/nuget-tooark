using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Tooark.Exceptions;
using Tooark.Securities.Interfaces;
using Tooark.Securities.Options;

namespace Tooark.Securities.Injections;

/// <summary>
/// Classe para adicionar o serviço de token JWT ao container de injeção de dependência.
/// </summary>
public static partial class TooarkDependencyInjection
{
  /// <summary>
  /// Adiciona o serviço de token JWT ao container de injeção de dependência, com as opções lidas da seção
  /// <c>Jwt</c>.
  /// </summary>
  /// <remarks>
  /// As opções e as chaves são conferidas aqui, no registro: uma chave inválida, um
  /// <see cref="JwtOptions.Algorithm"/> fora da lista ou uma validade zero com chave de assinatura falham no
  /// startup, com a configuração estrita ligada ou desligada. O registro não sobrepõe um
  /// <see cref="IJwtTokenService"/> que a aplicação já registrou, e chamar mais de uma vez não repete o serviço nem
  /// a leitura da seção.
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <returns>A coleção de serviços com o serviço de token JWT adicionado.</returns>
  /// <exception cref="InternalServerErrorException">Quando as opções do JWT ou as chaves são inválidas.</exception>
  public static IServiceCollection AddTooarkJwtToken(this IServiceCollection services, IConfiguration configuration)
    => AddTooarkJwtToken(services, configuration, configure: null);

  /// <summary>
  /// Adiciona o serviço de token JWT ao container de injeção de dependência, com as opções lidas da seção
  /// <c>Jwt</c> e ajustadas por código.
  /// </summary>
  /// <remarks>
  /// <para>
  /// A ação roda depois da leitura da seção, e as opções resultantes são conferidas aqui, no registro, com as chaves:
  /// uma chave inválida, um <see cref="JwtOptions.Algorithm"/> fora da lista ou uma validade zero com chave de
  /// assinatura falham no startup, com a configuração estrita ligada ou desligada.
  /// </para>
  /// <para>
  /// A seção é lida uma única vez nas opções registradas, mesmo com <c>AddTooarkSecurities</c> ou
  /// <c>AddTooarkJwtBearer</c> na mesma aplicação, e as ações de cada chamada rodam na ordem das chamadas. O
  /// <c>AddTooarkJwtBearer</c> monta os parâmetros de validação com a seção e a própria ação: para o token emitido
  /// ser aceito pelo esquema, passe a mesma ação aos dois métodos. Como ela roda uma vez por chamada nas mesmas
  /// opções, a ação deve atribuir valores, e não acrescentar itens a um array.
  /// </para>
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <param name="configure">Ação para configurar programaticamente as opções, executada depois da leitura da seção.</param>
  /// <returns>A coleção de serviços com o serviço de token JWT adicionado.</returns>
  /// <exception cref="InternalServerErrorException">Quando as opções do JWT ou as chaves são inválidas.</exception>
  public static IServiceCollection AddTooarkJwtToken(
    this IServiceCollection services,
    IConfiguration configuration,
    Action<JwtOptions>? configure
  )
  {
    // Confere as opções e as chaves no startup, e não na primeira injeção do serviço
    JwtTokenService.LoadKeys(ReadJwtOptions(configuration, configure));

    // Registra as opções do JWT a partir da configuração, com a ação por cima
    AddSectionOptions(services, configuration, JwtOptions.Section, configure);

    // Registra o serviço de token JWT, sem sobrepor o que a aplicação já registrou
    services.TryAddSingleton<IJwtTokenService, JwtTokenService>();

    return services;
  }

  /// <summary>
  /// Lê as opções do JWT da seção <c>Jwt</c> e aplica a ação do chamador por cima.
  /// </summary>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <param name="configure">Ação opcional de configuração programática.</param>
  /// <returns>As opções lidas.</returns>
  /// <exception cref="InternalServerErrorException">Quando a seção traz uma chave desconhecida, com a configuração estrita ligada, ou um algoritmo não suportado.</exception>
  private static JwtOptions ReadJwtOptions(IConfiguration configuration, Action<JwtOptions>? configure)
  {
    // O algoritmo desconhecido chega com a chave de mensagem, com a configuração estrita ligada ou desligada
    var options = new JwtOptions();
    StrictConfiguration.Bind(configuration, JwtOptions.Section, options);
    configure?.Invoke(options);

    return options;
  }
}
