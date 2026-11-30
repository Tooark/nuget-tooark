using Microsoft.Extensions.DependencyInjection;
using Tooark.AspNetCore.Tenancy;
using Tooark.Caching;
using Tooark.Caching.Enums;
using Tooark.Caching.Interfaces;
using Tooark.Entities.Interfaces;
using Tooark.Exceptions;
using Tooark.Tests.Moq.Caching;

namespace Tooark.Tests.Caching;

/// <summary>
/// Testes do isolamento por tenant do cache.
/// </summary>
public class CacheTenantTests
{
  private static readonly Guid TenantA = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
  private static readonly Guid TenantB = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002");

  // Tenant fixo registrado como singleton, como faz uma aplicação de tenant único por processo
  private sealed class TenantFixo(Guid? tenantId) : ITenantProvider
  {
    public Guid? TenantId { get; } = tenantId;
  }

  // Testa se dois tenants com a mesma chave têm entradas separadas: um nunca lê a do outro
  [Fact]
  public async Task GetOrSetAsync_ShouldKeepTenantsApart()
  {
    // Arrange
    using var provider = CacheTestHost.Create(tenant: true);
    using var escopoA = provider.CreateScope();
    using var escopoB = provider.CreateScope();
    var cacheA = escopoA.Cache(TenantA);
    var cacheB = escopoB.Cache(TenantB);

    // Act
    var valorA = await cacheA.GetOrSetAsync("configuracao", _ => Task.FromResult("A"), cancellationToken: TestContext.Current.CancellationToken);
    var valorB = await cacheB.GetOrSetAsync("configuracao", _ => Task.FromResult("B"), cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("A", valorA);
    Assert.Equal("B", valorB);
    Assert.Equal("A", (await cacheA.TryGetAsync<string>("configuracao", cancellationToken: TestContext.Current.CancellationToken)).Value);
  }

  // Testa se a remoção e a remoção por tag de um tenant não alcançam as entradas de outro
  [Fact]
  public async Task Remove_ShouldOnlyReachCurrentTenant()
  {
    // Arrange
    using var provider = CacheTestHost.Create(tenant: true);
    using var escopoA = provider.CreateScope();
    using var escopoB = provider.CreateScope();
    var cacheA = escopoA.Cache(TenantA);
    var cacheB = escopoB.Cache(TenantB);
    var opcoes = new CacheEntryOptions { Tags = ["produtos"] };
    await cacheA.SetAsync("produto:1", "A1", opcoes, TestContext.Current.CancellationToken);
    await cacheA.SetAsync("produto:2", "A2", opcoes, TestContext.Current.CancellationToken);
    await cacheB.SetAsync("produto:1", "B1", opcoes, TestContext.Current.CancellationToken);
    await cacheB.SetAsync("produto:2", "B2", opcoes, TestContext.Current.CancellationToken);

    // Act
    await cacheA.RemoveAsync("produto:1", cancellationToken: TestContext.Current.CancellationToken);
    await cacheA.RemoveByTagAsync("produtos", cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.True((await cacheA.TryGetAsync<string>("produto:2", cancellationToken: TestContext.Current.CancellationToken)).IsMiss);
    Assert.Equal("B1", (await cacheB.TryGetAsync<string>("produto:1", cancellationToken: TestContext.Current.CancellationToken)).Value);
    Assert.Equal("B2", (await cacheB.TryGetAsync<string>("produto:2", cancellationToken: TestContext.Current.CancellationToken)).Value);
  }

  // Testa se a entrada compartilhada vale para todos os tenants e também sem tenant
  [Fact]
  public async Task SharedScope_ShouldBeVisibleToEveryTenantAndWithoutTenant()
  {
    // Arrange
    using var provider = CacheTestHost.Create(tenant: true);
    using var escopoA = provider.CreateScope();
    using var escopoB = provider.CreateScope();
    using var semTenant = provider.CreateScope();
    var compartilhada = new CacheEntryOptions { Scope = ECacheScope.Shared };
    await escopoA.Cache(TenantA).SetAsync("pais:br", "Brasil", compartilhada, TestContext.Current.CancellationToken);

    // Act
    var lidoB = await escopoB.Cache(TenantB).TryGetAsync<string>("pais:br", ECacheScope.Shared, TestContext.Current.CancellationToken);
    var lidoSemTenant = await semTenant.Cache().TryGetAsync<string>("pais:br", ECacheScope.Shared, TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("Brasil", lidoB.Value);
    Assert.Equal("Brasil", lidoSemTenant.Value);
  }

  // Testa se, sem tenant corrente, a entrada do tenant não é lida nem gravada: o factory roda a cada chamada e nada
  // fica guardado, nem para quem também está sem tenant
  [Fact]
  public async Task TenantScope_ShouldBypassCache_WhenThereIsNoTenant()
  {
    // Arrange
    using var provider = CacheTestHost.Create(tenant: true);
    using var semTenant = provider.CreateScope();
    var cache = semTenant.Cache();
    var chamadas = 0;

    Task<string> Factory(CancellationToken _)
    {
      chamadas++;

      return Task.FromResult("dado");
    }

    // Act
    await cache.GetOrSetAsync("k", Factory, cancellationToken: TestContext.Current.CancellationToken);
    await cache.GetOrSetAsync("k", Factory, cancellationToken: TestContext.Current.CancellationToken);
    await cache.SetAsync("k", "outro", cancellationToken: TestContext.Current.CancellationToken);
    var negativo = await cache.GetOrSetAsync("n", _ => Task.FromResult(CacheResult<string>.NotFound), cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal(2, chamadas);
    Assert.True(negativo.IsNotFound);
    Assert.True((await cache.TryGetAsync<string>("k", cancellationToken: TestContext.Current.CancellationToken)).IsMiss);
    Assert.False(cache.IsScopeAvailable(ECacheScope.Tenant));
    Assert.True(cache.IsScopeAvailable(ECacheScope.Shared));
  }

  // Testa se, sem tenant corrente, o factory do cache negativo que devolve Miss ainda falha: a regra do resultado não
  // depende de o cache estar disponível
  [Fact]
  public async Task TenantScope_ShouldRejectMissWithoutTenant()
  {
    // Arrange
    using var provider = CacheTestHost.Create(tenant: true);
    using var semTenant = provider.CreateScope();
    var cache = semTenant.Cache();

    // Act
    var exception = await Assert.ThrowsAsync<InternalServerErrorException>(
      () => cache.GetOrSetAsync("k", _ => Task.FromResult(CacheResult<int>.Miss), cancellationToken: TestContext.Current.CancellationToken).AsTask());

    // Assert
    Assert.Equal("Cache.Factory.ResultInvalid", exception.Message);
  }

  // Testa se a remoção sem tenant corrente falha, em vez de deixar em silêncio o valor antigo no cache de um tenant
  [Fact]
  public async Task Remove_ShouldFail_WhenThereIsNoTenant()
  {
    // Arrange
    using var provider = CacheTestHost.Create(tenant: true);
    using var semTenant = provider.CreateScope();
    var cache = semTenant.Cache();

    // Act
    var remocao = await Assert.ThrowsAsync<InternalServerErrorException>(
      () => cache.RemoveAsync("k", cancellationToken: TestContext.Current.CancellationToken).AsTask());
    var porTag = await Assert.ThrowsAsync<InternalServerErrorException>(
      () => cache.RemoveByTagAsync("t", cancellationToken: TestContext.Current.CancellationToken).AsTask());

    // Assert: no escopo compartilhado, a remoção funciona sem tenant
    Assert.Equal("Cache.Tenant.NotResolved", remocao.Message);
    Assert.Equal("Cache.Tenant.NotResolved", porTag.Message);
    await cache.RemoveAsync("k", ECacheScope.Shared, TestContext.Current.CancellationToken);
  }

  // Testa se o tenant é lido a cada operação: o escopo que informa o tenant depois de resolver o serviço grava no
  // tenant certo (o middleware do Tooark.AspNetCore informa o tenant depois de os serviços já existirem)
  [Fact]
  public async Task TenantScope_ShouldReadTenantOnEachOperation()
  {
    // Arrange
    using var provider = CacheTestHost.Create(tenant: true);
    using var escopo = provider.CreateScope();
    var cache = escopo.Cache();
    var contexto = escopo.ServiceProvider.GetRequiredService<TenantContext>();

    // Act
    contexto.SetTenantId(TenantA);
    await cache.SetAsync("k", "A", cancellationToken: TestContext.Current.CancellationToken);
    contexto.SetTenantId(TenantB);
    var lidoComoB = await cache.TryGetAsync<string>("k", cancellationToken: TestContext.Current.CancellationToken);
    contexto.SetTenantId(TenantA);
    var lidoComoA = await cache.TryGetAsync<string>("k", cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.True(lidoComoB.IsMiss);
    Assert.Equal("A", lidoComoA.Value);
  }

  // Testa se o Guid.Empty conta como sem tenant, como no ITenantProvider
  [Fact]
  public async Task TenantScope_ShouldTreatEmptyGuidAsNoTenant()
  {
    // Arrange
    using var provider = CacheTestHost.Create(services: services => services.AddSingleton<ITenantProvider>(new TenantFixo(Guid.Empty)));
    using var escopo = provider.CreateScope();
    var cache = escopo.Cache();

    // Act
    await cache.SetAsync("k", "valor", cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.True((await cache.TryGetAsync<string>("k", cancellationToken: TestContext.Current.CancellationToken)).IsMiss);
    Assert.False(cache.IsScopeAvailable(ECacheScope.Tenant));
  }

  // Testa se o ITenantProvider registrado depois do cache também liga o isolamento: a detecção é na resolução
  [Fact]
  public async Task TenantScope_ShouldApply_WhenProviderIsRegisteredAfterCache()
  {
    // Arrange
    using var provider = CacheTestHost.Create(services: services => services.AddSingleton<ITenantProvider>(new TenantFixo(null)));
    using var escopo = provider.CreateScope();

    // Act
    var cache = escopo.Cache();

    // Assert
    Assert.False(cache.IsScopeAvailable(ECacheScope.Tenant));
    await Assert.ThrowsAsync<InternalServerErrorException>(() => cache.RemoveAsync("k", cancellationToken: TestContext.Current.CancellationToken).AsTask());
  }

  // Testa se, com Cache:TenantScope desligado, o escopo do tenant é compartilhado por todos e funciona sem tenant
  [Fact]
  public async Task TenantScope_ShouldBeShared_WhenOptionIsOff()
  {
    // Arrange
    using var provider = CacheTestHost.Create(options => options.TenantScope = false, tenant: true);
    using var escopoA = provider.CreateScope();
    using var escopoB = provider.CreateScope();
    await escopoA.Cache(TenantA).SetAsync("k", "A", cancellationToken: TestContext.Current.CancellationToken);

    // Act
    var lidoB = await escopoB.Cache(TenantB).TryGetAsync<string>("k", cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("A", lidoB.Value);
    Assert.True(escopoB.Cache().IsScopeAvailable(ECacheScope.Tenant));
  }

  // Testa se, sem ITenantProvider registrado, as duas formas de escopo são a mesma entrada
  [Fact]
  public async Task Scopes_ShouldBeTheSame_WithoutTenantProvider()
  {
    // Arrange
    using var provider = CacheTestHost.Create();
    using var escopo = provider.CreateScope();
    var cache = escopo.ServiceProvider.GetRequiredService<ICacheService>();
    await cache.SetAsync("k", "valor", cancellationToken: TestContext.Current.CancellationToken);

    // Act
    var compartilhado = await cache.TryGetAsync<string>("k", ECacheScope.Shared, TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("valor", compartilhado.Value);
  }
}
