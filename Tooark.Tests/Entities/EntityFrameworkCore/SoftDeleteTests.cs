using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Tooark.Entities;
using Tooark.Entities.EntityFrameworkCore.Extensions;
using Tooark.Entities.Interfaces;
using Tooark.Exceptions;

namespace Tooark.Tests.Entities.EntityFrameworkCore;

public class SoftDeleteTests : EntityFrameworkCoreTestBase
{
  // Testa se o Remove de uma SoftDeletableEntity vira atualização, pelos caminhos síncrono e assíncrono
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task Remove_ShouldSoftDelete_WhenEntityIsSoftDeletable(bool async)
  {
    // Arrange
    var user = new TestCurrentUser(UserId);
    var provider = BuildProvider(user);
    var category = new Category { Name = "Papelaria" };

    var seed = NewContext(provider);
    seed.Categories.Add(category);
    await SaveAsync(seed, async);

    // Act - outro usuário remove a categoria
    user.Id = OtherUserId;

    var context = NewContext(provider);
    context.Categories.Remove(await context.Categories.SingleAsync(Token));
    await SaveAsync(context, async);

    // Assert - a linha continua no banco, marcada como excluída por quem removeu
    var verification = NewContext(provider);
    var reloaded = await verification.Categories.IgnoreQueryFilters().SingleAsync(Token);

    Assert.True(reloaded.Deleted);
    Assert.Equal(UserId, reloaded.CreatedById);
    Assert.Equal(OtherUserId, reloaded.UpdatedById);
    Assert.True(reloaded.UpdatedAt > reloaded.CreatedAt);
    Assert.Equal("Papelaria", reloaded.Name);
    Assert.Empty(await verification.Categories.ToListAsync(Token));
  }

  // Testa se o Remove de uma AuditableEntity registra quem excluiu, quando, e incrementa a versão uma vez
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task Remove_ShouldSoftDeleteWithDeletionFields_WhenEntityIsAuditable(bool async)
  {
    // Arrange
    var user = new TestCurrentUser(UserId);
    var provider = BuildProvider(user);

    var seed = NewContext(provider);
    seed.Orders.Add(new Order { Number = "P-1" });
    await SaveAsync(seed, async);

    // Act
    user.Id = OtherUserId;

    var context = NewContext(provider);
    context.Orders.Remove(await context.Orders.SingleAsync(Token));
    await SaveAsync(context, async);

    // Assert
    var verification = NewContext(provider);
    var reloaded = await verification.Orders.IgnoreQueryFilters().SingleAsync(Token);

    Assert.True(reloaded.Deleted);
    Assert.Equal(OtherUserId, reloaded.DeletedById);
    Assert.NotNull(reloaded.DeletedAt);
    Assert.Equal(OtherUserId, reloaded.UpdatedById);
    Assert.Equal(2, reloaded.Version);
    Assert.Null(reloaded.RestoredById);
    Assert.Empty(await verification.Orders.ToListAsync(Token));
  }

  // Testa se a entidade sem exclusão lógica é apagada de verdade
  [Fact]
  public async Task Remove_ShouldDeleteRow_WhenEntityIsNotSoftDeletable()
  {
    // Arrange
    var provider = BuildProvider();

    var seed = NewContext(provider);
    seed.Documents.Add(new Document { Title = "Contrato" });
    seed.Notes.Add(new Note { Text = "Lembrete" });
    await seed.SaveChangesAsync(Token);

    // Act
    var context = NewContext(provider);
    context.Documents.Remove(await context.Documents.SingleAsync(Token));
    context.Notes.Remove(await context.Notes.SingleAsync(Token));
    await context.SaveChangesAsync(Token);

    // Assert
    var verification = NewContext(provider);

    Assert.Equal(0, await verification.Documents.IgnoreQueryFilters().CountAsync(Token));
    Assert.Equal(0, await verification.Notes.IgnoreQueryFilters().CountAsync(Token));
  }

  // Testa se remover de novo a entidade que já está excluída no banco apaga a linha
  [Fact]
  public async Task Remove_ShouldDeleteRow_WhenEntityIsAlreadySoftDeleted()
  {
    // Arrange
    var provider = BuildProvider();

    var seed = NewContext(provider);
    seed.Categories.Add(new Category { Name = "Papelaria" });
    seed.Orders.Add(new Order { Number = "P-1" });
    await seed.SaveChangesAsync(Token);

    var first = NewContext(provider);
    first.Categories.Remove(await first.Categories.SingleAsync(Token));
    first.Orders.Remove(await first.Orders.SingleAsync(Token));
    await first.SaveChangesAsync(Token);

    // Act - a segunda remoção parte da linha lida já como excluída
    var second = NewContext(provider);
    second.Categories.Remove(await second.Categories.IgnoreQueryFilters().SingleAsync(Token));
    second.Orders.Remove(await second.Orders.IgnoreQueryFilters().SingleAsync(Token));
    await second.SaveChangesAsync(Token);

    // Assert
    var verification = NewContext(provider);

    Assert.Equal(0, await verification.Categories.IgnoreQueryFilters().CountAsync(Token));
    Assert.Equal(0, await verification.Orders.IgnoreQueryFilters().CountAsync(Token));
  }

