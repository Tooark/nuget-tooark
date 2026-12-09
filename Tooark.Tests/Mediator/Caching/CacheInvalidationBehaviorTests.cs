using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tooark.Caching.Enums;
using Tooark.Exceptions;
using Tooark.Mediator.Caching;
using Tooark.Mediator.Caching.Internal;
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

  // Testa o controle do escopo: o comando aninhado soma ao mais externo, a remoção repetida (de uma nova tentativa da
  // transação, por exemplo) é guardada uma vez só, e o comando seguinte começa sem nada pendente, mesmo depois de um
  // que falhou
  [Fact]
  public void Scope_ShouldDedupeAndStartClean()
  {
    // Arrange
    var scope = new CacheCommandScope();

    // Act
    var externo = scope.Enter(out var primeiro);
    externo.Add(new PendingRemoval("a", false, ECacheScope.Tenant));
    var aninhado = scope.Enter(out var segundo);
    aninhado.Add(new PendingRemoval("a", false, ECacheScope.Tenant));
    aninhado.Add(new PendingRemoval("a", true, ECacheScope.Tenant));
    aninhado.Add(new PendingRemoval("a", false, ECacheScope.Shared));
    var dentro = scope.InCommand;
    var pendentes = externo.Drain();
    scope.Exit(externo);

    // O que chega depois de o comando terminar não fica para o seguinte
    externo.Add(new PendingRemoval("resto", false, ECacheScope.Tenant));
    var falho = scope.Enter(out var terceiro);
    falho.Add(new PendingRemoval("descartada", false, ECacheScope.Tenant));
    scope.Exit(falho);
    var novo = scope.Enter(out var quarto);
    var vazio = novo.Drain();
    scope.Exit(novo);

    // Assert
    Assert.True(primeiro);
    Assert.False(segundo);
    Assert.Same(externo, aninhado);
    Assert.True(dentro);
    Assert.Equal(3, pendentes.Length);
    Assert.True(terceiro);
    Assert.True(quarto);
    Assert.NotSame(externo, novo);
    Assert.Empty(vazio);
    Assert.Empty(falho.Drain());
    Assert.False(scope.InCommand);
  }

  // Testa se o comando em andamento vale para a cadeia de chamadas dele, e não para quem corre ao lado no mesmo escopo
  [Fact]
  public async Task Scope_ShouldFollowTheCallChain()
  {
    // Arrange
    var scope = new CacheCommandScope();
    var portao = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    async Task<(bool Externo, bool Dentro)> ComandoAsync()
    {
      var pendentes = scope.Enter(out var externo);

      await portao.Task;

      var dentro = scope.InCommand;
      scope.Exit(pendentes);

      return (externo, dentro);
    }

    // Act: dois comandos lado a lado, e a leitura de quem está fora dos dois
    var primeiro = ComandoAsync();
    var segundo = ComandoAsync();
    var fora = scope.InCommand;
    portao.SetResult();
    var resultados = await Task.WhenAll(primeiro, segundo);

    // Assert: cada um é o mais externo da própria cadeia
    Assert.False(fora);
    Assert.All(resultados, resultado => Assert.Equal((true, true), resultado));
    Assert.False(scope.InCommand);
  }

  // Testa se os comandos aninhados em paralelo somam ao mais externo sem perder nem repetir remoções
  [Fact]
  public async Task Frame_ShouldKeepEveryRemoval_WhenNestedCommandsAddInParallel()
  {
    // Arrange
    var pendentes = new CacheCommandFrame();

    // Act
    await Task.WhenAll(Enumerable.Range(0, 8).Select(tarefa => Task.Run(() =>
    {
      for (var indice = 0; indice < 500; indice++)
      {
        pendentes.Add(new PendingRemoval($"chave:{indice}", false, ECacheScope.Tenant));
        pendentes.Add(new PendingRemoval($"propria:{tarefa}:{indice}", false, ECacheScope.Tenant));
      }
    }, TestContext.Current.CancellationToken)));

    // Assert
    Assert.Equal(500 + (8 * 500), pendentes.Drain().Length);
    Assert.False(pendentes.IsOpen);
  }
}
