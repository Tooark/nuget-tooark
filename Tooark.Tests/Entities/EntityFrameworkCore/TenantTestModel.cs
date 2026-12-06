using Microsoft.EntityFrameworkCore;
using Tooark.Entities;
using Tooark.Entities.EntityFrameworkCore.Extensions;
using Tooark.Entities.EntityFrameworkCore.Interfaces;
using Tooark.Entities.Interfaces;

namespace Tooark.Tests.Entities.EntityFrameworkCore;

// Tenant corrente que os testes trocam entre uma consulta e outra
public sealed class TestTenantProvider(Guid? id) : ITenantProvider
{
  public Guid? TenantId { get; set; } = id;
}

// Tenant que falha quando é lido, para provar que a gravação sem entidade com tenant não o consulta
public sealed class ThrowingTenantProvider : ITenantProvider
{
  public Guid? TenantId => throw new InvalidOperationException("O tenant não deveria ser lido.");
}

// Entidade com tenant, auditoria completa, exclusão lógica e versão
public class Project : AuditableEntity, ITenantEntity
{
  public Project() { }

  public Project(Guid tenantId) => TenantId = tenantId;

  public Guid TenantId { get; private set; }

  public string Name { get; set; } = string.Empty;

  public bool Active { get; set; } = true;
}

// Entidade com tenant, sem versão e sem exclusão lógica
public class Ticket : DetailedEntity, ITenantEntity
{
  public Ticket() { }

  public Ticket(Guid tenantId) => TenantId = tenantId;

  // Cria a entidade com identificador e tenant informados, como uma entidade desconectada vinda de fora
  public Ticket(Guid id, Guid tenantId, Guid createdBy) : base(id, createdBy) => TenantId = tenantId;

  public Guid TenantId { get; private set; }

  public string Title { get; set; } = string.Empty;
}

// Raiz com tenant de uma hierarquia em uma única tabela, com exclusão lógica
public abstract class Asset : SoftDeletableEntity, ITenantEntity
{
  public Guid TenantId { get; private set; }

  public string Tag { get; set; } = string.Empty;
}

public class Laptop : Asset
{
  public int Memory { get; set; }
}

public class Screen : Asset
{
  public int Inches { get; set; }
}

// Entidade com tenant, auditoria completa e uma parte (owned type) que divide a tabela com ela
public class Contract : AuditableEntity, ITenantEntity
{
  public Guid TenantId { get; private set; }

  public string Number { get; set; } = string.Empty;

  public Address? Address { get; set; }
}

// Tipo com tenant abaixo de uma raiz sem tenant
public class Boat : Vehicle, ITenantEntity
{
  public Guid TenantId { get; private set; }
}

// Entidade com tenant que referencia, pela chave estrangeira, o projeto de um tenant
public class Milestone : DetailedEntity, ITenantEntity
{
  public Guid TenantId { get; private set; }

  public Guid ProjectId { get; set; }

  public Project? Project { get; set; }

  public string Title { get; set; } = string.Empty;
}

// Contexto com tenant: lê o tenant do provedor recebido no construtor
public class TenantDbContext(DbContextOptions<TenantDbContext> options, ITenantProvider tenantProvider) : DbContext(options), ITenantDbContext
{
  public Guid? CurrentTenantId => tenantProvider.TenantId;

  public DbSet<Project> Projects => Set<Project>();

  public DbSet<Ticket> Tickets => Set<Ticket>();

  public DbSet<Asset> Assets => Set<Asset>();

  public DbSet<Laptop> Laptops => Set<Laptop>();

  public DbSet<Screen> Screens => Set<Screen>();

  public DbSet<Contract> Contracts => Set<Contract>();

  public DbSet<Category> Categories => Set<Category>();

  public DbSet<Setting> Settings => Set<Setting>();

  protected override void OnModelCreating(ModelBuilder modelBuilder)
  {
    modelBuilder.Entity<Project>();
    modelBuilder.Entity<Ticket>();
    modelBuilder.Entity<Laptop>();
    modelBuilder.Entity<Screen>();
    modelBuilder.Entity<Contract>().OwnsOne(contract => contract.Address);
    modelBuilder.Entity<Category>();
    modelBuilder.Entity<Setting>();

    modelBuilder.ApplyTooarkConventions(this);
  }
}

// Contexto com uma relação entre duas entidades com tenant, num modelo à parte do TenantDbContext
public class TenantRelationDbContext(DbContextOptions<TenantRelationDbContext> options, ITenantProvider tenantProvider)
  : DbContext(options), ITenantDbContext
{
  public Guid? CurrentTenantId => tenantProvider.TenantId;

  public DbSet<Project> Projects => Set<Project>();

  public DbSet<Milestone> Milestones => Set<Milestone>();

  protected override void OnModelCreating(ModelBuilder modelBuilder)
  {
    modelBuilder.Entity<Milestone>().HasOne(milestone => milestone.Project).WithMany().HasForeignKey(milestone => milestone.ProjectId);

    modelBuilder.ApplyTooarkConventions(this);
  }
}

// Contexto em pool: o construtor só recebe as opções, e o provedor do tenant é informado a cada empréstimo
public class PooledTenantDbContext(DbContextOptions<PooledTenantDbContext> options) : DbContext(options), ITenantDbContext
{
  public ITenantProvider? TenantProvider { get; set; }

  // Lido a cada consulta, como no contexto fora do pool: vale o tenant resolvido depois do empréstimo
  public Guid? CurrentTenantId => TenantProvider?.TenantId;

  public DbSet<Ticket> Tickets => Set<Ticket>();

  protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.ApplyTooarkConventions(this);

