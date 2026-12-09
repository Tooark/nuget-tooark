using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Tooark.Entities.EntityFrameworkCore.Extensions;
using Tooark.Entities.Interfaces;
using Tooark.Exceptions;

namespace Tooark.Tests.Entities.EntityFrameworkCore;

public class TenantFilterTests : TenantTestBase
{
  // Nomes dos filtros declarados na entidade, em ordem
  private static string?[] FilterKeys(IReadOnlyEntityType entityType) =>
    [.. entityType.GetDeclaredQueryFilters().Select(filter => filter.Key).Order()];

  // Tabela do chamado e coluna da propriedade, lidas do modelo, para o SQL escrito à mão seguir os nomes das convenções
  private static (string Table, string Column) TicketColumn(DbContext context, string property)
  {
    var entityType = context.Model.FindEntityType(typeof(Ticket))!;
    var table = StoreObjectIdentifier.Table(entityType.GetTableName()!, entityType.GetSchema());

    return (table.Name, entityType.FindProperty(property)!.GetColumnName(table)!);
  }

  #region Leitura por consulta

  // Testa o mecanismo do filtro: o modelo é montado por uma instância, e cada instância consulta com o próprio tenant
  [Fact]
  public async Task Filter_ShouldReadTenantOfEachContextInstance()
  {
    // Arrange - a primeira instância do contexto, sem tenant, já montou o modelo no BuildTenantProvider
    var provider = BuildTenantProvider();
    await SeedTwoTenantsAsync(provider);

    // Act
    var projectsOfA = await NewTenantContext(provider, TenantA).Projects.ToListAsync(Token);
    var projectsOfB = await NewTenantContext(provider, TenantB).Projects.ToListAsync(Token);
    var ticketsOfB = await NewTenantContext(provider, TenantB).Tickets.ToListAsync(Token);

    // Assert
    Assert.Equal("A", Assert.Single(projectsOfA).Name);
    Assert.Equal(TenantA, projectsOfA[0].TenantId);
    Assert.Equal("B", Assert.Single(projectsOfB).Name);
    Assert.Equal("B", Assert.Single(ticketsOfB).Title);
  }

  // Testa se a mesma instância, com a mesma consulta já compilada, passa a ver outro tenant quando o tenant muda
  [Fact]
  public async Task Filter_ShouldReadTenantAgain_WhenTenantChangesInTheSameInstance()
  {
    // Arrange
    var provider = BuildTenantProvider();
    await SeedTwoTenantsAsync(provider);

    var context = NewTenantContext(provider, TenantA, out var tenant);

    // Act
    var first = await context.Projects.AsNoTracking().Select(project => project.Name).ToListAsync(Token);

    tenant.TenantId = TenantB;
    var second = await context.Projects.AsNoTracking().Select(project => project.Name).ToListAsync(Token);

    tenant.TenantId = null;
    var third = await context.Projects.AsNoTracking().Select(project => project.Name).ToListAsync(Token);

    // Assert
    Assert.Equal(["A"], first);
    Assert.Equal(["B"], second);
    Assert.Empty(third);
  }

  // Testa se o SQL leva o tenant como parâmetro, e não como valor fixo na consulta compilada
  [Fact]
  public void Filter_ShouldSendTenantAsParameter()
  {
    // Arrange
    var provider = BuildTenantProvider();
    var context = NewTenantContext(provider, TenantA);

    // Act - o ToQueryString declara os parâmetros antes do SELECT, com os valores
    var sql = context.Projects.ToQueryString();
    var query = sql[sql.IndexOf("SELECT", StringComparison.Ordinal)..];

    // Assert
    Assert.Contains("\"p\".\"TenantId\" = @", query);
    Assert.DoesNotContain("AAAAAAAA", query, StringComparison.OrdinalIgnoreCase);
    Assert.Contains("NOT (\"p\".\"deleted\")", query);
  }

