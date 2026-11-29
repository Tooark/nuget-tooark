using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tooark.Entities.EntityFrameworkCore.Extensions;
using Tooark.Entities.EntityFrameworkCore.Injections;
using Tooark.Entities.EntityFrameworkCore.Interfaces;
using Tooark.Entities.Interfaces;
using Tooark.Exceptions;

namespace Tooark.Tests.Entities.EntityFrameworkCore;

public class TenantInterceptorTests : TenantTestBase
{
  #region Inclusão

  // Testa se a entidade adicionada sem tenant recebe o tenant corrente, pelos dois caminhos de gravação
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task Add_ShouldStampCurrentTenant_WhenTenantIsEmpty(bool async)
  {
    // Arrange
    var provider = BuildTenantProvider();
    var context = NewTenantContext(provider, TenantA);
    var project = new Project { Name = "Portal" };
    var ticket = new Ticket { Title = "Erro" };

    context.AddRange(project, ticket);

    // Act
    await SaveAsync(context, async);

    // Assert
    var stored = await NewTenantContext(provider, null).Projects.IgnoreQueryFilters(TenantFilter).SingleAsync(Token);

    Assert.Equal(TenantA, project.TenantId);
    Assert.Equal(TenantA, ticket.TenantId);
    Assert.Equal(TenantA, stored.TenantId);
    Assert.Equal(UserId, stored.CreatedById);
  }

  // Testa se o tenant informado igual ao corrente é aceito
  [Fact]
  public async Task Add_ShouldKeepInformedTenant_WhenItIsTheCurrentTenant()
  {
    // Arrange
    var provider = BuildTenantProvider();
    var context = NewTenantContext(provider, TenantA);

    context.Tickets.Add(new Ticket(TenantA) { Title = "Erro" });

    // Act
    await context.SaveChangesAsync(Token);

    // Assert
    Assert.Equal(TenantA, (await NewTenantContext(provider, TenantA).Tickets.SingleAsync(Token)).TenantId);
  }

  // Testa se a inclusão em outro tenant é recusada, sem gravar nada
  [Fact]
  public async Task Add_ShouldThrowMismatch_WhenInformedTenantIsNotTheCurrentTenant()
  {
    // Arrange
    var provider = BuildTenantProvider();
    var context = NewTenantContext(provider, TenantA);

    context.Tickets.Add(new Ticket(TenantB) { Title = "Invasão" });

    // Act
    var exception = await Assert.ThrowsAsync<InternalServerErrorException>(() => context.SaveChangesAsync(Token));

    // Assert
    Assert.Contains("Entities.Tenant.Mismatch;Ticket", exception.Message);
    Assert.Equal(0, await NewTenantContext(provider, null).Tickets.IgnoreQueryFilters(TenantFilter).CountAsync(Token));
  }

  // Testa se a inclusão sem tenant e sem tenant corrente é recusada, sem gravar nada
  [Fact]
  public async Task Add_ShouldThrowNotResolved_WhenThereIsNoTenant()
  {
    // Arrange
    var provider = BuildTenantProvider();
    var context = NewTenantContext(provider, null);

    context.Projects.Add(new Project { Name = "Portal" });

    // Act
    var exception = await Assert.ThrowsAsync<InternalServerErrorException>(() => context.SaveChangesAsync(Token));

    // Assert
    Assert.Contains("Entities.Tenant.NotResolved;Project", exception.Message);
    Assert.Equal(0, await NewTenantContext(provider, null).Projects.IgnoreQueryFilters().CountAsync(Token));
  }

  // Testa se o tenant corrente vazio conta como ausente
  [Fact]
  public async Task Add_ShouldThrowNotResolved_WhenCurrentTenantIsEmpty()
  {
    // Arrange
    var provider = BuildTenantProvider();
    var context = NewTenantContext(provider, Guid.Empty);

    context.Tickets.Add(new Ticket { Title = "Erro" });

    // Act
    var exception = await Assert.ThrowsAsync<InternalServerErrorException>(() => context.SaveChangesAsync(Token));

    // Assert
    Assert.Contains("Entities.Tenant.NotResolved;Ticket", exception.Message);
  }

