using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Tooark.AspNetCore.Tenancy;
using Tooark.Entities.Interfaces;

namespace Tooark.AspNetCore.Injections;

/// <summary>
/// Classe de extensão para adicionar as integrações do ASP.NET Core ao container de injeção de dependência.
/// </summary>
public static partial class TooarkDependencyInjection
{
  /// <summary>
  /// Adiciona a resolução do tenant a partir do usuário autenticado, com o <see cref="GuidTenantResolver"/>.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Registra as <see cref="TooarkTenantOptions"/>, o <see cref="TenantContext"/> com escopo, o
  /// <see cref="ITenantProvider"/> como essa mesma instância e o <see cref="ITenantResolver"/> padrão, que aceita a
  /// claim quando ela já é um GUID. O tenant só é resolvido com o <c>UseTooarkTenant()</c> no pipeline.
  /// </para>
  /// <para>
  /// As opções são conferidas no início da aplicação (<c>ValidateOnStart</c>), com as opções finais: a ação e
  /// qualquer <c>services.Configure&lt;TooarkTenantOptions&gt;</c> ou <c>PostConfigure</c> da aplicação. Um tipo de
  /// claim em branco impede o host de subir. Cada chamada soma a sua ação às opções, na ordem do registro. Os
  /// serviços entram só quando a aplicação ainda não registrou os dela: um <see cref="ITenantProvider"/> registrado
  /// antes prevalece, e o tenant resolvido fica só no <see cref="TenantContext"/>. A configuração de cada tenant
  /// (plano, limites, chaves) continua na aplicação.
  /// </para>
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configure">Ação opcional para configurar as opções.</param>
  /// <returns>A coleção de serviços com a resolução do tenant adicionada.</returns>
  /// <exception cref="ArgumentNullException">Quando a coleção de serviços é nula.</exception>
  public static IServiceCollection AddTooarkTenant(this IServiceCollection services, Action<TooarkTenantOptions>? configure = null)
  {
    ArgumentNullException.ThrowIfNull(services);

    var builder = services.AddOptions<TooarkTenantOptions>();

    if (configure is not null)
    {
      builder.Configure(configure);
    }

    // Confere as opções finais no início da aplicação, e não na primeira requisição: um Configure à parte também
    // chega ao middleware e é conferido
    OptionsOnStart.Validate<TooarkTenantOptions>(services, options => options.Validate());

    // Uma instância por escopo: o middleware grava nela, e o ITenantProvider, que o DbContext e o interceptor leem,
    // é a mesma instância, e não uma segunda registrada à parte
    services.TryAddScoped<TenantContext>();
    services.TryAddScoped<ITenantProvider>(provider => provider.GetRequiredService<TenantContext>());
    services.TryAddScoped<ITenantResolver, GuidTenantResolver>();

    return services;
  }

  /// <summary>
  /// Adiciona a resolução do tenant a partir do usuário autenticado, com o resolvedor da aplicação.
  /// </summary>
  /// <remarks>
  /// Faz o mesmo que <see cref="AddTooarkTenant(IServiceCollection, Action{TooarkTenantOptions}?)"/>, com o
  /// resolvedor informado registrado com escopo no lugar do <see cref="GuidTenantResolver"/>, quando a aplicação ainda
  /// não registrou um. Use quando o identificador externo do tenant não é o interno, como a organização
  /// <c>org_abc123</c> do Auth0.
  /// </remarks>
  /// <typeparam name="TResolver">O tipo que mapeia o identificador externo para o interno.</typeparam>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configure">Ação opcional para configurar as opções.</param>
  /// <returns>A coleção de serviços com a resolução do tenant adicionada.</returns>
  /// <exception cref="ArgumentNullException">Quando a coleção de serviços é nula.</exception>
  public static IServiceCollection AddTooarkTenant<TResolver>(this IServiceCollection services, Action<TooarkTenantOptions>? configure = null)
    where TResolver : class, ITenantResolver
  {
    ArgumentNullException.ThrowIfNull(services);

    // O registro da própria aplicação prevalece, como o usuário atual no Tooark.Entities.EntityFrameworkCore
    services.TryAddScoped<ITenantResolver, TResolver>();

    return services.AddTooarkTenant(configure);
  }
}
