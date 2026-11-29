using Microsoft.Extensions.DependencyInjection;
using Tooark.AspNetCore.Injections;
using Tooark.AspNetCore.Tenancy;
using Tooark.Caching.Injections;
using Tooark.Caching.Interfaces;
using Tooark.Caching.Options;

namespace Tooark.Tests.Moq.Caching;

/// <summary>
/// Monta o contêiner com o cache em memória para os testes do cache e do mediator.
/// </summary>
internal static class CacheTestHost
{
  // Cria o provedor com o cache (tempo padrão de 60 s) e, quando pedido, o tenant do Tooark.AspNetCore
  public static ServiceProvider Create(
    Action<CacheOptions>? configure = null,
    bool tenant = false,
    Action<IServiceCollection>? services = null
  )
  {
    var collection = new ServiceCollection();

    if (tenant)
    {
      collection.AddTooarkTenant();
    }

    collection.AddTooarkCache(options =>
    {
      options.DefaultDurationSeconds = 60;
      configure?.Invoke(options);
    });

    services?.Invoke(collection);

    return collection.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
  }

  // Abre um escopo e devolve o cache dele, com o tenant informado quando há
  public static ICacheService Cache(this IServiceScope scope, Guid? tenantId = null)
  {
    if (tenantId is not null)
    {
      scope.ServiceProvider.GetRequiredService<TenantContext>().SetTenantId(tenantId);
    }

    return scope.ServiceProvider.GetRequiredService<ICacheService>();
  }
}