  // Testa o job em segundo plano: sem tenant corrente, o tenant informado pela aplicação é aceito, qualquer que seja
  [Fact]
  public async Task Add_ShouldAcceptInformedTenant_WhenThereIsNoTenant()
  {
    // Arrange
    var provider = BuildTenantProvider();
    var context = NewTenantContext(provider, null);

    context.Tickets.AddRange(new Ticket(TenantA) { Title = "A" }, new Ticket(TenantB) { Title = "B" });

    // Act
    await context.SaveChangesAsync(Token);

    // Assert
    Assert.Equal("A", (await NewTenantContext(provider, TenantA).Tickets.SingleAsync(Token)).Title);
    Assert.Equal("B", (await NewTenantContext(provider, TenantB).Tickets.SingleAsync(Token)).Title);
  }

  // Testa se todas as entradas são conferidas antes de qualquer carimbo: a falha não deixa entidade carimbada
  [Fact]
  public async Task Add_ShouldNotStampAnyEntity_WhenAnotherEntityFails()
  {
    // Arrange
    var provider = BuildTenantProvider();
    var context = NewTenantContext(provider, TenantA);
    var valid = new Ticket { Title = "Válido" };

    context.Tickets.AddRange(valid, new Ticket(TenantB) { Title = "Invasão" });

    // Act
    await Assert.ThrowsAsync<InternalServerErrorException>(() => context.SaveChangesAsync(Token));

    // Assert
    Assert.Equal(Guid.Empty, valid.TenantId);
  }

  #endregion

  #region Alteração e remoção

  // Testa se a alteração de uma linha de outro tenant é recusada, mesmo carregada sem o filtro
  [Fact]
  public async Task Update_ShouldThrowMismatch_WhenRowBelongsToAnotherTenant()
  {
    // Arrange
    var provider = BuildTenantProvider();
    await SeedTwoTenantsAsync(provider);

    var context = NewTenantContext(provider, TenantB);
    var ticketOfA = await context.Tickets.IgnoreQueryFilters(TenantFilter).SingleAsync(ticket => ticket.Title == "A", Token);

    ticketOfA.Title = "Alterado por B";

    // Act
    var exception = await Assert.ThrowsAsync<InternalServerErrorException>(() => context.SaveChangesAsync(Token));

    // Assert
    Assert.Contains("Entities.Tenant.Mismatch;Ticket", exception.Message);
    Assert.Equal("A", (await NewTenantContext(provider, TenantA).Tickets.SingleAsync(Token)).Title);
  }

  // Testa se a remoção de uma linha de outro tenant é recusada, com e sem exclusão lógica
  [Fact]
  public async Task Remove_ShouldThrowMismatch_WhenRowBelongsToAnotherTenant()
  {
    // Arrange
    var provider = BuildTenantProvider();
    await SeedTwoTenantsAsync(provider);

    var tickets = NewTenantContext(provider, TenantB);
    var projects = NewTenantContext(provider, TenantB);

    tickets.Tickets.Remove(await tickets.Tickets.IgnoreQueryFilters(TenantFilter).SingleAsync(ticket => ticket.Title == "A", Token));
    projects.Projects.Remove(await projects.Projects.IgnoreQueryFilters(TenantFilter).SingleAsync(project => project.Name == "A", Token));

    // Act
    var ticketException = await Assert.ThrowsAsync<InternalServerErrorException>(() => tickets.SaveChangesAsync(Token));
    var projectException = await Assert.ThrowsAsync<InternalServerErrorException>(() => projects.SaveChangesAsync(Token));

    // Assert
    Assert.Contains("Entities.Tenant.Mismatch;Ticket", ticketException.Message);
    Assert.Contains("Entities.Tenant.Mismatch;Project", projectException.Message);

    var contextA = NewTenantContext(provider, TenantA);

    Assert.Single(await contextA.Tickets.ToListAsync(Token));
    Assert.False((await contextA.Projects.SingleAsync(Token)).Deleted);
  }

  // Testa se a troca do tenant de uma linha gravada é recusada, com e sem tenant corrente
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task Update_ShouldThrowChanged_WhenTenantIdChanges(bool withCurrentTenant)
  {
    // Arrange
    var provider = BuildTenantProvider();
    await SeedTwoTenantsAsync(provider);

    var context = NewTenantContext(provider, withCurrentTenant ? TenantA : null);
    var ticket = await context.Tickets.IgnoreQueryFilters(TenantFilter).SingleAsync(ticket => ticket.Title == "A", Token);

    context.Entry(ticket).Property(entity => entity.TenantId).CurrentValue = TenantB;

    // Act
    var exception = await Assert.ThrowsAsync<InternalServerErrorException>(() => context.SaveChangesAsync(Token));

    // Assert
    Assert.Contains("Entities.Tenant.Changed;Ticket", exception.Message);
    Assert.Equal("A", (await NewTenantContext(provider, TenantA).Tickets.SingleAsync(Token)).Title);
  }