  #endregion

  #region Sem tenant

  // Testa a regra de falha fechada: sem tenant, as entidades com tenant não aparecem, e as demais continuam aparecendo
  [Fact]
  public async Task Filter_ShouldReturnNothing_WhenThereIsNoTenant()
  {
    // Arrange
    var provider = BuildTenantProvider();
    await SeedTwoTenantsAsync(provider);

    var seed = NewTenantContext(provider, null);
    seed.Categories.Add(new Category { Name = "Geral" });
    await seed.SaveChangesAsync(Token);

    // Act
    var context = NewTenantContext(provider, null);
    var projects = await context.Projects.ToListAsync(Token);
    var tickets = await context.Tickets.ToListAsync(Token);
    var categories = await context.Categories.ToListAsync(Token);

    // Assert
    Assert.Empty(projects);
    Assert.Empty(tickets);
    Assert.Equal("Geral", Assert.Single(categories).Name);
  }

  // Testa se o tenant vazio conta como ausente, inclusive para as linhas gravadas sem tenant por fora do interceptor
  [Fact]
  public async Task Filter_ShouldReturnNothing_WhenTenantIsEmpty()
  {
    // Arrange - o ExecuteUpdate não passa pelo interceptor e deixa uma linha sem tenant
    var provider = BuildTenantProvider();
    await SeedTwoTenantsAsync(provider);

    await NewTenantContext(provider, null).Tickets
      .IgnoreQueryFilters(TenantFilter)
      .Where(ticket => ticket.Title == "B")
      .ExecuteUpdateAsync(setters => setters.SetProperty(ticket => ticket.TenantId, Guid.Empty), Token);

    // Act
    var withEmptyTenant = await NewTenantContext(provider, Guid.Empty).Tickets.ToListAsync(Token);
    var all = await NewTenantContext(provider, null).Tickets.IgnoreQueryFilters(TenantFilter).ToListAsync(Token);

    // Assert
    Assert.Empty(withEmptyTenant);
    Assert.Equal(2, all.Count);
    Assert.Contains(all, ticket => ticket.TenantId == Guid.Empty);
  }

  #endregion

  #region Isolamento

  // Testa se um tenant não encontra a linha de outro nem pelo identificador
  [Fact]
  public async Task Find_ShouldNotReturnRowOfOtherTenant()
  {
    // Arrange
    var provider = BuildTenantProvider();
    await SeedTwoTenantsAsync(provider);

    var ticketOfA = await NewTenantContext(provider, TenantA).Tickets.AsNoTracking().SingleAsync(Token);

    // Act
    var fromB = await NewTenantContext(provider, TenantB).Tickets.FindAsync([ticketOfA.Id], Token);
    var fromA = await NewTenantContext(provider, TenantA).Tickets.FindAsync([ticketOfA.Id], Token);

    // Assert
    Assert.Null(fromB);
    Assert.NotNull(fromA);
  }

  // Testa se o filtro da raiz vale para a consulta da raiz e para a dos tipos derivados
  [Fact]
  public async Task Filter_ShouldIsolateHierarchy_WhenRootHasTenant()
  {
    // Arrange
    var provider = BuildTenantProvider();

    foreach (var tenant in new[] { TenantA, TenantB })
    {
      var seed = NewTenantContext(provider, tenant);

      seed.Assets.AddRange(new Laptop { Tag = $"L-{tenant}", Memory = 16 }, new Screen { Tag = $"S-{tenant}", Inches = 27 });
      await seed.SaveChangesAsync(Token);
    }

    // Act
    var context = NewTenantContext(provider, TenantA);
    var assets = await context.Assets.ToListAsync(Token);
    var laptops = await context.Laptops.ToListAsync(Token);

    // Assert
    Assert.Equal(2, assets.Count);
    Assert.All(assets, asset => Assert.Equal(TenantA, asset.TenantId));
    Assert.Equal(TenantA, Assert.Single(laptops).TenantId);
  }

