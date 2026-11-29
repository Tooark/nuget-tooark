using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tooark.Entities.EntityFrameworkCore.Extensions;
using Tooark.Entities.EntityFrameworkCore.Injections;
using Tooark.Entities.EntityFrameworkCore.Interfaces;
using Tooark.Entities.EntityFrameworkCore.Options;
using Tooark.Entities.Interfaces;

namespace Tooark.Tests.Entities.EntityFrameworkCore;

// Base dos testes de tenant: o contexto lê o tenant de um provedor com escopo, trocado por "requisição"
public abstract class TenantTestBase : EntityFrameworkCoreTestBase
{
  protected static readonly Guid TenantA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
  protected static readonly Guid TenantB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

  // Filtros que o código administrativo desliga para enxergar todos os tenants
  protected static readonly string[] TenantFilter = [ModelBuilderExtensions.TenantFilterName];

  // Filtro que o código desliga para enxergar os excluídos do próprio tenant
  protected static readonly string[] SoftDeleteFilter = [ModelBuilderExtensions.SoftDeleteFilterName];

  // Monta o container com o contexto de tenant, o interceptor e o tenant com escopo
  protected ServiceProvider BuildTenantProvider(Action<EntityAuditOptions>? configure = null)
  {
    var services = new ServiceCollection();

    services.AddSingleton<ICurrentUser>(new TestCurrentUser(UserId));
    services.AddScoped<ITenantProvider>(_ => new TestTenantProvider(null));
    services.AddTooarkEntityFrameworkCore(configure);
    services.AddDbContext<TenantDbContext>((sp, options) => options.UseSqlite(Connection).AddTooarkInterceptors(sp));

    var provider = Track(services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }));

    NewTenantContext(provider, null).Database.EnsureCreated();

    return provider;
  }

  // Abre um contexto novo, em um escopo próprio, com o tenant informado
  protected TenantDbContext NewTenantContext(IServiceProvider provider, Guid? tenantId) =>
    NewTenantContext(provider, tenantId, out _);

  // Abre um contexto novo e devolve também o tenant do escopo, para os testes que o trocam
  protected TenantDbContext NewTenantContext(IServiceProvider provider, Guid? tenantId, out TestTenantProvider tenant)
  {
    var scope = Track(provider.CreateScope());

    tenant = (TestTenantProvider)scope.ServiceProvider.GetRequiredService<ITenantProvider>();
    tenant.TenantId = tenantId;

    return scope.ServiceProvider.GetRequiredService<TenantDbContext>();
  }

  // Grava um projeto e um chamado em cada tenant, pelo caminho normal: o interceptor carimba o tenant
  protected async Task SeedTwoTenantsAsync(IServiceProvider provider)
  {
    foreach (var (tenant, name) in new[] { (TenantA, "A"), (TenantB, "B") })
    {
      var context = NewTenantContext(provider, tenant);

      context.Projects.Add(new Project { Name = name });
      context.Tickets.Add(new Ticket { Title = name });
      await context.SaveChangesAsync(Token);
    }
  }

  // Abre, fora do container, um contexto com outro modelo em um banco à parte, sem criar as tabelas
  protected TContext NewModelOnlyContext<TContext>(Func<DbContextOptions<TContext>, TContext> factory) where TContext : DbContext =>
    Track(factory(new DbContextOptionsBuilder<TContext>().UseSqlite(OpenConnection()).Options));
}