  // Testa se a entidade que o handler marcou com SetDeleted e depois removeu continua sendo exclusão lógica
  [Fact]
  public async Task Remove_ShouldSoftDeleteOnce_WhenHandlerAlreadyCalledSetDeleted()
  {
    // Arrange
    var provider = BuildProvider();

    var seed = NewContext(provider);
    seed.Orders.Add(new Order { Number = "P-1" });
    await seed.SaveChangesAsync(Token);

    // Act - a decisão de apagar a linha vem do valor gravado, não do valor em memória
    var context = NewContext(provider);
    var order = await context.Orders.SingleAsync(Token);
    order.SetDeleted(OtherUserId);
    context.Orders.Remove(order);
    await context.SaveChangesAsync(Token);

    // Assert - a linha fica, com o autor que o handler informou e um único incremento de versão
    var verification = NewContext(provider);
    var reloaded = await verification.Orders.IgnoreQueryFilters().SingleAsync(Token);

    Assert.True(reloaded.Deleted);
    Assert.Equal(OtherUserId, reloaded.DeletedById);
    Assert.Equal(2, reloaded.Version);
  }

  // Testa se a alteração feita antes do Remove é gravada junto com a exclusão lógica
  [Fact]
  public async Task Remove_ShouldKeepPendingChanges_WhenEntityWasModifiedBeforeRemove()
  {
    // Arrange
    var provider = BuildProvider();

    var seed = NewContext(provider);
    seed.Categories.Add(new Category { Name = "Papelaria" });
    await seed.SaveChangesAsync(Token);

    // Act
    var context = NewContext(provider);
    var category = await context.Categories.SingleAsync(Token);
    category.Name = "Escritório";
    context.Categories.Remove(category);
    await context.SaveChangesAsync(Token);

    // Assert
    var verification = NewContext(provider);
    var reloaded = await verification.Categories.IgnoreQueryFilters().SingleAsync(Token);

    Assert.True(reloaded.Deleted);
    Assert.Equal("Escritório", reloaded.Name);
  }

  // Testa se a exclusão lógica chega ao UPDATE mesmo com a detecção automática de alterações desligada
  [Fact]
  public async Task Remove_ShouldSoftDelete_WhenAutoDetectChangesIsDisabled()
  {
    // Arrange
    var provider = BuildProvider();

    var seed = NewContext(provider);
    seed.Orders.Add(new Order { Number = "P-1" });
    await seed.SaveChangesAsync(Token);

    // Act - sem a detecção automática, o SaveChanges não enxerga o que o SetDeleted alterou
    var context = NewContext(provider);
    context.ChangeTracker.AutoDetectChangesEnabled = false;
    context.Orders.Remove(await context.Orders.SingleAsync(Token));
    await context.SaveChangesAsync(Token);

    // Assert
    var reloaded = await NewContext(provider).Orders.IgnoreQueryFilters().SingleAsync(Token);

    Assert.True(reloaded.Deleted);
    Assert.Equal(UserId, reloaded.DeletedById);
    Assert.Equal(2, reloaded.Version);
  }

  // Testa se a exclusão lógica desligada apaga a linha
  [Fact]
  public async Task Remove_ShouldDeleteRow_WhenSoftDeleteIsDisabled()
  {
    // Arrange
    var provider = BuildProvider(options => options.SoftDelete = false);

    var seed = NewContext(provider);
    seed.Categories.Add(new Category { Name = "Papelaria" });
    seed.Orders.Add(new Order { Number = "P-1" });
    await seed.SaveChangesAsync(Token);

    // Act
    var context = NewContext(provider);
    context.Categories.Remove(await context.Categories.SingleAsync(Token));
    context.Orders.Remove(await context.Orders.SingleAsync(Token));
    await context.SaveChangesAsync(Token);

    // Assert
    var verification = NewContext(provider);

    Assert.Equal(0, await verification.Categories.IgnoreQueryFilters().CountAsync(Token));
    Assert.Equal(0, await verification.Orders.IgnoreQueryFilters().CountAsync(Token));
  }

  // Testa se a exclusão lógica registra o autor mesmo com o carimbo de auditoria desligado
  [Fact]
  public async Task Remove_ShouldSoftDeleteWithAuthor_WhenStampAuditIsDisabled()
  {
    // Arrange
    var provider = BuildProvider(options => options.StampAudit = false);

    var seed = NewContext(provider);
    seed.Categories.Add(new Category(UserId) { Name = "Papelaria" });
    await seed.SaveChangesAsync(Token);

    // Act
    var context = NewContext(provider);
    context.Categories.Remove(await context.Categories.SingleAsync(Token));
    await context.SaveChangesAsync(Token);

    // Assert
    var verification = NewContext(provider);
    var reloaded = await verification.Categories.IgnoreQueryFilters().SingleAsync(Token);

    Assert.True(reloaded.Deleted);
    Assert.Equal(UserId, reloaded.UpdatedById);
  }

  // Testa se a entidade da aplicação que implementa ISoftDeletable sem herdar das classes do Tooark é excluída
  // logicamente só com Deleted = true: sem autor, e por isso sem usuário atual
  [Fact]
  public async Task Remove_ShouldMarkDeletedWithoutAuthor_WhenApplicationEntityImplementsSoftDeletable()
  {
    // Arrange
    var user = new TestCurrentUser(UserId);
    var provider = BuildProvider(user);

    var seed = NewContext(provider);
    seed.Flags.Add(new Flag { Name = "beta" });
    await seed.SaveChangesAsync(Token);

    // Act
    user.Id = null;

    var context = NewContext(provider);
    context.Flags.Remove(await context.Flags.SingleAsync(Token));
    await context.SaveChangesAsync(Token);

    // Assert
    var verification = NewContext(provider);
    var reloaded = await verification.Flags.IgnoreQueryFilters().SingleAsync(Token);

    Assert.True(reloaded.Deleted);
    Assert.Equal("beta", reloaded.Name);
    Assert.Empty(await verification.Flags.ToListAsync(Token));
  }

