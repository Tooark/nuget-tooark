using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Tooark.Entities;
using Tooark.Entities.EntityFrameworkCore.Extensions;

namespace Tooark.Tests.Entities.EntityFrameworkCore;

public class SoftDeleteOneToOneTests : EntityFrameworkCoreTestBase
{
  // Testa se o Remove do dependente de um para um é uma exclusão lógica, sem tocar no principal nem no que depende dele
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task Remove_ShouldSoftDelete_WhenDependentIsOneToOne(bool async)
  {
    // Arrange
    var (connection, provider) = await SeedAsync();

    // Act
    var context = NewTravelContext(connection, provider);
    context.Remove((await context.Travelers.Include(t => t.Passport).SingleAsync(Token)).Passport!);
    await SaveAsync(context, async);

    // Assert
    var verification = NewTravelContext(connection, provider);
    var passport = await verification.Passports.IgnoreQueryFilters().SingleAsync(Token);

    Assert.True(passport.Deleted);
    Assert.Equal(UserId, passport.DeletedById);
    Assert.Equal(1, await verification.Visas.CountAsync(Token));
    Assert.False((await verification.Travelers.SingleAsync(Token)).Deleted);
  }

  // Fixa o que acontece hoje quando a navegação do principal é anulada, sozinha ou junto com o pedido de exclusão: a linha
  // ativa é apagada de verdade, e a cascata do banco leva o que dependia dela. O README avisa
  [Theory]
  [InlineData(Unlink.Null, false)]
  [InlineData(Unlink.Null, true)]
  [InlineData(Unlink.RemoveAndNull, false)]
  [InlineData(Unlink.RemoveAndNull, true)]
  [InlineData(Unlink.SetDeletedAndNull, false)]
  [InlineData(Unlink.SetDeletedAndNull, true)]
  public async Task NullNavigation_ShouldReallyDeleteActiveDependent_WhenRelationshipIsOneToOne(Unlink unlink, bool async)
  {
    // Arrange
    var (connection, provider) = await SeedAsync();

    // Act
    var context = NewTravelContext(connection, provider);
    await UnlinkAsync(context, unlink);
    await SaveAsync(context, async);

    // Assert
    var verification = NewTravelContext(connection, provider);

    Assert.Equal(0, await verification.Passports.IgnoreQueryFilters().CountAsync(Token));
    Assert.Equal(0, await verification.Visas.IgnoreQueryFilters().CountAsync(Token));
    Assert.False((await verification.Travelers.SingleAsync(Token)).Deleted);
  }

  // Testa se, com os órfãos desligados no contexto, o Entity Framework recusa a gravação e a linha fica
  [Theory]
  [InlineData(Unlink.Null)]
  [InlineData(Unlink.RemoveAndNull)]
  [InlineData(Unlink.SetDeletedAndNull)]
  public async Task NullNavigation_ShouldThrowAndKeepTheRow_WhenDeleteOrphansTimingIsNever(Unlink unlink)
  {
    // Arrange
    var (connection, provider) = await SeedAsync();

    // Act
    var context = NewTravelContext(connection, provider);
    context.ChangeTracker.DeleteOrphansTiming = CascadeTiming.Never;
    await UnlinkAsync(context, unlink);

    await Assert.ThrowsAsync<InvalidOperationException>(() => context.SaveChangesAsync(Token));

    // Assert
    Assert.False((await NewTravelContext(connection, provider).Passports.SingleAsync(Token)).Deleted);
  }

  // Testa o aviso do README sobre ler os excluídos: rastreados junto com o ativo, eles o desligam do principal, e a
  // gravação seguinte o exclui
  [Theory]
  [InlineData(false, 1)]
  [InlineData(true, 0)]
  public async Task ReadDeleted_ShouldOnlyKeepTheActiveDependent_WhenItIsNotTracked(bool tracked, int expected)
  {
    // Arrange
    var (connection, provider) = await SeedAsync(filtered: true);

    var swap = NewTravelContext(connection, provider, filtered: true);
    (await swap.Travelers.Include(t => t.Passport).SingleAsync(Token)).Passport = new Passport { Number = "B-2" };
    await swap.SaveChangesAsync(Token);

    // Act
    var context = NewTravelContext(connection, provider, filtered: true);
    await context.Travelers.Include(t => t.Passport).SingleAsync(Token);

    var deleted = context.Passports.IgnoreQueryFilters().Where(p => p.Deleted);
    await (tracked ? deleted : deleted.AsNoTracking()).SingleAsync(Token);
    await context.SaveChangesAsync(Token);

    // Assert
    var verification = NewTravelContext(connection, provider, filtered: true);

    Assert.Equal(expected, await verification.Passports.CountAsync(Token));
    Assert.Equal(2, await verification.Passports.IgnoreQueryFilters().CountAsync(Token));
  }

