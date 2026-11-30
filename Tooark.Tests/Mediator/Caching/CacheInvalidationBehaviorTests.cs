using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tooark.Caching.Enums;
using Tooark.Exceptions;
using Tooark.Mediator.Caching;
using Tooark.Mediator.EntityFrameworkCore.Enums;

namespace Tooark.Tests.Mediator.Caching;

/// <summary>
/// Testes da invalidação do cache pelos comandos: uma vez, depois do commit do comando mais externo, nunca num rollback.
/// </summary>
public class CacheInvalidationBehaviorTests
{
  private static readonly Guid Tenant = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");

  // Lê o nome do produto direto do banco
  private static async Task<string> NomeNoBancoAsync(MediatorCachingHost host, Guid id)
  {
    using var scope = host.Provider.CreateScope();
    var context = scope.ServiceProvider.GetRequiredService<MediatorCachingDbContext>();

    return (await context.Products.SingleAsync(product => product.Id == id, TestContext.Current.CancellationToken)).Name;
  }

  // Testa se o comando remove a chave depois de gravar: a consulta seguinte volta ao banco e lê o nome novo
  [Theory]
  [InlineData(EUnitOfWorkStrategy.SaveChanges, "saved")]
  [InlineData(EUnitOfWorkStrategy.Transaction, "commit")]
  public async Task Command_ShouldRemoveKeyAfterCommit(EUnitOfWorkStrategy strategy, string commit)
  {
    // Arrange
    using var host = new MediatorCachingHost(strategy);
    var id = await host.SeedAsync("Caneta");
    await host.SendAsync(new GetProductName(id));

    // Act
    await host.SendAsync(new RenameProduct(id, "Caneta azul"));
    var lido = await host.SendAsync(new GetProductName(id));

    // Assert: a remoção vem depois do commit do comando, e não antes
    var eventos = host.Log.Events.ToList();
    var handler = eventos.IndexOf("handler:RenameProduct");
    var confirmacao = eventos.FindIndex(handler + 1, evento => evento == commit);
    var remocao = eventos.IndexOf($"remove:produto:{id}");

    Assert.Equal("Caneta azul", lido);
    Assert.Equal(2, host.Log.Count("handler:GetProductName"));
    Assert.True(handler >= 0 && confirmacao > handler && remocao > confirmacao, string.Join(" | ", eventos));
  }

  // Testa se o comando que falha não remove nada: o rollback não mudou o dado, e a resposta guardada continua certa
  [Theory]
  [InlineData(EUnitOfWorkStrategy.SaveChanges)]
  [InlineData(EUnitOfWorkStrategy.Transaction)]
  public async Task Command_ShouldNotRemove_WhenItFails(EUnitOfWorkStrategy strategy)
  {
    // Arrange
    using var host = new MediatorCachingHost(strategy);
    var id = await host.SeedAsync("Caneta");
    await host.SendAsync(new GetProductName(id));

    // Act
    await Assert.ThrowsAsync<InvalidOperationException>(() => host.SendAsync(new RenameProduct(id, "Caneta azul", Fail: true)));
    var lido = await host.SendAsync(new GetProductName(id));

    // Assert
    Assert.Equal("Caneta", lido);
    Assert.Equal("Caneta", await NomeNoBancoAsync(host, id));
    Assert.DoesNotContain(host.Log.Events, evento => evento.StartsWith("remove:", StringComparison.Ordinal));
  }