  // Testa se o Remove() de uma entidade com exclusão lógica sem o Deleted mapeado, num contexto sem as convenções,
  // falha em vez de apagar a linha, e se a falha vem antes de qualquer conversão: a outra remoção da mesma gravação
  // continua marcada para remoção e nada chega ao banco
  [Theory]
  [InlineData("ExplicitInvoice")]
  [InlineData("NotMappedInvoice")]
  [InlineData("ComputedInvoice")]
  [InlineData("TimestampInvoice")]
  [InlineData("Category")]
  public async Task Remove_ShouldThrowAndChangeNothing_WhenDeletedIsNotMapped(string entity)
  {
    // Arrange
    var connection = OpenConnection();
    var provider = BuildInterceptorProvider();
    var seed = NewStandaloneContext<UnmappedSoftDeleteDbContext>(options => new UnmappedSoftDeleteDbContext(options), connection, provider);
    seed.AddRange(
      new ExplicitInvoice(),
      new NotMappedInvoice(),
      new ComputedInvoice(),
      new TimestampInvoice(),
      new Category { Name = "Papelaria" },
      new FieldInvoice { Number = "F-1" });
    await seed.SaveChangesAsync(Token);

    var context = NewStandaloneContext<UnmappedSoftDeleteDbContext>(options => new UnmappedSoftDeleteDbContext(options), connection, provider);
    var invoice = await context.FieldInvoices.SingleAsync(Token);
    context.FieldInvoices.Remove(invoice);
    context.Remove(await FindAsync(context, entity));

    // Act
    var exception = await Assert.ThrowsAsync<InternalServerErrorException>(() => context.SaveChangesAsync(Token));

    // Assert
    Assert.Contains($"Entities.SoftDelete.PropertyNotMapped;{entity}", exception.Message);
    Assert.Equal(EntityState.Deleted, context.Entry(invoice).State);

    var verification = NewStandaloneContext<UnmappedSoftDeleteDbContext>(options => new UnmappedSoftDeleteDbContext(options), connection, provider);

    Assert.Equal(1, await verification.ExplicitInvoices.CountAsync(Token));
    Assert.Equal(1, await verification.NotMappedInvoices.CountAsync(Token));
    Assert.Equal(1, await verification.ComputedInvoices.CountAsync(Token));
    Assert.Equal(1, await verification.TimestampInvoices.CountAsync(Token));
    Assert.Equal(1, await verification.Categories.CountAsync(Token));
    Assert.False(((ISoftDeletable)await verification.FieldInvoices.SingleAsync(Token)).Deleted);
  }

  // Testa se, com a exclusão lógica desligada, a entidade sem o Deleted mapeado é apagada de verdade, sem falha
  [Fact]
  public async Task Remove_ShouldDeleteForReal_WhenSoftDeleteIsOffAndDeletedIsNotMapped()
  {
    // Arrange
    var connection = OpenConnection();
    var provider = BuildInterceptorProvider(options => options.SoftDelete = false);
    var seed = NewStandaloneContext<UnmappedSoftDeleteDbContext>(options => new UnmappedSoftDeleteDbContext(options), connection, provider);
    seed.ExplicitInvoices.Add(new ExplicitInvoice());
    await seed.SaveChangesAsync(Token);

    // Act
    var context = NewStandaloneContext<UnmappedSoftDeleteDbContext>(options => new UnmappedSoftDeleteDbContext(options), connection, provider);
    context.ExplicitInvoices.Remove(await context.ExplicitInvoices.SingleAsync(Token));
    await context.SaveChangesAsync(Token);

    // Assert
    var verification = NewStandaloneContext<UnmappedSoftDeleteDbContext>(options => new UnmappedSoftDeleteDbContext(options), connection, provider);

    Assert.Equal(0, await verification.ExplicitInvoices.CountAsync(Token));
  }

  // Busca a única linha da entidade informada
  private static async Task<object> FindAsync(UnmappedSoftDeleteDbContext context, string entity) => entity switch
  {
    "ExplicitInvoice" => await context.ExplicitInvoices.SingleAsync(Token),
    "NotMappedInvoice" => await context.NotMappedInvoices.SingleAsync(Token),
    "ComputedInvoice" => await context.ComputedInvoices.SingleAsync(Token),
    "TimestampInvoice" => await context.TimestampInvoices.SingleAsync(Token),
    "Category" => await context.Categories.SingleAsync(Token),
    _ => throw new ArgumentOutOfRangeException(nameof(entity), entity, null)
  };

  // Testa se a exclusão lógica sem usuário falha e não altera a linha
  [Fact]
  public async Task Remove_ShouldThrow_WhenThereIsNoUser()
  {
    // Arrange
    var user = new TestCurrentUser(UserId);
    var provider = BuildProvider(user);

    var seed = NewContext(provider);
    seed.Categories.Add(new Category { Name = "Papelaria" });
    await seed.SaveChangesAsync(Token);

    // Act
    user.Id = null;

    var context = NewContext(provider);
    context.Categories.Remove(await context.Categories.SingleAsync(Token));

    var exception = await Assert.ThrowsAsync<InternalServerErrorException>(() => context.SaveChangesAsync(Token));

    // Assert - nada foi gravado, e a entrada continua marcada para remoção
    Assert.Contains("Entities.Audit.CurrentUserRequired", exception.Message);
    Assert.Equal(EntityState.Deleted, context.ChangeTracker.Entries<Category>().Single().State);

    var verification = NewContext(provider);

    Assert.False((await verification.Categories.SingleAsync(Token)).Deleted);
  }