  // Testa se as operações em massa, que não passam pelo interceptor, também seguem o filtro de tenant
  [Fact]
  public async Task ExecuteDelete_ShouldOnlyReachCurrentTenant()
  {
    // Arrange
    var provider = BuildTenantProvider();
    await SeedTwoTenantsAsync(provider);

    // Act
    var withoutTenant = await NewTenantContext(provider, null).Tickets.ExecuteDeleteAsync(Token);
    var fromA = await NewTenantContext(provider, TenantA).Tickets.ExecuteDeleteAsync(Token);

    // Assert
    var remaining = await NewTenantContext(provider, null).Tickets.IgnoreQueryFilters(TenantFilter).ToListAsync(Token);

    Assert.Equal(0, withoutTenant);
    Assert.Equal(1, fromA);
    Assert.Equal(TenantB, Assert.Single(remaining).TenantId);
  }

  #endregion

  #region Fora do SaveChanges

  // Testa se a atualização em massa, que não passa pelo interceptor, segue o filtro de tenant
  [Fact]
  public async Task ExecuteUpdate_ShouldOnlyReachCurrentTenant()
  {
    // Arrange
    var provider = BuildTenantProvider();
    await SeedTwoTenantsAsync(provider);

    // Act
    var withoutTenant = await NewTenantContext(provider, null).Tickets
      .ExecuteUpdateAsync(setters => setters.SetProperty(ticket => ticket.Title, "Sem tenant"), Token);
    var fromA = await NewTenantContext(provider, TenantA).Tickets
      .ExecuteUpdateAsync(setters => setters.SetProperty(ticket => ticket.Title, "Alterado por A"), Token);

    // Assert
    var all = await NewTenantContext(provider, null).Tickets.IgnoreQueryFilters(TenantFilter).ToListAsync(Token);

    Assert.Equal(0, withoutTenant);
    Assert.Equal(1, fromA);
    Assert.Equal("Alterado por A", all.Single(ticket => ticket.TenantId == TenantA).Title);
    Assert.Equal("B", all.Single(ticket => ticket.TenantId == TenantB).Title);
  }

  // Testa se a atualização em massa não confere as regras de tenant: com tenant corrente, ela move a linha para outro
  // tenant, troca que pelo SaveChanges falharia com Entities.Tenant.Changed
  [Fact]
  public async Task ExecuteUpdate_ShouldNotApplyTenantRules()
  {
    // Arrange
    var provider = BuildTenantProvider();
    await SeedTwoTenantsAsync(provider);

    // Act
    var moved = await NewTenantContext(provider, TenantA).Tickets
      .ExecuteUpdateAsync(setters => setters.SetProperty(ticket => ticket.TenantId, TenantB), Token);

    // Assert
    var titlesOfB = await NewTenantContext(provider, TenantB).Tickets.Select(ticket => ticket.Title).ToListAsync(Token);

    Assert.Equal(1, moved);
    Assert.Empty(await NewTenantContext(provider, TenantA).Tickets.ToListAsync(Token));
    Assert.Equal(["A", "B"], titlesOfB.Order());
  }

  // Testa a consulta em SQL enviada direto ao banco: o filtro de tenant não vale, e o tenant corrente lê as linhas de todos
  [Fact]
  public async Task SqlQuery_ShouldSeeEveryTenant()
  {
    // Arrange
    var provider = BuildTenantProvider();
    await SeedTwoTenantsAsync(provider);

    var context = NewTenantContext(provider, TenantA);
    var (table, title) = TicketColumn(context, nameof(Ticket.Title));
    var sql = $"SELECT \"{title}\" AS \"Value\" FROM \"{table}\"";

    // Act
    var titles = await context.Database.SqlQueryRaw<string>(sql).ToListAsync(Token);

    // Assert
    Assert.Equal(["A", "B"], titles.Order());
  }

