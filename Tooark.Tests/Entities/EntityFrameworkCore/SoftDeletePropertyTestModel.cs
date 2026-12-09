using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using Tooark.Entities.EntityFrameworkCore.Extensions;
using Tooark.Entities.Interfaces;

namespace Tooark.Tests.Entities.EntityFrameworkCore;

// Implementação explícita da interface: o Entity Framework não mapeia o Deleted
public class ExplicitInvoice : ISoftDeletable
{
  public int Id { get; set; }

  public bool DeletedFlag { get; set; }

  bool ISoftDeletable.Deleted => DeletedFlag;
}

// Deleted tirado do modelo pelo [NotMapped]
public class NotMappedInvoice : ISoftDeletable
{
  public int Id { get; set; }

  [NotMapped]
  public bool Deleted { get; set; }
}

// Deleted só com getter calculado: o Entity Framework não acha campo de apoio e não o mapeia
public class ComputedInvoice : ISoftDeletable
{
  public int Id { get; set; }

  public bool DeletedFlag { get; set; }

  public bool Deleted => DeletedFlag;
}

// Implementação explícita com um Deleted público de outro tipo, a data da exclusão: mapeado, mas não como bool
public class TimestampInvoice : ISoftDeletable
{
  public int Id { get; set; }

  public DateTimeOffset? Deleted { get; set; }

  bool ISoftDeletable.Deleted => Deleted is not null;
}

// Implementação explícita com um campo Deleted mapeado: o mapeamento só pelo campo, sem propriedade, é aceito
public class FieldInvoice : ISoftDeletable
{
  // Escrito pelo Entity Framework, que só mapeia um campo sem propriedade quando o nome é o mesmo
#pragma warning disable CS0649, IDE1006
  private bool Deleted;
#pragma warning restore CS0649, IDE1006

  public int Id { get; set; }

  public string Number { get; set; } = string.Empty;

  public InvoiceStamp Stamp { get; set; } = new();

  bool ISoftDeletable.Deleted => Deleted;
}

// Parte (owned type) que implementa a interface sem o Deleted mapeado: segue o dono, como nas convenções
public class InvoiceStamp : ISoftDeletable
{
  public string Code { get; set; } = string.Empty;

  bool ISoftDeletable.Deleted => false;
}

// Modelos em que o Deleted de uma entidade com exclusão lógica fica fora do mapeamento
public static class UnmappedDeletedModel
{
  // Aplica ao modelo o caso informado
  public static void Configure(ModelBuilder modelBuilder, string scenario)
  {
    switch (scenario)
    {
      case "Explicit":
        modelBuilder.Entity<ExplicitInvoice>();
        break;

      case "NotMapped":
        modelBuilder.Entity<NotMappedInvoice>();
        break;

      case "Computed":
        modelBuilder.Entity<ComputedInvoice>();
        break;

      case "Shadow":
        modelBuilder.Entity<ExplicitInvoice>().Property<bool>("Deleted");
        break;

      case "OtherType":
        modelBuilder.Entity<TimestampInvoice>();
        break;

      case "IgnoredOnBase":
        modelBuilder.Entity<Category>().Ignore(category => category.Deleted);
        break;

      default:
        throw new ArgumentOutOfRangeException(nameof(scenario), scenario, null);
    }
  }

  // Mapeia a fatura com o Deleted só pelo campo e a parte sem o Deleted
  public static void ConfigureFieldInvoice(ModelBuilder modelBuilder) =>
    modelBuilder.Entity<FieldInvoice>(invoice =>
    {
      invoice.Property<bool>(nameof(ISoftDeletable.Deleted));
      invoice.OwnsOne(i => i.Stamp);
    });
}

// Contexto sem as convenções, como o da aplicação que usa só o interceptor, com as entidades sem o Deleted mapeado
public class UnmappedSoftDeleteDbContext(DbContextOptions<UnmappedSoftDeleteDbContext> options) : DbContext(options)
{
  public DbSet<ExplicitInvoice> ExplicitInvoices => Set<ExplicitInvoice>();

  public DbSet<NotMappedInvoice> NotMappedInvoices => Set<NotMappedInvoice>();

  public DbSet<ComputedInvoice> ComputedInvoices => Set<ComputedInvoice>();

  public DbSet<TimestampInvoice> TimestampInvoices => Set<TimestampInvoice>();

  public DbSet<Category> Categories => Set<Category>();

  public DbSet<FieldInvoice> FieldInvoices => Set<FieldInvoice>();

  protected override void OnModelCreating(ModelBuilder modelBuilder)
  {
    modelBuilder.Entity<Category>().Ignore(category => category.Deleted);
    UnmappedDeletedModel.ConfigureFieldInvoice(modelBuilder);
  }
}

// Contexto com as convenções e a fatura com o Deleted mapeado só pelo campo
public class FieldSoftDeleteDbContext(DbContextOptions<FieldSoftDeleteDbContext> options) : DbContext(options)
{
  public DbSet<FieldInvoice> FieldInvoices => Set<FieldInvoice>();

  protected override void OnModelCreating(ModelBuilder modelBuilder)
  {
    UnmappedDeletedModel.ConfigureFieldInvoice(modelBuilder);
    modelBuilder.ApplyTooarkConventions();
  }
}