  // Testa a cascata: dependentes com exclusão lógica são excluídos logicamente e os demais são apagados
  [Fact]
  public async Task Remove_ShouldSoftDeleteSoftDeletableDependentsAndDeleteTheOthers_WhenPrincipalIsRemoved()
  {
    // Arrange
    var provider = BuildProvider();

    var seed = NewContext(provider);
    seed.Orders.Add(new Order
    {
      Number = "P-1",
      Items = [new OrderItem { Name = "Caneta" }, new OrderItem { Name = "Caderno" }],
      Logs = [new OrderLog { Text = "Criado" }]
    });
    await seed.SaveChangesAsync(Token);

    // Act - com os dependentes carregados, o Entity Framework já os marcou para remoção no Remove do principal
    var context = NewContext(provider);
    var order = await context.Orders.Include(o => o.Items).Include(o => o.Logs).SingleAsync(Token);
    context.Orders.Remove(order);
    await context.SaveChangesAsync(Token);

    // Assert
    var verification = NewContext(provider);
    var items = await verification.OrderItems.IgnoreQueryFilters().ToListAsync(Token);

    Assert.True((await verification.Orders.IgnoreQueryFilters().SingleAsync(Token)).Deleted);
    Assert.Equal(2, items.Count);
    Assert.All(items, item => Assert.True(item.Deleted));
    Assert.All(items, item => Assert.Equal(order.Id, item.OrderId));
    Assert.Equal(0, await verification.OrderLogs.CountAsync(Token));
  }

  // Testa se os dependentes que não foram carregados continuam ativos: a cascata do banco não dispara
  [Fact]
  public async Task Remove_ShouldLeaveUnloadedDependentsUntouched_WhenPrincipalIsSoftDeleted()
  {
    // Arrange
    var provider = BuildProvider();

    var seed = NewContext(provider);
    seed.Orders.Add(new Order
    {
      Number = "P-1",
      Items = [new OrderItem { Name = "Caneta" }],
      Logs = [new OrderLog { Text = "Criado" }]
    });
    await seed.SaveChangesAsync(Token);

    // Act - sem Include, só o principal está rastreado
    var context = NewContext(provider);
    context.Orders.Remove(await context.Orders.SingleAsync(Token));
    await context.SaveChangesAsync(Token);

    // Assert
    var verification = NewContext(provider);

    Assert.True((await verification.Orders.IgnoreQueryFilters().SingleAsync(Token)).Deleted);
    Assert.False((await verification.OrderItems.IgnoreQueryFilters().SingleAsync(Token)).Deleted);
    Assert.Equal(1, await verification.OrderLogs.CountAsync(Token));
  }

  // Testa se o dependente opcional carregado perde a referência ao principal, que o Entity Framework anula no Remove
  [Fact]
  public async Task Remove_ShouldNullOptionalForeignKeyOfLoadedDependents_WhenPrincipalIsSoftDeleted()
  {
    // Arrange
    var provider = BuildProvider();

    var seed = NewContext(provider);
    seed.Orders.Add(new Order { Number = "P-1", Shipments = [new Shipment { Code = "E-1" }] });
    await seed.SaveChangesAsync(Token);

    // Act
    var context = NewContext(provider);
    context.Orders.Remove(await context.Orders.Include(o => o.Shipments).SingleAsync(Token));
    await context.SaveChangesAsync(Token);

    // Assert - a linha do principal continua no banco, mas o dependente foi desligado dele
    var verification = NewContext(provider);

    Assert.True((await verification.Orders.IgnoreQueryFilters().SingleAsync(Token)).Deleted);
    Assert.Null((await verification.Shipments.SingleAsync(Token)).OrderId);
  }

  // Testa se o dependente obrigatório com exclusão lógica é apagado junto com o principal apagado de verdade
  [Fact]
  public async Task Remove_ShouldReallyDeleteSoftDeletableDependents_WhenPrincipalIsReallyDeleted()
  {
    // Arrange
    var provider = BuildProvider();

    var seed = NewContext(provider);
    seed.Articles.Add(new Article { Title = "Novidades", Comments = [new Comment { Text = "Ótimo" }] });
    await seed.SaveChangesAsync(Token);

    // Act - o Entity Framework reaplica a cascata ao salvar, depois do interceptor
    var context = NewContext(provider);
    context.Articles.Remove(await context.Articles.Include(a => a.Comments).SingleAsync(Token));
    await context.SaveChangesAsync(Token);

    // Assert
    var verification = NewContext(provider);

    Assert.Equal(0, await verification.Articles.CountAsync(Token));
    Assert.Equal(0, await verification.Comments.IgnoreQueryFilters().CountAsync(Token));
  }

  // Testa o mesmo caso sem ON DELETE CASCADE no banco: quem apaga o dependente é o Entity Framework
  [Fact]
  public async Task Remove_ShouldReallyDeleteSoftDeletableDependents_WhenPrincipalIsReallyDeletedWithoutDatabaseCascade()
  {
    // Arrange
    var provider = BuildInterceptorProvider();
    var connection = OpenConnection();
    var seed = NewStandaloneContext<ClientCascadeDbContext>(options => new ClientCascadeDbContext(options), connection, provider);

    seed.Articles.Add(new Article { Title = "Novidades", Comments = [new Comment { Text = "Ótimo" }] });
    await seed.SaveChangesAsync(Token);

    // Act - se a linha ficasse só marcada como excluída, a chave estrangeira barraria a remoção do principal
    var context = NewStandaloneContext<ClientCascadeDbContext>(options => new ClientCascadeDbContext(options), connection, provider);
    context.Articles.Remove(await context.Articles.Include(a => a.Comments).SingleAsync(Token));
    await context.SaveChangesAsync(Token);

    // Assert
    var verification = NewStandaloneContext<ClientCascadeDbContext>(options => new ClientCascadeDbContext(options), connection, provider);

    Assert.Equal(0, await verification.Articles.CountAsync(Token));
    Assert.Equal(0, await verification.Comments.IgnoreQueryFilters().CountAsync(Token));
  }