  // Testa se o índice único que o Entity Framework cria recusa o substituto, e se o dependente antigo continua ativo
  [Fact]
  public async Task Replace_ShouldFailAndKeepTheActiveDependent_WhenIndexIsNotFiltered()
  {
    // Arrange
    var (connection, provider) = await SeedAsync();

    // Act
    var context = NewTravelContext(connection, provider);
    (await context.Travelers.Include(t => t.Passport).SingleAsync(Token)).Passport = new Passport { Number = "B-2" };

    await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync(Token));

    // Assert
    var passport = await NewTravelContext(connection, provider).Passports.IgnoreQueryFilters().SingleAsync(Token);

    Assert.Equal("A-1", passport.Number);
    Assert.False(passport.Deleted);
  }

  // Testa a receita do README: com o índice filtrado, o dependente antigo é excluído logicamente e o novo entra, na mesma
  // gravação ou em uma gravação depois da exclusão
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task Replace_ShouldSoftDeleteTheOldAndInsertTheNew_WhenIndexIsFiltered(bool removeFirst)
  {
    // Arrange
    var (connection, provider) = await SeedAsync(filtered: true);

    if (removeFirst)
    {
      var removal = NewTravelContext(connection, provider, filtered: true);
      removal.Remove(await removal.Passports.SingleAsync(Token));
      await removal.SaveChangesAsync(Token);
    }

    // Act
    var context = NewTravelContext(connection, provider, filtered: true);
    (await context.Travelers.Include(t => t.Passport).SingleAsync(Token)).Passport = new Passport { Number = "B-2" };
    await context.SaveChangesAsync(Token);

    // Assert
    var verification = NewTravelContext(connection, provider, filtered: true);

    Assert.Equal("B-2", (await verification.Travelers.Include(t => t.Passport).SingleAsync(Token)).Passport!.Number);
    Assert.True((await verification.Passports.IgnoreQueryFilters().SingleAsync(p => p.Number == "A-1", Token)).Deleted);
  }

  // Testa o aviso do README sobre a troca em duas gravações do mesmo contexto: a linha que a primeira excluiu logicamente é
  // apagada de verdade pela segunda, com o que dependia dela, qualquer que seja o índice
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task Replace_ShouldReallyDeleteTheOld_WhenTheSameContextHadSoftDeletedIt(bool filtered)
  {
    // Arrange
    var (connection, provider) = await SeedAsync(filtered);

    // Act
    var context = NewTravelContext(connection, provider, filtered);
    var traveler = await context.Travelers.Include(t => t.Passport).SingleAsync(Token);
    context.Remove(traveler.Passport!);
    await context.SaveChangesAsync(Token);

    traveler.Passport = new Passport { Number = "B-2" };
    await context.SaveChangesAsync(Token);

    // Assert
    var verification = NewTravelContext(connection, provider, filtered);

    Assert.Equal("B-2", (await verification.Passports.IgnoreQueryFilters().SingleAsync(Token)).Number);
    Assert.Equal(0, await verification.Visas.IgnoreQueryFilters().CountAsync(Token));
  }

  // Testa o que o README diz sobre passar o dependente a outro principal: pela navegação ou pela chave, ele chega ativo. Com
  // a navegação antiga anulada na mesma gravação, o Entity Framework o mantém marcado para remoção, e ele chega excluído
  [Theory]
  [InlineData(Move.Navigation, false)]
  [InlineData(Move.ForeignKey, false)]
  [InlineData(Move.NullAndNavigation, true)]
  public async Task Move_ShouldKeepTheDependentActive_UnlessTheOldNavigationIsCleared(Move move, bool deleted)
  {
    // Arrange
    var (connection, provider) = await SeedAsync();

    var seed = NewTravelContext(connection, provider);
    var other = new Traveler();
    seed.Travelers.Add(other);
    await seed.SaveChangesAsync(Token);

    // Act
    var context = NewTravelContext(connection, provider);
    var travelers = await context.Travelers.Include(t => t.Passport).ToListAsync(Token);
    var source = travelers.Single(t => t.Passport is not null);
    var target = travelers.Single(t => t.Id == other.Id);
    var passport = source.Passport!;

    switch (move)
    {
      case Move.Navigation:
        target.Passport = passport;
        break;

      case Move.ForeignKey:
        passport.TravelerId = target.Id;
        break;

      case Move.NullAndNavigation:
        source.Passport = null;
        target.Passport = passport;
        break;
    }

    await context.SaveChangesAsync(Token);

    // Assert
    var saved = await NewTravelContext(connection, provider).Passports.IgnoreQueryFilters().SingleAsync(Token);

    Assert.Equal((other.Id, deleted), (saved.TravelerId, saved.Deleted));
  }

  // Testa a receita do README para o principal que já tem dependente: com o índice filtrado, o que sai é excluído em uma
  // gravação, e o que entra muda na seguinte, em outro contexto, qualquer que seja a ordem das chaves
  [Theory]
  [InlineData("A-1", "B-2")]
  [InlineData("B-2", "A-1")]
  public async Task Move_ShouldReplaceTheDependent_WhenTheOldOneWasRemovedInAnotherContext(string leaving, string coming)
  {
    // Arrange
    var (connection, provider) = await SeedAsync(filtered: true);

    var seed = NewTravelContext(connection, provider, filtered: true);
    seed.Travelers.Add(new Traveler { Passport = new Passport { Number = "B-2" } });
    await seed.SaveChangesAsync(Token);

    // Act
    var removal = NewTravelContext(connection, provider, filtered: true);
    var removed = await removal.Passports.SingleAsync(p => p.Number == leaving, Token);
    removal.Remove(removed);
    await removal.SaveChangesAsync(Token);

    var context = NewTravelContext(connection, provider, filtered: true);
    var target = await context.Travelers.Include(t => t.Passport).SingleAsync(t => t.Id == removed.TravelerId, Token);
    target.Passport = (await context.Travelers.Include(t => t.Passport).SingleAsync(t => t.Id != target.Id, Token)).Passport;
    await context.SaveChangesAsync(Token);

    // Assert
    var passports = await NewTravelContext(connection, provider, filtered: true).Passports.IgnoreQueryFilters().ToListAsync(Token);

    Assert.Equal(2, passports.Count);
    Assert.All(passports, passport => Assert.Equal(target.Id, passport.TravelerId));
    Assert.False(passports.Single(passport => passport.Number == coming).Deleted);
    Assert.True(passports.Single(passport => passport.Number == leaving).Deleted);
  }

  // Desliga o passaporte do viajante, sozinho ou junto com o pedido de exclusão dele
  private static async Task UnlinkAsync(TravelDbContext context, Unlink unlink)
  {
    var traveler = await context.Travelers.IgnoreQueryFilters().Include(t => t.Passport).SingleAsync(Token);

    switch (unlink)
    {
      case Unlink.RemoveAndNull:
        context.Remove(traveler.Passport!);
        break;

      case Unlink.SetDeletedAndNull:
        traveler.Passport!.SetDeleted(UserId);
        break;
    }

    traveler.Passport = null;
  }

  // Grava um viajante com um passaporte ativo, que tem um visto
  private async Task<(SqliteConnection Connection, IServiceProvider Provider)> SeedAsync(bool filtered = false)
  {
    var connection = OpenConnection();
    var provider = BuildInterceptorProvider();

    var seed = NewTravelContext(connection, provider, filtered);
    seed.Travelers.Add(new Traveler { Passport = new Passport { Number = "A-1", Visas = [new Visa()] } });
    await seed.SaveChangesAsync(Token);

    return (connection, provider);
  }

  // Abre um contexto de viagem no banco informado, com o índice único filtrado ou com o que o Entity Framework cria
  private TravelDbContext NewTravelContext(SqliteConnection connection, IServiceProvider provider, bool filtered = false) =>
    filtered
      ? NewStandaloneContext<FilteredTravelDbContext>(options => new FilteredTravelDbContext(options), connection, provider)
      : NewStandaloneContext<PlainTravelDbContext>(options => new PlainTravelDbContext(options), connection, provider);

  // Formas de passar o dependente a outro principal
  public enum Move
  {
    Navigation,
    ForeignKey,
    NullAndNavigation
  }

  // Formas de desligar o dependente do principal
  public enum Unlink
  {
    Null,
    RemoveAndNull,
    SetDeletedAndNull
  }
}