  // Testa se os comandos aninhados somam as chaves ao externo e a remoção acontece uma vez, depois do commit do
  // externo; a chave repetida pelos dois comandos internos é removida uma vez só
  [Theory]
  [InlineData(EUnitOfWorkStrategy.SaveChanges, "saved")]
  [InlineData(EUnitOfWorkStrategy.Transaction, "commit")]
  public async Task NestedCommands_ShouldRemoveOnceAfterOutermostCommit(EUnitOfWorkStrategy strategy, string commit)
  {
    // Arrange
    using var host = new MediatorCachingHost(strategy);
    var id = await host.SeedAsync("Caneta");
    await host.SendAsync(new GetProductName(id));

    // Act
    await host.SendAsync(new RenameTwice(id, "Caneta azul"));

    // Assert: nenhuma remoção antes do commit, que vem depois do último handler
    var eventos = host.Log.Events.ToList();
    var ultimoHandler = eventos.LastIndexOf("handler:RenameProduct");
    var confirmacao = eventos.FindIndex(ultimoHandler + 1, evento => evento == commit);
    var primeiraRemocao = eventos.FindIndex(evento => evento.StartsWith("remove:", StringComparison.Ordinal) || evento.StartsWith("tag:", StringComparison.Ordinal));

    Assert.Equal(1, host.Log.Count($"remove:produto:{id}"));
    Assert.Equal(1, host.Log.Count("tag:produtos"));
    Assert.Equal(2, host.Log.Count("handler:RenameProduct"));
    Assert.True(confirmacao > ultimoHandler && primeiraRemocao > confirmacao, string.Join(" | ", eventos));
    Assert.Equal("Caneta azul", await host.SendAsync(new GetProductName(id)));
  }

  // Testa se o comando externo que falha depois dos aninhados descarta as remoções deles: nada foi confirmado
  [Theory]
  [InlineData(EUnitOfWorkStrategy.SaveChanges)]
  [InlineData(EUnitOfWorkStrategy.Transaction)]
  public async Task NestedCommands_ShouldNotRemove_WhenOutermostFails(EUnitOfWorkStrategy strategy)
  {
    // Arrange
    using var host = new MediatorCachingHost(strategy);
    var id = await host.SeedAsync("Caneta");
    await host.SendAsync(new GetProductName(id));

    // Act
    await Assert.ThrowsAsync<InvalidOperationException>(() => host.SendAsync(new RenameTwice(id, "Caneta azul", FailAfter: true)));

    // Assert
    Assert.DoesNotContain(host.Log.Events, evento => evento.StartsWith("remove:", StringComparison.Ordinal) || evento.StartsWith("tag:", StringComparison.Ordinal));
    Assert.Equal("Caneta", await host.SendAsync(new GetProductName(id)));
    Assert.Equal("Caneta", await NomeNoBancoAsync(host, id));
  }

  // Testa se a falha de um comando aninhado que o externo captura não descarta as chaves dele: o externo termina bem, a
  // unidade de trabalho grava o que o aninhado alterou, e a chave precisa sair do cache depois do commit
  [Theory]
  [InlineData(EUnitOfWorkStrategy.SaveChanges)]
  [InlineData(EUnitOfWorkStrategy.Transaction)]
  public async Task CaughtNestedFailure_ShouldStillRemoveItsKeys(EUnitOfWorkStrategy strategy)
  {
    // Arrange
    using var host = new MediatorCachingHost(strategy);
    var id = await host.SeedAsync("Caneta");
    await host.SendAsync(new GetProductName(id));

    // Act
    await host.SendAsync(new RenameCatchingFailure(id, "Caneta azul"));
    var lido = await host.SendAsync(new GetProductName(id));

    // Assert
    Assert.Equal("Caneta azul", await NomeNoBancoAsync(host, id));
    Assert.Equal(1, host.Log.Count($"remove:produto:{id}"));
    Assert.Equal("Caneta azul", lido);
  }

  // Testa se a consulta despachada dentro de um comando lê o banco e não guarda nada: ela enxerga a alteração ainda
  // não confirmada, que um rollback desfaria
  [Fact]
  public async Task QueryInsideCommand_ShouldBypassCache()
  {
    // Arrange
    using var host = new MediatorCachingHost();
    var id = await host.SeedAsync("Caneta");

    // Act
    await Assert.ThrowsAsync<InvalidOperationException>(() => host.SendAsync(new RenameTwice(id, "Caneta azul", FailAfter: true)));
    var depois = await host.SendAsync(new GetProductName(id));

    // Assert: dentro do comando a consulta viu o nome não confirmado; fora dele, o nome do banco, sem nada guardado
    Assert.Contains("lido:Caneta azul", host.Log.Events);
    Assert.Equal("Caneta", depois);
    Assert.Equal(2, host.Log.Count("handler:GetProductName"));
  }