  // Testa o comando em SQL enviado direto ao banco: sem filtro e sem interceptor, ele altera as linhas de todos os tenants
  [Fact]
  public async Task ExecuteSql_ShouldReachEveryTenant()
  {
    // Arrange
    var provider = BuildTenantProvider();
    await SeedTwoTenantsAsync(provider);

    var context = NewTenantContext(provider, TenantB);
    var (table, title) = TicketColumn(context, nameof(Ticket.Title));
    var sql = $"UPDATE \"{table}\" SET \"{title}\" = 'SQL de B'";

    // Act
    var affected = await context.Database.ExecuteSqlRawAsync(sql, Token);

    // Assert
    var all = await NewTenantContext(provider, null).Tickets.IgnoreQueryFilters(TenantFilter).ToListAsync(Token);

    Assert.Equal(2, affected);
    Assert.All(all, ticket => Assert.Equal("SQL de B", ticket.Title));
  }

  // Testa o FromSql sobre o DbSet: o Entity Framework Core monta a consulta em volta do SQL e aplica o filtro de tenant
  [Fact]
  public async Task FromSql_ShouldKeepTenantFilter()
  {
    // Arrange
    var provider = BuildTenantProvider();
    await SeedTwoTenantsAsync(provider);

    var contextA = NewTenantContext(provider, TenantA);
    var (table, _) = TicketColumn(contextA, nameof(Ticket.Title));
    var sql = $"SELECT * FROM \"{table}\"";

    // Act
    var fromA = await contextA.Tickets.FromSqlRaw(sql).ToListAsync(Token);
    var withoutTenant = await NewTenantContext(provider, null).Tickets.FromSqlRaw(sql).ToListAsync(Token);
    var admin = await NewTenantContext(provider, null).Tickets.FromSqlRaw(sql).IgnoreQueryFilters(TenantFilter).ToListAsync(Token);

    // Assert
    Assert.Equal(TenantA, Assert.Single(fromA).TenantId);
    Assert.Empty(withoutTenant);
    Assert.Equal(2, admin.Count);
  }

  #endregion

  #region Desligando os filtros

  // Testa o código administrativo: sem o filtro de tenant, todos os tenants aparecem, e os excluídos continuam fora
  [Fact]
  public async Task IgnoreTenantFilter_ShouldReturnEveryTenant_AndKeepSoftDeleteFilter()
  {
    // Arrange
    var provider = BuildTenantProvider();
    await SeedTwoTenantsAsync(provider);

    var contextA = NewTenantContext(provider, TenantA);
    contextA.Projects.Add(new Project { Name = "A-removido" });
    await contextA.SaveChangesAsync(Token);

    contextA.Projects.Remove(await contextA.Projects.SingleAsync(project => project.Name == "A-removido", Token));
    await contextA.SaveChangesAsync(Token);

    // Act
    var admin = NewTenantContext(provider, null);
    var everyTenant = await admin.Projects.IgnoreQueryFilters(TenantFilter).Select(project => project.Name).ToListAsync(Token);
    var everything = await admin.Projects.IgnoreQueryFilters().Select(project => project.Name).ToListAsync(Token);

    // Assert
    Assert.Equal(["A", "B"], everyTenant.Order());
    Assert.Equal(["A", "A-removido", "B"], everything.Order());
  }

