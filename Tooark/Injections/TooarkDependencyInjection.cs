using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Tooark.Extensions.Injections;
using Tooark.Mediator.Injections;
using Tooark.Observability.Injections;
using Tooark.Observability.Options;
using Tooark.Sanitizers.Injections;
using Tooark.Securities.Injections;
using Tooark.Securities.Options;

namespace Tooark.Injections;

/// <summary>
/// Classe de extensão para injeção de dependência do projeto Tooark.
/// </summary>
public static partial class TooarkDependencyInjection
{
  #region Methods

  /// <summary>
  /// Adiciona as injeções de dependência dos projetos Tooark.
  /// </summary>
  /// <remarks>
  /// Registra sempre o localizador das mensagens (<c>Tooark.Extensions</c>, que atende também o <c>Tooark.Dtos</c> e o
  /// <c>Tooark.ValueObjects</c>), o <c>Tooark.Mediator</c>, o <c>Tooark.Sanitizers</c> e o hash de senha do
  /// <c>Tooark.Securities</c>, que têm padrão seguro sem configuração. Com a seção <c>Jwt</c> ou a seção
  /// <c>Cryptography</c>, registra o <c>Tooark.Securities</c> inteiro pelo <c>AddTooarkSecurities</c>, que acrescenta o
  /// Data Protection quando a seção <c>DataProtection</c> existe; com a seção <c>Observability</c>, o
  /// <c>Tooark.Observability</c>.
  /// <para>
  /// Sem <paramref name="assemblies"/>, os manipuladores do mediador são procurados no assembly que
  /// chamou este método. Informe os assemblies quando os manipuladores estiverem em outro projeto,
  /// como é comum em aplicação em camadas. Chamar <c>AddTooarkMediator</c> depois, para acrescentar
  /// outros assemblies ou configurar as opções, é seguro: o registro dos manipuladores não duplica.
  /// </para>
  /// <para>
  /// A unidade de trabalho fica de fora, porque <c>AddTooarkMediatorUnitOfWork</c> precisa do tipo do
  /// contexto do Entity Framework. Registre-a na aplicação quando for usá-la.
  /// </para>
  /// <para>
  /// O storage também fica de fora: o agregador traz só as abstrações do <c>Tooark.Storage</c>, e o provedor
  /// (<c>Tooark.Storage.Aws</c> ou <c>Tooark.Storage.Gcp</c>) é instalado e registrado pela aplicação.
  /// </para>
  /// <para>
  /// Os segredos também: o agregador traz só as abstrações do <c>Tooark.Secrets</c>. O cofre é uma fonte de
  /// configuração, adicionada pela aplicação antes de a configuração chegar a este método.
  /// </para>
  /// <para>
  /// As demais libs referenciadas precisam de um tipo, de um esquema ou de uma decisão da aplicação, e são registradas
  /// por ela: <c>AddTooarkProblemDetails</c>, <c>AddTooarkModelStateEnvelope</c>, <c>AddTooarkValidationAttributes</c>
  /// e <c>AddTooarkTenant</c> com <c>UseTooarkTenant</c> (<c>Tooark.AspNetCore</c>);
  /// <c>AddTooarkEntityFrameworkCore</c> com <c>AddTooarkInterceptors</c> (<c>Tooark.Entities.EntityFrameworkCore</c>);
  /// <c>AddTooarkHttpClient</c> e <c>AddTooarkNamedHttpClient</c> (<c>Tooark.Http</c>); <c>AddTooarkJwtBearer</c> e,
  /// sem as seções <c>Jwt</c> e <c>Cryptography</c>, <c>AddTooarkDataProtection</c> (<c>Tooark.Securities</c>); e os
  /// esquemas do <c>Tooark.Securities.OpenId</c> (<c>AddTooarkOpenIdSso</c>, <c>AddTooarkOpenIdBearer</c>,
  /// <c>AddTooarkEntraSso</c>, <c>AddTooarkEntraBearer</c>, <c>AddTooarkGoogleSso</c>, <c>AddTooarkGoogleBearer</c>).
  /// </para>
  /// </remarks>
  /// <param name="services">A coleção de serviços para adicionar o serviço.</param>
  /// <param name="configuration">A configuração da aplicação.</param>
  /// <param name="assemblies">Assemblies a varrer em busca dos manipuladores do mediador.</param>
  /// <returns>A coleção de serviços adicionados.</returns>
  [MethodImpl(MethodImplOptions.NoInlining)] // NoInlining garante que GetCallingAssembly retorne o assembly do usuário
  public static IServiceCollection AddTooarkService(
    this IServiceCollection services,
    IConfiguration? configuration = null,
    params Assembly[] assemblies
  )
  {
    // Captura o assembly chamador antes de descer a pilha. Repassar o assembly é obrigatório: sem ele,
    // o GetCallingAssembly de dentro do AddTooarkMediator devolveria este assembly, o do agregador, que
    // não tem manipulador algum — o mediador subiria vazio e falharia só em execução.
    var handlerAssemblies = assemblies is { Length: > 0 } ? assemblies : [Assembly.GetCallingAssembly()];

    // Adiciona o localizador das mensagens. O AddTooarkDtos e o AddTooarkValueObjects só repassam para este registro,
    // e chamá-los também deixaria o localizador registrado mais de uma vez
    services.AddTooarkExtensions();

    // Adiciona as injeções de dependência Mediator
    services.AddTooarkMediator(handlerAssemblies);

    // Adiciona os sanitizadores, que têm padrão seguro e leem a seção Sanitizers quando ela existe
    if (configuration is not null)
    {
      services.AddTooarkSanitizers(configuration);
    }
    else
    {
      services.AddTooarkSanitizers();
    }

    // Com a seção do JWT ou a da criptografia, registra o Securities inteiro, que inclui o hash de senha
    if (configuration is not null &&
      (configuration.GetSection(JwtOptions.Section).Exists() || configuration.GetSection(CryptographyOptions.Section).Exists()))
    {
      services.AddTooarkSecurities(configuration);
    }
    else
    {
      // O hash de senha tem padrão seguro e não exige seção: registra sempre, lendo a seção PasswordHash quando existe
      services.AddTooarkPasswordHash(configuration);
    }

    if (configuration is not null)
    {
      // Verifica se a seção de configuração de Observability existe
      if (configuration.GetSection(ObservabilityOptions.Section).Exists())
      {
        // Adiciona as injeções de dependência Observability
        services.AddTooarkObservability(configuration);
      }
    }

    // Retorna a coleção de serviços
    return services;
  }

  #endregion
}