  // Testa se o comando que cria remove a chave e a tag pedidas: a contagem e as consultas com a tag voltam ao banco
  [Fact]
  public async Task Command_ShouldRemoveKeysAndTags()
  {
    // Arrange
    using var host = new MediatorCachingHost();
    var id = await host.SeedAsync("Caneta");
    await host.SendAsync(new CountCachedProducts());
    await host.SendAsync(new GetProductName(id));

    // Act
    await host.SendAsync(new CreateCachedProduct("Lápis"));
    var total = await host.SendAsync(new CountCachedProducts());
    await host.SendAsync(new GetProductName(id));

    // Assert
    Assert.Equal(2, total);
    Assert.Equal(2, host.Log.Count("handler:CountCachedProducts"));
    Assert.Equal(2, host.Log.Count("handler:GetProductName"));
  }

  // Testa se, com isolamento por tenant e sem tenant corrente, o comando falha antes do handler: depois do commit, a
  // falha deixaria o valor antigo no cache e o dado já gravado
  [Fact]
  public async Task Command_ShouldFailBeforeHandler_WhenTenantIsMissing()
  {
    // Arrange
    using var host = new MediatorCachingHost(tenant: true);
    var id = await host.SeedAsync("Caneta");

    // Act
    var exception = await Assert.ThrowsAsync<InternalServerErrorException>(() => host.SendAsync(new RenameProduct(id, "Caneta azul")));

    // Assert
    Assert.Equal("Cache.Tenant.NotResolved", exception.Message);
    Assert.Equal(0, host.Log.Count("handler:RenameProduct"));
    Assert.Equal("Caneta", await NomeNoBancoAsync(host, id));
  }

  // Testa se, com o tenant informado, o comando remove a chave do tenant
  [Fact]
  public async Task Command_ShouldRemoveTenantKey_WhenTenantIsSet()
  {
    // Arrange
    using var host = new MediatorCachingHost(tenant: true);
    var id = await host.SeedAsync("Caneta");
    await host.SendAsync(new GetProductName(id), Tenant);

    // Act
    await host.SendAsync(new RenameProduct(id, "Caneta azul"), Tenant);
    var lido = await host.SendAsync(new GetProductName(id), Tenant);

    // Assert
    Assert.Equal("Caneta azul", lido);
  }

  // Testa se uma chave em branco falha antes do handler
  [Fact]
  public async Task Command_ShouldRejectBlankKeyBeforeHandler()
  {
    // Arrange
    using var host = new MediatorCachingHost();

    // Act
    var exception = await Assert.ThrowsAsync<InternalServerErrorException>(() => host.SendAsync(new BlankKeyCommand()));

    // Assert
    Assert.Equal("Cache.KeyRequired", exception.Message);
    Assert.Equal(0, host.Log.Count("handler:BlankKeyCommand"));
  }

  // Testa se uma tag em branco falha antes do handler
  [Fact]
  public async Task Command_ShouldRejectBlankTagBeforeHandler()
  {
    // Arrange
    using var host = new MediatorCachingHost();

    // Act
    var exception = await Assert.ThrowsAsync<InternalServerErrorException>(() => host.SendAsync(new BlankTagCommand()));

    // Assert
    Assert.Equal("Cache.TagRequired", exception.Message);
    Assert.Equal(0, host.Log.Count("handler:BlankTagCommand"));
  }

  // Testa o controle do escopo: o comando mais externo começa sem nada pendente, mesmo depois de um que falhou, e a
  // remoção repetida (de uma nova tentativa da transação, por exemplo) é guardada uma vez só
  [Fact]
  public void Scope_ShouldDedupeAndStartClean()
  {
    // Arrange
    var scope = new CacheCommandScope();

    // Act
    Assert.True(scope.Enter());
    scope.Add(new PendingRemoval("a", false, ECacheScope.Tenant));
    Assert.False(scope.Enter());
    scope.Add(new PendingRemoval("a", false, ECacheScope.Tenant));
    scope.Add(new PendingRemoval("a", true, ECacheScope.Tenant));
    scope.Add(new PendingRemoval("a", false, ECacheScope.Shared));
    scope.Exit();
    var pendentes = scope.Drain();
    scope.Exit();

    scope.Add(new PendingRemoval("resto", false, ECacheScope.Tenant));
    Assert.True(scope.Enter());
    var novo = scope.Drain();
    scope.Exit();

    // Assert
    Assert.Equal(3, pendentes.Length);
    Assert.Empty(novo);
    Assert.False(scope.InCommand);
  }
}