  // Testa se a troca do tenant é recusada também numa remoção, antes de a exclusão lógica gravar o valor novo
  [Fact]
  public async Task Remove_ShouldThrowChanged_WhenTenantIdChangedBeforeSoftDelete()
  {
    // Arrange
    var provider = BuildTenantProvider();
    await SeedTwoTenantsAsync(provider);

    var context = NewTenantContext(provider, TenantA);
    var project = await context.Projects.SingleAsync(Token);

    context.Entry(project).Property(entity => entity.TenantId).CurrentValue = TenantB;
    context.Projects.Remove(project);

    // Act
    var exception = await Assert.ThrowsAsync<InternalServerErrorException>(() => context.SaveChangesAsync(Token));

    // Assert
    Assert.Contains("Entities.Tenant.Changed;Project", exception.Message);

    var stored = await NewTenantContext(provider, TenantA).Projects.SingleAsync(Token);

    Assert.False(stored.Deleted);
    Assert.Equal(TenantA, stored.TenantId);
  }

  // Testa o código administrativo: sem tenant corrente, as linhas de qualquer tenant podem ser alteradas e removidas
  [Fact]
  public async Task Update_ShouldReachEveryTenant_WhenThereIsNoTenant()
  {
    // Arrange
    var provider = BuildTenantProvider();
    await SeedTwoTenantsAsync(provider);

    var admin = NewTenantContext(provider, null);
    var tickets = await admin.Tickets.IgnoreQueryFilters(TenantFilter).ToListAsync(Token);
    var projects = await admin.Projects.IgnoreQueryFilters(TenantFilter).ToListAsync(Token);

    tickets.ForEach(ticket => ticket.Title += " revisado");
    admin.Projects.RemoveRange(projects);

    // Act
    await admin.SaveChangesAsync(Token);

    // Assert
    var verification = NewTenantContext(provider, null);

    Assert.All(await verification.Tickets.IgnoreQueryFilters(TenantFilter).ToListAsync(Token), ticket => Assert.EndsWith(" revisado", ticket.Title));
    Assert.All(await verification.Projects.IgnoreQueryFilters().ToListAsync(Token), project => Assert.True(project.Deleted));
  }