  // Testa se desligar só o filtro de excluídos mostra os excluídos do próprio tenant, e nenhum de outro
  [Fact]
  public async Task IgnoreSoftDeleteFilter_ShouldKeepTenantFilter()
  {
    // Arrange
    var provider = BuildTenantProvider();

    foreach (var tenant in new[] { TenantA, TenantB })
    {
      var seed = NewTenantContext(provider, tenant);
      var removed = new Project { Name = $"removido-{tenant}" };

      seed.Projects.AddRange(new Project { Name = $"ativo-{tenant}" }, removed);
      await seed.SaveChangesAsync(Token);

      seed.Projects.Remove(removed);
      await seed.SaveChangesAsync(Token);
    }

    // Act
    var context = NewTenantContext(provider, TenantA);
    var active = await context.Projects.ToListAsync(Token);
    var withDeleted = await context.Projects.IgnoreQueryFilters(SoftDeleteFilter).ToListAsync(Token);

    // Assert
    Assert.Equal($"ativo-{TenantA}", Assert.Single(active).Name);
    Assert.Equal(2, withDeleted.Count);
    Assert.All(withDeleted, project => Assert.Equal(TenantA, project.TenantId));
    Assert.True(withDeleted.Single(project => project.Name == $"removido-{TenantA}").Deleted);
  }

  // Testa a exclusão lógica com tenant: a linha fica no banco, no mesmo tenant, e só some das consultas desse tenant
  [Fact]
  public async Task SoftDelete_ShouldKeepRowInItsTenant()
  {
    // Arrange
    var provider = BuildTenantProvider();
    await SeedTwoTenantsAsync(provider);

    var context = NewTenantContext(provider, TenantA);

    // Act
    context.Projects.Remove(await context.Projects.SingleAsync(Token));
    await context.SaveChangesAsync(Token);

    // Assert
    var stored = await NewTenantContext(provider, null).Projects.IgnoreQueryFilters().ToListAsync(Token);
    var removed = stored.Single(project => project.Name == "A");

    Assert.Equal(2, stored.Count);
    Assert.True(removed.Deleted);
    Assert.Equal(TenantA, removed.TenantId);
    Assert.Equal(UserId, removed.DeletedById);
    Assert.Empty(await NewTenantContext(provider, TenantA).Projects.ToListAsync(Token));
    Assert.Equal("B", Assert.Single(await NewTenantContext(provider, TenantB).Projects.ToListAsync(Token)).Name);
  }

  // Testa se o filtro nomeado da aplicação convive com os do Tooark, e se cada um pode ser desligado sozinho
  [Fact]
  public async Task NamedApplicationFilter_ShouldWorkWithTenantAndSoftDeleteFilters()
  {
    // Arrange - o contexto informa o tenant ao interceptor, que carimba as duas primeiras e aceita a terceira sem tenant
    var tenant = new TestTenantProvider(TenantA);
    var context = NewStandaloneContext<TenantNamedFilterDbContext>(
      options => new TenantNamedFilterDbContext(options, tenant),
      provider: BuildInterceptorProvider());

    context.Projects.AddRange(new Project { Name = "ativo" }, new Project { Name = "inativo", Active = false });
    await context.SaveChangesAsync(Token);

    tenant.TenantId = null;
    context.Projects.Add(new Project(TenantB) { Name = "outro" });
    await context.SaveChangesAsync(Token);

    tenant.TenantId = TenantA;

    // Act
    var filtered = await context.Projects.AsNoTracking().Select(project => project.Name).ToListAsync(Token);
    var withInactive = await context.Projects.AsNoTracking().IgnoreQueryFilters(["Active"]).Select(project => project.Name).ToListAsync(Token);
    var everyTenant = await context.Projects.AsNoTracking().IgnoreQueryFilters(TenantFilter).Select(project => project.Name).ToListAsync(Token);

    // Assert
    Assert.Equal(["ativo"], filtered);
    Assert.Equal(["ativo", "inativo"], withInactive.Order());
    Assert.Equal(["ativo", "outro"], everyTenant.Order());
    Assert.Equal(["Active", ModelBuilderExtensions.SoftDeleteFilterName, ModelBuilderExtensions.TenantFilterName], FilterKeys(context.Model.FindEntityType(typeof(Project))!));
  }

  #endregion

  #region Modelo

