using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Tooark.Exceptions;
using Tooark.Securities.Interfaces;
using Tooark.Securities.Internal;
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
  /// <para>
  /// A seção é conferida aqui, no registro: uma chave desconhecida, com a configuração estrita ligada, ou um
  /// <see cref="JwtOptions.Algorithm"/> fora da lista falham já na chamada. As chaves e as opções de emissão são
  /// conferidas no início da aplicação (<c>ValidateOnStart</c>), com as opções finais, que incluem um
  /// <c>services.Configure&lt;JwtOptions&gt;</c> ou <c>PostConfigure</c> da aplicação: uma chave ausente ou inválida
  /// ou uma validade zero com chave de assinatura impedem o host de subir, com a configuração estrita ligada ou
  /// desligada. Sem host, a falha chega na primeira injeção do serviço.
  /// </para>
  /// <para>
  /// O registro não sobrepõe um <see cref="IJwtTokenService"/> que a aplicação já registrou, e chamar mais de uma vez
  /// não repete o serviço nem a leitura da seção.
  /// </para>
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <returns>A coleção de serviços com o serviço de token JWT adicionado.</returns>
  /// <exception cref="InternalServerErrorException">Quando a seção traz uma chave desconhecida, com a configuração estrita ligada, ou um algoritmo não suportado.</exception>
  public static IServiceCollection AddTooarkJwtToken(this IServiceCollection services, IConfiguration configuration)
    => AddTooarkJwtToken(services, configuration, configure: null);

  /// <summary>
  /// Adiciona o serviço de token JWT ao container de injeção de dependência, com as opções lidas da seção
  /// <c>Jwt</c> e ajustadas por código.
  /// </summary>
  /// <remarks>
  /// <para>
  /// A ação roda depois da leitura da seção. A seção é conferida aqui, no registro; as chaves e as opções de emissão,
  /// no início da aplicação (<c>ValidateOnStart</c>), com as opções finais: a ação, as de outras chamadas e qualquer
  /// <c>services.Configure&lt;JwtOptions&gt;</c> ou <c>PostConfigure</c> da aplicação. Uma chave ausente ou inválida
  /// ou uma validade zero com chave de assinatura impedem o host de subir, com a configuração estrita ligada ou
  /// desligada; sem host, a falha chega na primeira injeção do serviço.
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
  /// <exception cref="InternalServerErrorException">Quando a seção traz uma chave desconhecida, com a configuração estrita ligada, ou um algoritmo não suportado.</exception>
  public static IServiceCollection AddTooarkJwtToken(
    this IServiceCollection services,
    IConfiguration configuration,
    Action<JwtOptions>? configure
  )
  {
    // Confere a seção no registro; as chaves dependem das opções finais, que um Configure à parte ainda completa
    StrictConfiguration.Bind(configuration, JwtOptions.Section, new JwtOptions());

    // Registra as opções do JWT a partir da configuração, com a ação por cima
    AddSectionOptions(services, configuration, JwtOptions.Section, configure);

    // Confere as chaves no início da aplicação, com as opções finais, e não na primeira injeção do serviço
    services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>());
    services.AddOptions<JwtOptions>().ValidateOnStart();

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