  // A instância volta ao pool no descarte: o provedor sai junto, para que o próximo empréstimo não o herde
  public override void Dispose()
  {
    TenantProvider = null;
    base.Dispose();
  }

  public override ValueTask DisposeAsync()
  {
    TenantProvider = null;

    return base.DisposeAsync();
  }
}

// Fábrica com escopo que empresta o contexto do pool e entrega a ele o tenant da requisição
public sealed class PooledTenantDbContextFactory(IDbContextFactory<PooledTenantDbContext> pool, ITenantProvider tenantProvider)
{
  public PooledTenantDbContext CreateDbContext()
  {
    var context = pool.CreateDbContext();

    context.TenantProvider = tenantProvider;

    return context;
  }
}

// Contexto com tenant que não informa o tenant pelo contexto: o interceptor o resolve no provedor de serviços
public class PlainTenantDbContext(DbContextOptions<PlainTenantDbContext> options) : DbContext(options)
{
  public DbSet<Ticket> Tickets => Set<Ticket>();
}

// Contexto com tenant que chama a sobrecarga sem o contexto, caso que a rede de proteção recusa
public class TenantWithoutContextDbContext(DbContextOptions<TenantWithoutContextDbContext> options) : DbContext(options)
{
  public DbSet<Project> Projects => Set<Project>();

  protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.ApplyTooarkConventions();
}

// Contexto com um filtro sem nome da aplicação numa entidade com tenant
public class TenantAnonymousFilterDbContext(DbContextOptions<TenantAnonymousFilterDbContext> options) : DbContext(options), ITenantDbContext
{
  public Guid? CurrentTenantId => null;

  public DbSet<Project> Projects => Set<Project>();

  protected override void OnModelCreating(ModelBuilder modelBuilder)
  {
    modelBuilder.Entity<Project>().HasQueryFilter(project => project.Active);

    modelBuilder.ApplyTooarkConventions(this);
  }
}

// Contexto com um filtro nomeado da aplicação numa entidade com tenant
public class TenantNamedFilterDbContext(DbContextOptions<TenantNamedFilterDbContext> options, ITenantProvider tenantProvider)
  : DbContext(options), ITenantDbContext
{
  public Guid? CurrentTenantId => tenantProvider.TenantId;

  public DbSet<Project> Projects => Set<Project>();

  protected override void OnModelCreating(ModelBuilder modelBuilder)
  {
    modelBuilder.Entity<Project>().HasQueryFilter("Active", project => project.Active);

    modelBuilder.ApplyTooarkConventions(this);
  }
}

// Contexto com um tipo com tenant abaixo de uma raiz sem tenant
public class TenantInvalidRootDbContext(DbContextOptions<TenantInvalidRootDbContext> options) : DbContext(options), ITenantDbContext
{
  public Guid? CurrentTenantId => null;

  protected override void OnModelCreating(ModelBuilder modelBuilder)
  {
    modelBuilder.Entity<Vehicle>();
    modelBuilder.Entity<Boat>();

    modelBuilder.ApplyTooarkConventions(this);
  }
}

// Contexto que tira o TenantId do modelo
public class TenantIgnoredPropertyDbContext(DbContextOptions<TenantIgnoredPropertyDbContext> options) : DbContext(options), ITenantDbContext
{
  public Guid? CurrentTenantId => null;

  protected override void OnModelCreating(ModelBuilder modelBuilder)
  {
    modelBuilder.Entity<Ticket>().Ignore(ticket => ticket.TenantId);

    modelBuilder.ApplyTooarkConventions(this);
  }
}

// Contexto com um índice da aplicação que começa pelo tenant, e com as convenções aplicadas duas vezes
public class TenantOwnIndexDbContext(DbContextOptions<TenantOwnIndexDbContext> options) : DbContext(options), ITenantDbContext
{
  public Guid? CurrentTenantId => null;

  protected override void OnModelCreating(ModelBuilder modelBuilder)
  {
    modelBuilder.Entity<Ticket>().HasIndex(ticket => new { ticket.TenantId, ticket.Title });
    modelBuilder.Entity<Project>();

    modelBuilder.ApplyTooarkConventions(this);
    modelBuilder.ApplyTooarkConventions(this);
  }
}

// Contexto com uma entidade com tenant sem chave
public class TenantKeylessDbContext(DbContextOptions<TenantKeylessDbContext> options, ITenantProvider tenantProvider)
  : DbContext(options), ITenantDbContext
{
  public Guid? CurrentTenantId => tenantProvider.TenantId;

  public DbSet<Ticket> Tickets => Set<Ticket>();

  protected override void OnModelCreating(ModelBuilder modelBuilder)
  {
    modelBuilder.Entity<Ticket>().HasNoKey();

    modelBuilder.ApplyTooarkConventions(this);
  }
}

// Contexto sem entidades com tenant que usa a sobrecarga com o contexto
public class NoTenantEntitiesDbContext(DbContextOptions<NoTenantEntitiesDbContext> options) : DbContext(options), ITenantDbContext
{
  public Guid? CurrentTenantId => null;

  public DbSet<Category> Categories => Set<Category>();

  public DbSet<Order> Orders => Set<Order>();

  protected override void OnModelCreating(ModelBuilder modelBuilder)
  {
    modelBuilder.Entity<Category>().HasQueryFilter(category => category.Active);
    modelBuilder.Entity<Order>(order =>
    {
      order.Ignore(o => o.Address);
      order.Ignore(o => o.Phones);
      order.Ignore(o => o.Items);
      order.Ignore(o => o.Logs);
      order.Ignore(o => o.Shipments);
    });

    modelBuilder.ApplyTooarkConventions(this);
  }
}