  // Testa o modelo: filtros nomeados nas raízes com tenant, filtro sem nome nas demais, token de concorrência e índice
  [Fact]
  public void ApplyTooarkConventions_ShouldConfigureTenantRoots()
  {
    // Arrange
    var model = NewTenantContext(BuildTenantProvider(), null).Model;
    var project = model.FindEntityType(typeof(Project))!;
    var ticket = model.FindEntityType(typeof(Ticket))!;
    var asset = model.FindEntityType(typeof(Asset))!;
    var category = model.FindEntityType(typeof(Category))!;

    // Act & Assert - a raiz com tenant e exclusão lógica tem os dois filtros nomeados; a sem tenant segue sem nome
    Assert.Equal([ModelBuilderExtensions.SoftDeleteFilterName, ModelBuilderExtensions.TenantFilterName], FilterKeys(project));
    Assert.Equal([ModelBuilderExtensions.TenantFilterName], FilterKeys(ticket));
    Assert.Equal([ModelBuilderExtensions.SoftDeleteFilterName, ModelBuilderExtensions.TenantFilterName], FilterKeys(asset));
    Assert.True(Assert.Single(category.GetDeclaredQueryFilters()).IsAnonymous);
    Assert.Empty(model.FindEntityType(typeof(Laptop))!.GetDeclaredQueryFilters());

    foreach (var root in new[] { project, ticket, asset })
    {
      var tenantId = root.FindProperty(nameof(ITenantEntity.TenantId))!;

      Assert.True(tenantId.IsConcurrencyToken);
      Assert.Single(root.GetIndexes(), index => index.Properties[0] == tenantId);
    }

    Assert.True(project.FindProperty(nameof(Project.Version))!.IsConcurrencyToken);
  }

  // Testa se o índice da aplicação que começa pelo tenant dispensa o do Tooark, também com as convenções aplicadas duas vezes
  [Fact]
  public void ApplyTooarkConventions_ShouldKeepApplicationIndex_WhenItStartsWithTenant()
  {
    // Arrange
    var model = NewModelOnlyContext<TenantOwnIndexDbContext>(options => new TenantOwnIndexDbContext(options)).Model;
    var ticket = model.FindEntityType(typeof(Ticket))!;
    var project = model.FindEntityType(typeof(Project))!;

    // Act
    var ticketIndex = Assert.Single(ticket.GetIndexes(), index => index.Properties[0].Name == nameof(Ticket.TenantId));
    var projectIndex = Assert.Single(project.GetIndexes(), index => index.Properties[0].Name == nameof(Project.TenantId));

    // Assert
    Assert.Equal([nameof(Ticket.TenantId), nameof(Ticket.Title)], ticketIndex.Properties.Select(property => property.Name));
    Assert.Single(projectIndex.Properties);
    Assert.Equal([ModelBuilderExtensions.SoftDeleteFilterName, ModelBuilderExtensions.TenantFilterName], FilterKeys(project));
  }

  // Testa se o tipo sem chave recebe o filtro de tenant, mas não o token de concorrência nem o índice
  [Fact]
  public async Task ApplyTooarkConventions_ShouldFilterKeylessTypesWithoutTokenAndIndex()
  {
    // Arrange
    var tenant = new TestTenantProvider(TenantA);
    var context = NewStandaloneContext<TenantKeylessDbContext>(options => new TenantKeylessDbContext(options, tenant));
    var ticket = context.Model.FindEntityType(typeof(Ticket))!;

    // Act
    var sql = context.Tickets.ToQueryString();
    var tickets = await context.Tickets.ToListAsync(Token);

    // Assert
    Assert.Contains("\"t\".\"TenantId\" = @", sql);
    Assert.Empty(tickets);
    Assert.False(ticket.FindProperty(nameof(Ticket.TenantId))!.IsConcurrencyToken);
    Assert.Empty(ticket.GetIndexes());
  }

