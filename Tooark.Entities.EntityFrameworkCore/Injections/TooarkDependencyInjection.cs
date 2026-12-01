using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Tooark.Entities.EntityFrameworkCore.Interceptors;
using Tooark.Entities.EntityFrameworkCore.Interfaces;
using Tooark.Entities.EntityFrameworkCore.Options;
using Tooark.Entities.Interfaces;

namespace Tooark.Entities.EntityFrameworkCore.Injections;

/// <summary>
/// Classe para adicionar a integração das entidades com o Entity Framework Core ao container de injeção de
/// dependência.
/// </summary>
public static partial class TooarkDependencyInjection
{
  /// <summary>
  /// Adiciona as opções da auditoria e o interceptor das entidades.
  /// </summary>
  /// <remarks>
  /// Este método não registra o <see cref="ICurrentUser"/>: sem ele, o autor das gravações é o
  /// <see cref="EntityAuditOptions.SystemUserId"/>, que é a configuração de um worker. Também não registra o
  /// <see cref="ITenantProvider"/>: sem ele, e num contexto que não implementa <see cref="ITenantDbContext"/>, não há
  /// tenant corrente. O interceptor só passa a atuar no contexto que o recebe com <c>AddTooarkInterceptors</c>.
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configure">Ação opcional para configurar as opções.</param>
  /// <returns>A coleção de serviços com a integração adicionada.</returns>
  /// <exception cref="ArgumentNullException">Quando a coleção de serviços é nula.</exception>
  public static IServiceCollection AddTooarkEntityFrameworkCore(this IServiceCollection services, Action<EntityAuditOptions>? configure = null)
  {
    ArgumentNullException.ThrowIfNull(services);

    var builder = services.AddOptions<EntityAuditOptions>();

    if (configure is not null)
    {
      builder.Configure(configure);
    }

    // Transitório para nascer no provedor que o pede: o escopo da requisição no AddDbContext e o provedor
    // raiz no AddDbContextPool. É desse provedor que o interceptor resolve o usuário a cada gravação.
    services.TryAddTransient<TooarkEntityInterceptor>();

    return services;
  }

  /// <summary>
  /// Adiciona as opções da auditoria, o interceptor das entidades e o usuário atual.
  /// </summary>
  /// <remarks>
  /// O usuário atual é registrado com escopo, e só quando a aplicação ainda não registrou o dela. Com
  /// <c>AddDbContextPool</c> as opções do contexto nascem no provedor raiz, onde um serviço com escopo não
  /// pode ser resolvido: registre o usuário atual como singleton antes de chamar este método.
  /// </remarks>
  /// <typeparam name="TCurrentUser">O tipo que informa o usuário atual.</typeparam>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configure">Ação opcional para configurar as opções.</param>
  /// <returns>A coleção de serviços com a integração adicionada.</returns>
  /// <exception cref="ArgumentNullException">Quando a coleção de serviços é nula.</exception>
  public static IServiceCollection AddTooarkEntityFrameworkCore<TCurrentUser>(
    this IServiceCollection services,
    Action<EntityAuditOptions>? configure = null
  )
    where TCurrentUser : class, ICurrentUser
  {
    ArgumentNullException.ThrowIfNull(services);

    // O registro da própria aplicação prevalece, qualquer que seja o tempo de vida que ela escolheu
    services.TryAddScoped<ICurrentUser, TCurrentUser>();

    return services.AddTooarkEntityFrameworkCore(configure);
  }

  /// <summary>
  /// Adiciona as opções da auditoria, o interceptor das entidades, o usuário atual e o tenant corrente.
  /// </summary>
  /// <remarks>
  /// <para>
  /// O usuário atual e o tenant são registrados com escopo, cada um só quando a aplicação ainda não registrou o dela.
  /// O contexto recebe o <see cref="ITenantProvider"/> no construtor e o repassa em
  /// <see cref="ITenantDbContext.CurrentTenantId"/>, de onde o filtro de consulta e o interceptor leem o tenant.
  /// </para>
  /// <para>
  /// Numa API com o <c>Tooark.AspNetCore</c>, o <c>AddTooarkTenant</c> já registra o tenant resolvido por requisição,
  /// e basta o <see cref="AddTooarkEntityFrameworkCore{TCurrentUser}"/>. Um contexto em pool só recebe as opções no
  /// construtor: uma fábrica com escopo, da aplicação, entrega o <see cref="ITenantProvider"/> ao contexto a cada
  /// empréstimo, e o interceptor lê o tenant do contexto. Este pacote não traz essa fábrica.
  /// </para>
  /// </remarks>
  /// <typeparam name="TCurrentUser">O tipo que informa o usuário atual.</typeparam>
  /// <typeparam name="TTenantProvider">O tipo que informa o tenant corrente.</typeparam>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configure">Ação opcional para configurar as opções.</param>
  /// <returns>A coleção de serviços com a integração adicionada.</returns>
  /// <exception cref="ArgumentNullException">Quando a coleção de serviços é nula.</exception>
  public static IServiceCollection AddTooarkEntityFrameworkCore<TCurrentUser, TTenantProvider>(
    this IServiceCollection services,
    Action<EntityAuditOptions>? configure = null
  )
    where TCurrentUser : class, ICurrentUser
    where TTenantProvider : class, ITenantProvider
  {
    ArgumentNullException.ThrowIfNull(services);

    // Como o usuário atual, o tenant registrado pela aplicação prevalece
    services.TryAddScoped<ITenantProvider, TTenantProvider>();

    return services.AddTooarkEntityFrameworkCore<TCurrentUser>(configure);
  }
}
