using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Tooark.Caching;
using Tooark.Caching.Internal;
using Tooark.Tests.Moq.Caching;
using ZiggyCreatures.Caching.Fusion.Serialization;
using ZiggyCreatures.Caching.Fusion.Serialization.SystemTextJson;

namespace Tooark.Tests.Caching;

/// <summary>
/// Testes do nível distribuído pela ponte do contêiner, com um <see cref="MemoryDistributedCache"/> no lugar do servidor
/// e o serializador JSON real: duas "instâncias" da aplicação compartilham o mesmo nível distribuído.
/// </summary>
public class CacheSharedLevelTests
{
  // Registro com tipos variados, para conferir a ida e a volta pelo JSON
  public sealed record Pedido(Guid Id, string Cliente, decimal Total, DateTimeOffset Criado, IReadOnlyList<string> Itens);

  private static readonly Guid TenantA = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
  private static readonly Guid TenantB = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002");

  // Cria uma instância da aplicação ligada ao nível distribuído compartilhado, como faz o Tooark.Caching.Distributed
  private static ServiceProvider Instancia(IDistributedCache compartilhado, bool tenant = false) =>
    CacheTestHost.Create(
      tenant: tenant,
      services: services =>
      {
        services.AddKeyedSingleton(CacheEngine.Name, compartilhado);
        services.AddKeyedSingleton<IFusionCacheSerializer>(CacheEngine.Name, new FusionCacheSystemTextJsonSerializer());
      });

  // Nível distribuído em memória, compartilhado pelas instâncias do teste
  private static MemoryDistributedCache Compartilhado() => new(Options.Create(new MemoryDistributedCacheOptions()));

  // Testa se o valor gravado por uma instância é lido pela outra, depois de ir e voltar pelo JSON
  [Fact]
  public async Task Value_ShouldRoundTripThroughSharedLevel()
  {
    // Arrange
    var compartilhado = Compartilhado();
    using var instancia1 = Instancia(compartilhado);
    using var instancia2 = Instancia(compartilhado);
    using var escopo1 = instancia1.CreateScope();
    using var escopo2 = instancia2.CreateScope();
    var pedido = new Pedido(Guid.NewGuid(), "Ana", 123.45m, DateTimeOffset.UtcNow, ["caneta", "lápis"]);

    // Act
    await escopo1.Cache().SetAsync("pedido:1", pedido, cancellationToken: TestContext.Current.CancellationToken);
    var lido = await escopo2.Cache().TryGetAsync<Pedido>("pedido:1", cancellationToken: TestContext.Current.CancellationToken);

    // Assert: outra instância, então outro objeto, com os mesmos dados
    Assert.True(lido.HasValue);
    Assert.NotSame(pedido, lido.Value);
    Assert.Equal(pedido.Id, lido.Value!.Id);
    Assert.Equal(pedido.Total, lido.Value.Total);
    Assert.Equal(pedido.Criado, lido.Value.Criado);
    Assert.Equal(pedido.Itens, lido.Value.Itens);
  }

  // Testa se a ausência guardada por uma instância chega à outra, que não consulta a origem
  [Fact]
  public async Task NotFound_ShouldRoundTripThroughSharedLevel()
  {
    // Arrange
    var compartilhado = Compartilhado();
    using var instancia1 = Instancia(compartilhado);
    using var instancia2 = Instancia(compartilhado);
    using var escopo1 = instancia1.CreateScope();
    using var escopo2 = instancia2.CreateScope();
    var chamadas = 0;

    // Act
    await escopo1.Cache().GetOrSetAsync("pedido:404", _ => Task.FromResult(CacheResult<Pedido>.NotFound), cancellationToken: TestContext.Current.CancellationToken);
    var resultado = await escopo2.Cache().GetOrSetAsync(
      "pedido:404",
      _ =>
      {
        chamadas++;

        return Task.FromResult(CacheResult<Pedido>.NotFound);
      },
      cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal(0, chamadas);
    Assert.True(resultado.IsNotFound);
  }

  // Testa se a remoção por tag feita numa instância vale para a entrada lida do nível distribuído por outra
  [Fact]
  public async Task RemoveByTag_ShouldApplyToSharedLevel()
  {
    // Arrange
    var compartilhado = Compartilhado();
    using var instancia1 = Instancia(compartilhado);
    using var instancia2 = Instancia(compartilhado);
    using var instancia3 = Instancia(compartilhado);
    using var escopo1 = instancia1.CreateScope();
    using var escopo2 = instancia2.CreateScope();
    using var escopo3 = instancia3.CreateScope();
    await escopo1.Cache().SetAsync("produto:1", "Caneta", new CacheEntryOptions { Tags = ["produtos"] }, TestContext.Current.CancellationToken);

    // Act
    await escopo2.Cache().RemoveByTagAsync("produtos", cancellationToken: TestContext.Current.CancellationToken);
    var lido = await escopo3.Cache().TryGetAsync<string>("produto:1", cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.True(lido.IsMiss);
  }

  // Testa se a remoção feita numa instância apaga a entrada do nível distribuído para as demais
  [Fact]
  public async Task Remove_ShouldApplyToSharedLevel()
  {
    // Arrange
    var compartilhado = Compartilhado();
    using var instancia1 = Instancia(compartilhado);
    using var instancia2 = Instancia(compartilhado);
    using var escopo1 = instancia1.CreateScope();
    using var escopo2 = instancia2.CreateScope();
    await escopo1.Cache().SetAsync("produto:1", "Caneta", cancellationToken: TestContext.Current.CancellationToken);

    // Act
    await escopo1.Cache().RemoveAsync("produto:1", cancellationToken: TestContext.Current.CancellationToken);
    var lido = await escopo2.Cache().TryGetAsync<string>("produto:1", cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.True(lido.IsMiss);
  }

  // Testa se o isolamento por tenant vale no nível distribuído: o tenant B de outra instância não lê a entrada do A
  [Fact]
  public async Task TenantScope_ShouldHoldAcrossInstances()
  {
    // Arrange
    var compartilhado = Compartilhado();
    using var instancia1 = Instancia(compartilhado, tenant: true);
    using var instancia2 = Instancia(compartilhado, tenant: true);
    using var escopo1 = instancia1.CreateScope();
    using var escopo2 = instancia2.CreateScope();
    using var escopo3 = instancia2.CreateScope();
    await escopo1.Cache(TenantA).SetAsync("configuracao", "A", cancellationToken: TestContext.Current.CancellationToken);

    // Act
    var lidoPorB = await escopo2.Cache(TenantB).TryGetAsync<string>("configuracao", cancellationToken: TestContext.Current.CancellationToken);
    var lidoPorA = await escopo3.Cache(TenantA).TryGetAsync<string>("configuracao", cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.True(lidoPorB.IsMiss);
    Assert.Equal("A", lidoPorA.Value);
  }
}