  // Testa se remover de novo um principal já excluído apaga também os dependentes carregados
  [Fact]
  public async Task Remove_ShouldReallyDeleteLoadedDependents_WhenPrincipalIsAlreadySoftDeleted()
  {
    // Arrange
    var provider = BuildProvider();

    var seed = NewContext(provider);
    seed.Orders.Add(new Order { Number = "P-1", Items = [new OrderItem { Name = "Caneta" }] });
    await seed.SaveChangesAsync(Token);

    var first = NewContext(provider);
    first.Orders.Remove(await first.Orders.Include(o => o.Items).SingleAsync(Token));
    await first.SaveChangesAsync(Token);

    // Act
    var second = NewContext(provider);
    second.Orders.Remove(await second.Orders.IgnoreQueryFilters().Include(o => o.Items).SingleAsync(Token));
    await second.SaveChangesAsync(Token);

    // Assert
    var verification = NewContext(provider);

    Assert.Equal(0, await verification.Orders.IgnoreQueryFilters().CountAsync(Token));
    Assert.Equal(0, await verification.OrderItems.IgnoreQueryFilters().CountAsync(Token));
  }

  // Testa se o dependente que já estava excluído continua no banco quando o principal ativo é removido, com a cascata
  // imediata e adiada, e se a alteração feita nele antes da remoção é gravada
  [Theory]
  [InlineData(CascadeTiming.Immediate, false)]
  [InlineData(CascadeTiming.Immediate, true)]
  [InlineData(CascadeTiming.OnSaveChanges, true)]
  [InlineData(CascadeTiming.Never, true)]
  public async Task Remove_ShouldKeepAlreadyDeletedDependents_WhenPrincipalIsSoftDeleted(CascadeTiming timing, bool async)
  {
    // Arrange - o item excluído antes do pedido continua rastreado no mesmo contexto
    var provider = BuildProvider();

    var seed = NewContext(provider);
    seed.Orders.Add(new Order { Number = "P-1", Items = [new OrderItem { Name = "Caneta" }, new OrderItem { Name = "Caderno" }] });
    await seed.SaveChangesAsync(Token);

    var context = NewContext(provider);
    context.ChangeTracker.CascadeDeleteTiming = timing;
    var order = await context.Orders.Include(o => o.Items).SingleAsync(Token);
    var removed = order.Items.Single(item => item.Name == "Caneta");
    context.OrderItems.Remove(removed);
    await SaveAsync(context, async);

    // Act
    removed.Name = "Caneta azul";
    context.Orders.Remove(order);
    await SaveAsync(context, async);

    // Assert
    var verification = NewContext(provider);
    var items = await verification.OrderItems.IgnoreQueryFilters().OrderBy(item => item.Name).ToListAsync(Token);

    Assert.True((await verification.Orders.IgnoreQueryFilters().SingleAsync(Token)).Deleted);
    Assert.Equal(["Caderno", "Caneta azul"], items.Select(item => item.Name));
    Assert.All(items, item => Assert.True(item.Deleted));
  }

  // Testa a pasta já excluída de uma estante ativa que é removida: a pasta fica, com a parte dela, e a cascata do banco
  // não leva as folhas ativas que ninguém carregou
  [Fact]
  public async Task Remove_ShouldNotReachUnloadedDependents_WhenAlreadyDeletedDependentIsDraggedByPrincipal()
  {
    // Arrange
    var (connection, provider) = await SeedShelfAsync();

    // Act
    var context = NewShelfContext(connection, provider);
    context.Shelves.Remove((await context.Binders.IgnoreQueryFilters().Include(binder => binder.Shelf).SingleAsync(Token)).Shelf);
    await context.SaveChangesAsync(Token);

    // Assert
    var verification = NewShelfContext(connection, provider);
    var binder = await verification.Binders.IgnoreQueryFilters().SingleAsync(Token);

    Assert.True((await verification.Shelves.IgnoreQueryFilters().SingleAsync(Token)).Deleted);
    Assert.True(binder.Deleted);
    Assert.Equal("Azul", binder.Cover?.Color);
    Assert.Equal(["Ativa"], await verification.Sheets.Select(sheet => sheet.Name).ToListAsync(Token));
    Assert.Equal(2, await verification.Sheets.IgnoreQueryFilters().CountAsync(Token));
  }

  // Testa a mesma remoção com os três níveis carregados: o que já estava excluído fica como estava, a folha ativa é
  // excluída logicamente, e nada é apagado
  [Fact]
  public async Task Remove_ShouldKeepTheWholeBranch_WhenAlreadyDeletedDependentIsDraggedWithItsDependents()
  {
    // Arrange
    var (connection, provider) = await SeedShelfAsync();

    // Act
    var context = NewShelfContext(connection, provider);
    var binder = await context.Binders.IgnoreQueryFilters().Include(b => b.Shelf).Include(b => b.Sheets).SingleAsync(Token);
    context.Shelves.Remove(binder.Shelf);
    await context.SaveChangesAsync(Token);

    // Assert
    var verification = NewShelfContext(connection, provider);
    var sheets = await verification.Sheets.IgnoreQueryFilters().ToListAsync(Token);

    Assert.True((await verification.Shelves.IgnoreQueryFilters().SingleAsync(Token)).Deleted);
    Assert.True((await verification.Binders.IgnoreQueryFilters().SingleAsync(Token)).Deleted);
    Assert.Equal(2, sheets.Count);
    Assert.All(sheets, sheet => Assert.True(sheet.Deleted));
  }