// Principal de uma relação de um para um
public class Traveler : AuditableEntity
{
  public Passport? Passport { get; set; }
}

// Dependente da relação de um para um, com exclusão lógica
public class Passport : AuditableEntity
{
  public Guid TravelerId { get; set; }

  public Traveler? Traveler { get; set; }

  public string Number { get; set; } = string.Empty;

  public List<Visa> Visas { get; set; } = [];
}

// Dependente do dependente, que a cascata do banco alcança quando o do meio é apagado
public class Visa : SoftDeletableEntity
{
  public Guid PassportId { get; set; }
}

// Contexto com a relação de um para um
public abstract class TravelDbContext(DbContextOptions options) : DbContext(options)
{
  public DbSet<Traveler> Travelers => Set<Traveler>();

  public DbSet<Passport> Passports => Set<Passport>();

  public DbSet<Visa> Visas => Set<Visa>();

  protected override void OnModelCreating(ModelBuilder modelBuilder)
  {
    modelBuilder.Entity<Traveler>().HasOne(t => t.Passport).WithOne(p => p.Traveler).HasForeignKey<Passport>(p => p.TravelerId);

    modelBuilder.ApplyTooarkConventions();
  }
}

// Com o índice único que o Entity Framework cria sozinho
public class PlainTravelDbContext(DbContextOptions<PlainTravelDbContext> options) : TravelDbContext(options);

// Com o índice único filtrado do README
public class FilteredTravelDbContext(DbContextOptions<FilteredTravelDbContext> options) : TravelDbContext(options)
{
  protected override void OnModelCreating(ModelBuilder modelBuilder)
  {
    modelBuilder.Entity<Passport>().HasIndex(p => p.TravelerId).IsUnique().HasFilter("deleted = 0");

    base.OnModelCreating(modelBuilder);
  }
}
