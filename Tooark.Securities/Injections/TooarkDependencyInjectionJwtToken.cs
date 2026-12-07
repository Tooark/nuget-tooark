using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Tooark.Securities.Interfaces;
using Tooark.Securities.Options;

namespace Tooark.Securities.Injections;

/// <summary>
/// Classe para adicionar o serviço de token JWT ao container de injeção de dependência.
/// </summary>
public static partial class TooarkDependencyInjection
{
  /// <summary>
  /// Adiciona o serviço de token JWT ao container de injeção de dependência, permitindo configuração de options.
  /// </summary>
  /// <remarks>
  /// As chaves são carregadas e conferidas na criação do <see cref="JwtTokenService"/>, na primeira vez em que
  /// ele é injetado. Com a configuração estrita ligada, a seção é lida aqui, no registro: uma chave desconhecida
  /// ou um <see cref="JwtOptions.Algorithm"/> fora da lista já falham no startup. O registro não sobrepõe um
  /// <see cref="IJwtTokenService"/> que a aplicação já registrou, e chamar mais de uma vez não repete o serviço.
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <returns>A coleção de serviços com o serviço de token JWT adicionado.</returns>
  /// <exception cref="Tooark.Exceptions.InternalServerErrorException">Quando a configuração estrita está ligada e a seção traz uma chave desconhecida ou um algoritmo não suportado.</exception>
  public static IServiceCollection AddTooarkJwtToken(this IServiceCollection services, IConfiguration configuration)
  {
    // Com a configuração estrita ligada, uma chave desconhecida na seção falha aqui, no registro: as opções
    // abaixo só são lidas no primeiro uso do serviço
    StrictConfiguration.Validate<JwtOptions>(configuration, JwtOptions.Section);

    // Registra as opções do JWT a partir da configuração
    services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.Section));

    // Registra o serviço de token JWT, sem sobrepor o que a aplicação já registrou
    services.TryAddSingleton<IJwtTokenService, JwtTokenService>();

    return services;
  }
}