  // Testa se o dependente que já estava excluído continua no banco quando sai da coleção do principal, e se o contexto
  // que o perdeu de vista ainda grava. A detecção antecipada é a de quem lê o ChangeTracker antes de salvar: com a
  // remoção imediata do órfão, ela o marca como um Remove(), e por isso só o momento adiado entra aqui
  [Theory]
  [InlineData(CascadeTiming.Immediate, false)]
  [InlineData(CascadeTiming.OnSaveChanges, false)]
  [InlineData(CascadeTiming.OnSaveChanges, true)]
  public async Task Remove_ShouldKeepAlreadyDeletedDependent_WhenItLeavesTheCollection(CascadeTiming timing, bool detectBefore)
  {
    // Arrange - depois da exclusão lógica, o item continua na coleção em memória
    var provider = BuildProvider();

    var seed = NewContext(provider);
    seed.Orders.Add(new Order { Number = "P-1", Items = [new OrderItem { Name = "Caneta" }, new OrderItem { Name = "Caderno" }] });
    await seed.SaveChangesAsync(Token);

    var context = NewContext(provider);
    context.ChangeTracker.DeleteOrphansTiming = timing;
    var order = await context.Orders.Include(o => o.Items).SingleAsync(Token);
    var removed = order.Items.Single(item => item.Name == "Caneta");
    context.OrderItems.Remove(removed);
    await context.SaveChangesAsync(Token);

    // Act
    order.Items.Remove(removed);

    if (detectBefore)
    {
      context.ChangeTracker.DetectChanges();
    }

    await context.SaveChangesAsync(Token);

    order.Number = "P-2";
    await context.SaveChangesAsync(Token);

    // Assert
    var verification = NewContext(provider);
    var items = await verification.OrderItems.IgnoreQueryFilters().ToListAsync(Token);

    Assert.Equal("P-2", (await verification.Orders.SingleAsync(Token)).Number);
    Assert.Equal(2, items.Count);
    Assert.True(items.Single(item => item.Name == "Caneta").Deleted);
    Assert.False(items.Single(item => item.Name == "Caderno").Deleted);
  }

  // Testa o mesmo desligamento pela navegação do dependente, numa relação em que o principal não tem a coleção
  [Fact]
  public async Task Remove_ShouldKeepAlreadyDeletedDependent_WhenItsReferenceIsCleared()
  {
    // Arrange
    var (connection, provider) = await SeedShelfAsync();

    // Act
    var context = NewShelfContext(connection, provider);
    (await context.Binders.IgnoreQueryFilters().Include(binder => binder.Shelf).SingleAsync(Token)).Shelf = null!;
    await context.SaveChangesAsync(Token);

    // Assert
    var verification = NewShelfContext(connection, provider);

    Assert.True((await verification.Binders.IgnoreQueryFilters().SingleAsync(Token)).Deleted);
    Assert.False((await verification.Shelves.SingleAsync(Token)).Deleted);
  }

  // Testa se o expurgo pedido pela aplicação continua apagando a linha com o principal ativo carregado, tanto pela
  // coleção quanto pela navegação de volta
  [Fact]
  public async Task Remove_ShouldReallyDeleteAlreadyDeletedDependent_WhenPrincipalIsLoadedAndStays()
  {
    // Arrange
    var provider = BuildProvider();

    var seed = NewContext(provider);
    seed.Orders.Add(new Order { Number = "P-1", Items = [new OrderItem { Name = "Caneta" }, new OrderItem { Name = "Caderno" }] });
    await seed.SaveChangesAsync(Token);

    var removal = NewContext(provider);
    removal.OrderItems.Remove(await removal.OrderItems.SingleAsync(item => item.Name == "Caneta", Token));
    await removal.SaveChangesAsync(Token);

    var (connection, shelfProvider) = await SeedShelfAsync();

    // Act
    var context = NewContext(provider);
    var order = await context.Orders.IgnoreQueryFilters().Include(o => o.Items).SingleAsync(Token);
    context.OrderItems.Remove(order.Items.Single(item => item.Name == "Caneta"));
    await context.SaveChangesAsync(Token);

    var shelfContext = NewShelfContext(connection, shelfProvider);
    shelfContext.Binders.Remove(await shelfContext.Binders.IgnoreQueryFilters().Include(binder => binder.Shelf).SingleAsync(Token));
    await shelfContext.SaveChangesAsync(Token);

    // Assert
    var verification = NewContext(provider);

    Assert.Equal("Caderno", (await verification.OrderItems.IgnoreQueryFilters().SingleAsync(Token)).Name);
    Assert.False((await verification.Orders.SingleAsync(Token)).Deleted);
    Assert.Equal(0, await NewShelfContext(connection, shelfProvider).Binders.IgnoreQueryFilters().CountAsync(Token));
  }

  // Testa se o expurgo pedido antes de o principal ser lido continua apagando a linha: o Entity Framework não liga ao
  // principal o dependente que já estava marcado para remoção, e ele fica fora da coleção sem ter saído dela
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task Remove_ShouldReallyDeleteAlreadyDeletedDependent_WhenPrincipalIsLoadedAfterwards(bool include)
  {
    // Arrange
    var provider = BuildProvider();

    var seed = NewContext(provider);
    seed.Orders.Add(new Order { Number = "P-1", Items = [new OrderItem { Name = "Caneta" }, new OrderItem { Name = "Caderno" }] });
    await seed.SaveChangesAsync(Token);

    var removal = NewContext(provider);
    removal.OrderItems.Remove(await removal.OrderItems.SingleAsync(item => item.Name == "Caneta", Token));
    await removal.SaveChangesAsync(Token);

    // Act
    var context = NewContext(provider);
    context.OrderItems.Remove(await context.OrderItems.IgnoreQueryFilters().SingleAsync(item => item.Name == "Caneta", Token));
    _ = await (include ? context.Orders.Include(o => o.Items) : context.Orders.AsQueryable()).SingleAsync(Token);
    await context.SaveChangesAsync(Token);

    // Assert
    var verification = NewContext(provider);

    Assert.Equal("Caderno", (await verification.OrderItems.IgnoreQueryFilters().SingleAsync(Token)).Name);
    Assert.False((await verification.Orders.SingleAsync(Token)).Deleted);
  }