  // Testa a entidade desconectada que alega o tenant corrente para alterar a linha de outro tenant
  [Fact]
  public async Task DisconnectedEntity_ShouldNotChangeRowOfAnotherTenant()
  {
    // Arrange
    var provider = BuildTenantProvider();
    await SeedTwoTenantsAsync(provider);

    var ticketOfA = await NewTenantContext(provider, TenantA).Tickets.AsNoTracking().SingleAsync(Token);

    var updating = NewTenantContext(provider, TenantB);
    var removing = NewTenantContext(provider, TenantB);

    updating.Tickets.Update(new Ticket(ticketOfA.Id, TenantB, UserId) { Title = "Sobrescrito por B" });
    removing.Tickets.Remove(new Ticket(ticketOfA.Id, TenantB, UserId));

    // Act - o TenantId é token de concorrência: o UPDATE e o DELETE levam o tenant no WHERE e não acham a linha
    await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => updating.SaveChangesAsync(Token));
    await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => removing.SaveChangesAsync(Token));

    // Assert
    var stored = await NewTenantContext(provider, TenantA).Tickets.SingleAsync(Token);

    Assert.Equal("A", stored.Title);
    Assert.Equal(TenantA, stored.TenantId);
  }

  #endregion

  #region Opções e resolução do tenant

  // Testa se as regras de tenant valem com a auditoria e a exclusão lógica desligadas
  [Fact]
  public async Task TenantRules_ShouldApply_WhenAuditAndSoftDeleteAreOff()
  {
    // Arrange
    var provider = BuildTenantProvider(options =>
    {
      options.StampAudit = false;
      options.SoftDelete = false;
    });

    var context = NewTenantContext(provider, TenantA);
    var ticket = new Ticket(Guid.NewGuid(), Guid.Empty, UserId) { Title = "Erro" };

    context.Tickets.Add(ticket);
    await context.SaveChangesAsync(Token);

    context.Tickets.Add(new Ticket(TenantB) { Title = "Invasão" });

    // Act
    var exception = await Assert.ThrowsAsync<InternalServerErrorException>(() => context.SaveChangesAsync(Token));

    // Assert
    Assert.Equal(TenantA, ticket.TenantId);
    Assert.Contains("Entities.Tenant.Mismatch;Ticket", exception.Message);
  }

  // Testa se a gravação sem entidade com tenant não lê o tenant
  [Fact]
  public async Task Save_ShouldNotReadTenant_WhenNoEntityHasTenant()
  {
    // Arrange
    var tenant = new ThrowingTenantProvider();
    var context = NewStandaloneContext<TenantDbContext>(options => new TenantDbContext(options, tenant), provider: BuildInterceptorProvider());

    context.Categories.Add(new Category { Name = "Geral" });
    context.Settings.Add(new Setting { Value = "x" });

    // Act
    await context.SaveChangesAsync(Token);

    // Assert
    Assert.Equal(2, context.ChangeTracker.Entries().Count());
  }

  // Testa o contexto que não informa o tenant: o interceptor usa o ITenantProvider do provedor de serviços
  [Fact]
  public async Task Add_ShouldUseRegisteredTenantProvider_WhenContextDoesNotInformTenant()
  {
    // Arrange
    var services = new ServiceCollection();

    services.AddSingleton<ICurrentUser>(new TestCurrentUser(UserId));
    services.AddSingleton<ITenantProvider>(new TestTenantProvider(TenantB));
    services.AddTooarkEntityFrameworkCore();

    var provider = Track(services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }));
    var context = NewStandaloneContext<PlainTenantDbContext>(options => new PlainTenantDbContext(options), provider: provider);
    var ticket = new Ticket { Title = "Erro" };

    context.Tickets.Add(ticket);

    // Act
    await context.SaveChangesAsync(Token);

    // Assert
    Assert.Equal(TenantB, ticket.TenantId);
  }

  // Testa o contexto que não informa o tenant, sem ITenantProvider registrado: não há tenant corrente
  [Fact]
  public async Task Add_ShouldHaveNoTenant_WhenProviderIsNotRegisteredAndContextDoesNotInformTenant()
  {
    // Arrange
    var context = NewStandaloneContext<PlainTenantDbContext>(options => new PlainTenantDbContext(options), provider: BuildInterceptorProvider());

    context.Tickets.Add(new Ticket { Title = "Sem tenant" });

    // Act
    var exception = await Assert.ThrowsAsync<InternalServerErrorException>(() => context.SaveChangesAsync(Token));

    context.ChangeTracker.Clear();
    context.Tickets.Add(new Ticket(TenantA) { Title = "Com tenant" });
    await context.SaveChangesAsync(Token);

    // Assert
    Assert.Contains("Entities.Tenant.NotResolved;Ticket", exception.Message);
    Assert.Equal(TenantA, (await context.Tickets.SingleAsync(Token)).TenantId);
  }

  // Testa o tenant com escopo atrás de um pool: o provedor raiz não o resolve, e a falha tem chave própria
  [Fact]
  public async Task AddDbContextPool_ShouldThrow_WhenTenantProviderIsScopedAndContextDoesNotInformTenant()
  {
    // Arrange
    var services = new ServiceCollection();

    services.AddSingleton<ICurrentUser>(new TestCurrentUser(UserId));
    services.AddScoped<ITenantProvider>(_ => new TestTenantProvider(TenantA));
    services.AddTooarkEntityFrameworkCore();
    services.AddDbContextPool<PlainTenantDbContext>((sp, options) => options.UseSqlite(Connection).AddTooarkInterceptors(sp));

    var provider = Track(services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }));
    var context = NewContext<PlainTenantDbContext>(provider);

    context.Database.EnsureCreated();
    context.Tickets.Add(new Ticket { Title = "Erro" });

    // Act
    var exception = await Assert.ThrowsAsync<InternalServerErrorException>(() => context.SaveChangesAsync(Token));

    // Assert
    Assert.Contains("Entities.Tenant.ProviderNotResolved", exception.Message);
    Assert.IsType<InvalidOperationException>(exception.InnerException);
  }

  #endregion
}