  // Testa se um modelo sem entidades com tenant fica como na sobrecarga sem o contexto
  [Fact]
  public void ApplyTooarkConventions_ShouldKeepPreviousBehavior_WhenModelHasNoTenantEntities()
  {
    // Arrange
    var withContext = NewModelOnlyContext<NoTenantEntitiesDbContext>(options => new NoTenantEntitiesDbContext(options)).Model;
    var phaseOne = NewContext(BuildProvider()).Model;

    // Act
    var category = withContext.FindEntityType(typeof(Category))!;
    var order = withContext.FindEntityType(typeof(Order))!;

    // Assert - o filtro da aplicação e o de excluídos seguem combinados num filtro sem nome, sem índice novo
    Assert.True(Assert.Single(category.GetDeclaredQueryFilters()).IsAnonymous);
    Assert.True(Assert.Single(order.GetDeclaredQueryFilters()).IsAnonymous);
    Assert.Empty(category.GetIndexes());
    Assert.True(Assert.Single(phaseOne.FindEntityType(typeof(Category))!.GetDeclaredQueryFilters()).IsAnonymous);
  }

  // Testa a rede de proteção: a sobrecarga sem o contexto recusa o modelo com entidades com tenant
  [Fact]
  public void ApplyTooarkConventions_ShouldThrow_WhenModelHasTenantEntitiesAndNoContext()
  {
    // Arrange
    var context = NewModelOnlyContext<TenantWithoutContextDbContext>(options => new TenantWithoutContextDbContext(options));

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => context.Model);

    // Assert
    Assert.Contains("Entities.Conventions.TenantContextRequired;Project", exception.Message);
  }

  // Testa se o filtro sem nome da aplicação numa entidade com tenant falha com a chave que manda nomeá-lo
  [Fact]
  public void ApplyTooarkConventions_ShouldThrow_WhenTenantEntityHasAnonymousFilter()
  {
    // Arrange
    var context = NewModelOnlyContext<TenantAnonymousFilterDbContext>(options => new TenantAnonymousFilterDbContext(options));

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => context.Model);

    // Assert
    Assert.Contains("Entities.Conventions.TenantAnonymousFilter;Project", exception.Message);
  }

  // Testa se o tipo com tenant abaixo de uma raiz sem tenant falha ao montar o modelo
  [Fact]
  public void ApplyTooarkConventions_ShouldThrow_WhenHierarchyRootHasNoTenant()
  {
    // Arrange
    var context = NewModelOnlyContext<TenantInvalidRootDbContext>(options => new TenantInvalidRootDbContext(options));

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => context.Model);

    // Assert
    Assert.Contains("Entities.Conventions.TenantRootNotSupported;Boat;Vehicle", exception.Message);
  }

  // Testa se a entidade com tenant sem o TenantId no modelo falha, em vez de ficar sem filtro
  [Fact]
  public void ApplyTooarkConventions_ShouldThrow_WhenTenantPropertyIsNotMapped()
  {
    // Arrange
    var context = NewModelOnlyContext<TenantIgnoredPropertyDbContext>(options => new TenantIgnoredPropertyDbContext(options));

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => context.Model);

    // Assert
    Assert.Contains("Entities.Conventions.TenantPropertyNotMapped;Ticket", exception.Message);
  }

  // Testa se os argumentos nulos da sobrecarga com o contexto são rejeitados
  [Fact]
  public void ApplyTooarkConventions_ShouldThrow_WhenArgumentIsNull()
  {
    // Arrange
    var context = NewModelOnlyContext<NoTenantEntitiesDbContext>(options => new NoTenantEntitiesDbContext(options));

    // Act & Assert
    Assert.Throws<ArgumentNullException>(() => ModelBuilderExtensions.ApplyTooarkConventions(null!, context));
    Assert.Throws<ArgumentNullException>(() => new ModelBuilder().ApplyTooarkConventions<NoTenantEntitiesDbContext>(null!));
  }

  #endregion
}