  // Testa se o dependente que saiu da coleção ainda pode ser expurgado pelo Remove() dele, na mesma gravação ou depois
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task Remove_ShouldReallyDeleteAlreadyDeletedDependent_WhenItHasLeftTheCollection(bool saveBetween)
  {
    // Arrange
    var provider = BuildProvider();

    var seed = NewContext(provider);
    seed.Orders.Add(new Order { Number = "P-1", Items = [new OrderItem { Name = "Caneta" }, new OrderItem { Name = "Caderno" }] });
    await seed.SaveChangesAsync(Token);

    var context = NewContext(provider);
    var order = await context.Orders.Include(o => o.Items).SingleAsync(Token);
    var removed = order.Items.Single(item => item.Name == "Caneta");
    context.OrderItems.Remove(removed);
    await context.SaveChangesAsync(Token);

    // Act
    order.Items.Remove(removed);

    if (saveBetween)
    {
      await context.SaveChangesAsync(Token);
    }

    context.OrderItems.Remove(removed);
    await context.SaveChangesAsync(Token);

    // Assert
    var verification = NewContext(provider);

    Assert.Equal("Caderno", (await verification.OrderItems.IgnoreQueryFilters().SingleAsync(Token)).Name);
  }

  // Grava uma estante ativa com uma pasta já excluída, que tem uma folha ativa e uma já excluída
  private async Task<(SqliteConnection Connection, IServiceProvider Provider)> SeedShelfAsync()
  {
    var connection = OpenConnection();
    var provider = BuildInterceptorProvider();

    var seed = NewShelfContext(connection, provider);
    var removed = new Sheet { Name = "Excluída" };
    var binder = new Binder { Shelf = new Shelf(), Cover = new Cover { Color = "Azul" }, Sheets = [new Sheet { Name = "Ativa" }, removed] };
    seed.Binders.Add(binder);
    await seed.SaveChangesAsync(Token);

    // A folha é removida antes: com a pasta, a cascata levaria as duas
    seed.Sheets.Remove(removed);
    await seed.SaveChangesAsync(Token);

    var removal = NewShelfContext(connection, provider);
    removal.Binders.Remove(await removal.Binders.SingleAsync(Token));
    await removal.SaveChangesAsync(Token);

    return (connection, provider);
  }

  // Abre um contexto da estante no banco informado
  private ShelfDbContext NewShelfContext(SqliteConnection connection, IServiceProvider provider) =>
    NewStandaloneContext<ShelfDbContext>(options => new ShelfDbContext(options), connection, provider);

  // Testa se a cascata adiada para o SaveChanges também vira exclusão lógica nos dependentes
  [Theory]
  [InlineData(CascadeTiming.OnSaveChanges)]
  [InlineData(CascadeTiming.Never)]
  public async Task Remove_ShouldSoftDeleteDependents_WhenCascadeTimingIsDeferred(CascadeTiming timing)
  {
    // Arrange
    var provider = BuildProvider();

    var seed = NewContext(provider);
    seed.Orders.Add(new Order
    {
      Number = "P-1",
      Items = [new OrderItem { Name = "Caneta" }],
      Logs = [new OrderLog { Text = "Criado" }]
    });
    await seed.SaveChangesAsync(Token);

    // Act - o Remove não marca os dependentes: a cascata só acontece ao salvar
    var context = NewContext(provider);
    context.ChangeTracker.CascadeDeleteTiming = timing;
    context.Orders.Remove(await context.Orders.Include(o => o.Items).Include(o => o.Logs).SingleAsync(Token));
    await context.SaveChangesAsync(Token);

    // Assert
    var verification = NewContext(provider);

    Assert.True((await verification.Orders.IgnoreQueryFilters().SingleAsync(Token)).Deleted);
    Assert.True((await verification.OrderItems.IgnoreQueryFilters().SingleAsync(Token)).Deleted);
    Assert.Equal(0, await verification.OrderLogs.CountAsync(Token));
  }

  // Testa se o dependente obrigatório tirado da coleção do principal é excluído logicamente, sem perder o vínculo
  [Fact]
  public async Task Remove_ShouldSoftDeleteOrphan_WhenDependentIsRemovedFromCollection()
  {
    // Arrange
    var provider = BuildProvider();

    var seed = NewContext(provider);
    seed.Orders.Add(new Order { Number = "P-1", Items = [new OrderItem { Name = "Caneta" }, new OrderItem { Name = "Caderno" }] });
    await seed.SaveChangesAsync(Token);

    // Act - o Entity Framework marca o órfão de uma relação obrigatória para remoção
    var context = NewContext(provider);
    var order = await context.Orders.Include(o => o.Items).SingleAsync(Token);
    order.Items.Remove(order.Items.Single(item => item.Name == "Caneta"));
    await context.SaveChangesAsync(Token);

    // Assert
    var verification = NewContext(provider);
    var items = await verification.OrderItems.IgnoreQueryFilters().ToListAsync(Token);
    var removed = items.Single(item => item.Name == "Caneta");

    Assert.Equal(2, items.Count);
    Assert.True(removed.Deleted);
    Assert.Equal(order.Id, removed.OrderId);
    Assert.False(items.Single(item => item.Name == "Caderno").Deleted);
    Assert.False((await verification.Orders.SingleAsync(Token)).Deleted);
  }

  // Testa se as partes (owned types) do principal sobrevivem à exclusão lógica
  [Fact]
  public async Task Remove_ShouldKeepOwnedTypes_WhenOwnerIsSoftDeleted()
  {
    // Arrange
    var provider = BuildProvider();

    var seed = NewContext(provider);
    seed.Orders.Add(new Order
    {
      Number = "P-1",
      Address = new Address { Street = "Rua A", City = "Recife" },
      Phones = [new Phone { Number = "1111" }, new Phone { Number = "2222" }]
    });
    await seed.SaveChangesAsync(Token);

    // Act - o Remove do dono marca as partes para remoção junto com ele
    var context = NewContext(provider);
    context.Orders.Remove(await context.Orders.SingleAsync(Token));
    await context.SaveChangesAsync(Token);

    // Assert
    var verification = NewContext(provider);
    var reloaded = await verification.Orders.IgnoreQueryFilters().SingleAsync(Token);

    Assert.True(reloaded.Deleted);
    Assert.NotNull(reloaded.Address);
    Assert.Equal("Rua A", reloaded.Address.Street);
    Assert.Equal("Recife", reloaded.Address.City);
    Assert.Equal(["1111", "2222"], reloaded.Phones.Select(phone => phone.Number).Order());
  }

  // Testa se a restauração com SetRestored é gravada como uma atualização comum
  [Fact]
  public async Task SetRestored_ShouldBeSavedAsRegularUpdate_WhenEntityWasSoftDeleted()
  {
    // Arrange
    var provider = BuildProvider();

    var seed = NewContext(provider);
    seed.Categories.Add(new Category { Name = "Papelaria" });
    seed.Orders.Add(new Order { Number = "P-1" });
    await seed.SaveChangesAsync(Token);

    var removal = NewContext(provider);
    removal.Categories.Remove(await removal.Categories.SingleAsync(Token));
    removal.Orders.Remove(await removal.Orders.SingleAsync(Token));
    await removal.SaveChangesAsync(Token);

    // Act - a linha excluída só é lida sem os filtros
    var context = NewContext(provider);
    (await context.Categories.IgnoreQueryFilters().SingleAsync(Token)).SetRestored(OtherUserId);
    (await context.Orders.IgnoreQueryFilters().SingleAsync(Token)).SetRestored(OtherUserId);
    await context.SaveChangesAsync(Token);

    // Assert - o SetRestored já carimbou a entidade, então o interceptor não incrementa a versão de novo
    var verification = NewContext(provider);
    var category = await verification.Categories.SingleAsync(Token);
    var order = await verification.Orders.SingleAsync(Token);

    Assert.False(category.Deleted);
    Assert.Equal(OtherUserId, category.UpdatedById);
    Assert.False(order.Deleted);
    Assert.Equal(OtherUserId, order.RestoredById);
    Assert.NotNull(order.RestoredAt);
    Assert.Equal(OtherUserId, order.UpdatedById);
    Assert.Equal(3, order.Version);
  }
}

// Contexto em que a cascata do principal apagado de verdade é feita só pelo Entity Framework, sem ON DELETE CASCADE
public class ClientCascadeDbContext(DbContextOptions<ClientCascadeDbContext> options) : DbContext(options)
{
  public DbSet<Article> Articles => Set<Article>();

  public DbSet<Comment> Comments => Set<Comment>();

  protected override void OnModelCreating(ModelBuilder modelBuilder)
  {
    modelBuilder.Entity<Article>()
      .HasMany(article => article.Comments)
      .WithOne()
      .HasForeignKey(comment => comment.ArticleId)
      .OnDelete(DeleteBehavior.ClientCascade);

    modelBuilder.ApplyTooarkConventions();
  }
}

// Principal de três níveis, sem a coleção dos dependentes
public class Shelf : AuditableEntity;

// Nível do meio, com a navegação de volta e uma parte em tabela própria
public class Binder : SoftDeletableEntity
{
  public Guid ShelfId { get; set; }

  public Shelf Shelf { get; set; } = null!;

  public Cover? Cover { get; set; }

  public List<Sheet> Sheets { get; set; } = [];
}

// Parte do nível do meio
public class Cover
{
  public string Color { get; set; } = string.Empty;
}

// Último nível, que a cascata do banco alcança quando o do meio é apagado
public class Sheet : SoftDeletableEntity
{
  public Guid BinderId { get; set; }

  public string Name { get; set; } = string.Empty;
}

// Contexto com três níveis em cascata, todos com exclusão lógica
public class ShelfDbContext(DbContextOptions<ShelfDbContext> options) : DbContext(options)
{
  public DbSet<Shelf> Shelves => Set<Shelf>();

  public DbSet<Binder> Binders => Set<Binder>();

  public DbSet<Sheet> Sheets => Set<Sheet>();

  protected override void OnModelCreating(ModelBuilder modelBuilder)
  {
    modelBuilder.Entity<Binder>(binder =>
    {
      binder.HasOne(b => b.Shelf).WithMany().HasForeignKey(b => b.ShelfId);
      binder.HasMany(b => b.Sheets).WithOne().HasForeignKey(sheet => sheet.BinderId);
      binder.OwnsOne(b => b.Cover, cover => cover.ToTable("Covers"));
    });

    modelBuilder.ApplyTooarkConventions();
  }
}
