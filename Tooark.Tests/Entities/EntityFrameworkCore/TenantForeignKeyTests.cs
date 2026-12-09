using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Tooark.Entities.EntityFrameworkCore.Extensions;
using Tooark.Entities.EntityFrameworkCore.Options;
using Tooark.Exceptions;

namespace Tooark.Tests.Entities.EntityFrameworkCore;

// Tenant nas chaves estrangeiras (EntityConventionOptions.TenantForeignKeys): o modelo convertido, as relações que não
// podem ser convertidas e o banco recusando a referência a uma linha de outro tenant
public class TenantForeignKeyTests : TenantTestBase
{
  #region Helpers

  // Pasta e memorando: autorreferência opcional na pasta e chave estrangeira opcional do memorando para a pasta
  private static void FoldersAndMemos(ModelBuilder modelBuilder)
  {
    modelBuilder.Entity<Folder>();
    modelBuilder.Entity<Memo>();
  }

  // Monta as opções de um contexto de cenário sobre a conexão informada
  private static DbContextOptions<TenantForeignKeyDbContext> ScenarioOptions(SqliteConnection connection, IServiceProvider? interceptor)
  {
    var builder = new DbContextOptionsBuilder<TenantForeignKeyDbContext>()
      .UseSqlite(connection)
      .ReplaceService<IModelCacheKeyFactory, ScenarioModelCacheKeyFactory>();

    if (interceptor is not null)
    {
      builder.AddTooarkInterceptors(interceptor);
    }

    return builder.Options;
  }

  // Liga o tenant nas chaves estrangeiras
  private static readonly Action<EntityConventionOptions> On = options => options.TenantForeignKeys = true;

  // Abre contextos de um cenário sobre o mesmo banco, com o interceptor e o tenant informado
  private Func<Guid?, TenantForeignKeyDbContext> Scenario(string name, Action<ModelBuilder> configure)
  {
    var interceptor = BuildInterceptorProvider();
    var connection = OpenConnection();

    return tenant =>
    {
      var context = Track(new TenantForeignKeyDbContext(
        ScenarioOptions(connection, interceptor), new TestTenantProvider(tenant), name, configure, On));

      context.Database.EnsureCreated();

      return context;
    };
  }

  // Monta só o modelo de um cenário, sem criar as tabelas; sem as opções, usa a sobrecarga sem opções
  private IModel Model(string name, Action<ModelBuilder> configure, Action<EntityConventionOptions>? conventions) =>
    Track(new TenantForeignKeyDbContext(
      ScenarioOptions(OpenConnection(), null), new TestTenantProvider(null), name, configure, conventions)).Model;

  // Monta só o modelo de um cenário com o tenant nas chaves estrangeiras
  private IModel Model(string name, Action<ModelBuilder> configure) => Model(name, configure, On);

  // Devolve a chave estrangeira da dependente para o principal
  private static IForeignKey ForeignKey<TDependent, TPrincipal>(IModel model) =>
    model.FindEntityType(typeof(TDependent))!.GetForeignKeys().Single(foreignKey => foreignKey.PrincipalEntityType.ClrType == typeof(TPrincipal));

  // Devolve os nomes das propriedades
  private static string[] Names(IEnumerable<IReadOnlyProperty> properties) => [.. properties.Select(property => property.Name)];

  // Grava uma pasta no tenant informado, pelo caminho normal
  private static async Task<Folder> SaveFolderAsync(TenantForeignKeyDbContext context, string name)
  {
    var folder = new Folder { Name = name };

    context.Set<Folder>().Add(folder);
    await context.SaveChangesAsync(Token);

    return folder;
  }

  // Monta o cenário de projeto e etapa com o comportamento de exclusão informado e grava um projeto com uma etapa
  private async Task<Func<Guid?, TenantForeignKeyDbContext>> ProjectWithStageAsync(string name, DeleteBehavior behavior)
  {
    var open = Scenario(name, modelBuilder =>
      modelBuilder.Entity<Stage>().HasOne(stage => stage.Project).WithMany().OnDelete(behavior));

    var context = open(TenantA);

    context.Set<Stage>().Add(new Stage { Project = new Project { Name = "P" }, Title = "S" });
    await context.SaveChangesAsync(Token);

    return open;
  }

  #endregion

  #region Argumentos

  // Testa que a sobrecarga com opções recusa o construtor do modelo, o contexto e a ação nulos
  [Fact]
  public void ApplyTooarkConventions_WithOptions_ShouldRejectNullArguments()
  {
    // Arrange
    var context = Track(new TenantForeignKeyDbContext(
      ScenarioOptions(OpenConnection(), null), new TestTenantProvider(null), "argumentos", FoldersAndMemos, On));

    // Act & Assert
    Assert.Throws<ArgumentNullException>("modelBuilder", () => ModelBuilderExtensions.ApplyTooarkConventions(null!, context, _ => { }));
    Assert.Throws<ArgumentNullException>("context", () => new ModelBuilder().ApplyTooarkConventions<TenantForeignKeyDbContext>(null!, _ => { }));
    Assert.Throws<ArgumentNullException>("configure", () => new ModelBuilder().ApplyTooarkConventions(context, null!));
  }

  #endregion

  #region Modelo

  // Testa que, com a opção desligada, a chave estrangeira entre entidades com tenant fica como a aplicação declarou
  [Fact]
  public void Model_WithOptionOff_ShouldKeepForeignKeyAsDeclared()
  {
    // Arrange & Act
    var model = Model("desligada", FoldersAndMemos, null);
    var foreignKey = ForeignKey<Memo, Folder>(model);
    var folder = model.FindEntityType(typeof(Folder))!;

    // Assert
    Assert.Equal(["FolderId"], Names(foreignKey.Properties));
    Assert.Equal(["Id"], Names(foreignKey.PrincipalKey.Properties));
    Assert.Single(folder.GetKeys());
    Assert.Contains(folder.GetIndexes(), index => Names(index.Properties).SequenceEqual(["TenantId"]));
  }

  // Testa que a opção desligada pela ação, o padrão, dá o mesmo modelo da sobrecarga sem opções
  [Fact]
  public void Model_WithOptionSetToFalse_ShouldKeepForeignKeyAsDeclared()
  {
    // Arrange & Act
    var model = Model("falso", FoldersAndMemos, options => Assert.False(options.TenantForeignKeys));
    var foreignKey = ForeignKey<Memo, Folder>(model);

    // Assert
    Assert.Equal(["FolderId"], Names(foreignKey.Properties));
    Assert.Single(model.FindEntityType(typeof(Folder))!.GetKeys());
  }

  // Testa que a chave estrangeira passa a incluir o tenant dos dois lados e mantém navegação, obrigatoriedade e
  // comportamento de exclusão
  [Fact]
  public void Model_WithOptionOn_ShouldComposeForeignKeyWithTenant()
  {
    // Arrange & Act
    var model = Model("composta", FoldersAndMemos);
    var foreignKey = ForeignKey<Memo, Folder>(model);

    // Assert
    Assert.Equal(["TenantId", "FolderId"], Names(foreignKey.Properties));
    Assert.Equal(["TenantId", "Id"], Names(foreignKey.PrincipalKey.Properties));
    Assert.Equal(nameof(Memo.Folder), foreignKey.DependentToPrincipal!.Name);
    Assert.False(foreignKey.IsRequired);
    Assert.Equal(DeleteBehavior.ClientSetNull, foreignKey.DeleteBehavior);
  }

  // Testa que a autorreferência e a outra chave para a mesma pasta usam a mesma chave alternativa, e que o índice da
  // convenção no tenant sai do principal e da dependente
  [Fact]
  public void Model_WithOptionOn_ShouldShareAlternateKeyAndDropConventionIndex()
  {
    // Arrange & Act
    var model = Model("indice", FoldersAndMemos);
    var folder = model.FindEntityType(typeof(Folder))!;
    var memo = model.FindEntityType(typeof(Memo))!;

    // Assert
    Assert.Equal(["TenantId", "ParentId"], Names(ForeignKey<Folder, Folder>(model).Properties));
    Assert.Same(ForeignKey<Folder, Folder>(model).PrincipalKey, ForeignKey<Memo, Folder>(model).PrincipalKey);
    Assert.Equal(2, folder.GetKeys().Count());
    Assert.DoesNotContain(folder.GetIndexes(), index => Names(index.Properties).SequenceEqual(["TenantId"]));
    Assert.DoesNotContain(memo.GetIndexes(), index => Names(index.Properties).SequenceEqual(["TenantId"]));
  }

  // Testa que a referência a uma entidade sem tenant fica como está, e que o índice da convenção continua onde nenhuma
  // chave nem outro índice começa pelo tenant
  [Fact]
  public void Model_WithOptionOn_ShouldKeepForeignKeyToGlobalEntity()
  {
    // Arrange & Act
    var model = Model("global", modelBuilder => modelBuilder.Entity<Customer>());
    var foreignKey = ForeignKey<Customer, Country>(model);
    var customer = model.FindEntityType(typeof(Customer))!;

    // Assert
    Assert.Equal(["CountryId"], Names(foreignKey.Properties));
    Assert.Single(model.FindEntityType(typeof(Country))!.GetKeys());
    Assert.Contains(customer.GetIndexes(), index => Names(index.Properties).SequenceEqual(["TenantId"]));
  }

  // Testa que o índice declarado pela aplicação no tenant fica no modelo
  [Fact]
  public void Model_WithOptionOn_ShouldKeepIndexDeclaredByApplication()
  {
    // Arrange & Act
    var model = Model("indice-da-aplicacao", modelBuilder =>
    {
      FoldersAndMemos(modelBuilder);
      modelBuilder.Entity<Folder>().HasIndex(folder => folder.TenantId);
    });

    // Assert
    Assert.Contains(model.FindEntityType(typeof(Folder))!.GetIndexes(), index => Names(index.Properties).SequenceEqual(["TenantId"]));
  }

  // Testa que a chave estrangeira para uma chave alternativa passa a apontar para o tenant e essa chave, e que a chave
  // alternativa declarada pela aplicação continua no modelo (o código segue único entre todos os tenants)
  [Fact]
  public void Model_WithOptionOn_ShouldComposeForeignKeyToAlternateKey()
  {
    // Arrange & Act
    var model = Model("chave-alternativa", modelBuilder =>
      modelBuilder.Entity<Purchase>()
        .HasOne(purchase => purchase.Customer)
        .WithMany()
        .HasForeignKey(purchase => purchase.CustomerCode)
        .HasPrincipalKey(customer => customer.Code));

    var foreignKey = ForeignKey<Purchase, Customer>(model);

    // Assert
    Assert.Equal(["TenantId", "CustomerCode"], Names(foreignKey.Properties));
    Assert.Equal(["TenantId", "Code"], Names(foreignKey.PrincipalKey.Properties));
    Assert.Equal(
      ["Code", "Id", "TenantId,Code"],
      model.FindEntityType(typeof(Customer))!.GetKeys().Select(key => string.Join(",", Names(key.Properties))).Order());
  }

  // Testa a relação um-para-um, a chave estrangeira na sombra, a relação sem navegação e a chave no tipo derivado
  [Fact]
  public void Model_WithOptionOn_ShouldComposeEveryShapeOfRelationship()
  {
    // Arrange & Act
    var model = Model("formas", modelBuilder =>
    {
      modelBuilder.Entity<Profile>().HasOne(profile => profile.Folder).WithOne().HasForeignKey<Profile>(profile => profile.FolderId);
      modelBuilder.Entity<Clip>();
      modelBuilder.Entity<Receipt>().HasOne<Folder>().WithMany().HasForeignKey(receipt => receipt.FolderId);
      modelBuilder.Entity<Paper>();
      modelBuilder.Entity<Bill>();
    });

    var oneToOne = ForeignKey<Profile, Folder>(model);
    var shadow = ForeignKey<Clip, Folder>(model);

    // Assert
    Assert.Equal(["TenantId", "FolderId"], Names(oneToOne.Properties));
    Assert.True(oneToOne.IsUnique);
    Assert.Equal(["TenantId", "FolderId"], Names(shadow.Properties));
    Assert.True(shadow.Properties[1].IsShadowProperty());
    Assert.Equal(["TenantId", "FolderId"], Names(ForeignKey<Receipt, Folder>(model).Properties));
    Assert.Equal(["TenantId", "FolderId"], Names(ForeignKey<Bill, Folder>(model).Properties));
  }

  // Testa que as duas chaves estrangeiras da entidade de junção com tenant passam a incluir o tenant
  [Fact]
  public void Model_WithOptionOn_ShouldComposeJoinEntityWithTenant()
  {
    // Arrange & Act
    var model = Model("juncao-com-tenant", modelBuilder =>
      modelBuilder.Entity<Board>()
        .HasMany(board => board.Labels)
        .WithMany(label => label.Boards)
        .UsingEntity<BoardLabel>(
          right => right.HasOne<Label>().WithMany().HasForeignKey(join => join.LabelId),
          left => left.HasOne<Board>().WithMany().HasForeignKey(join => join.BoardId),
          join => join.HasKey(item => new { item.BoardId, item.LabelId })));

    // Assert
    Assert.Equal(["TenantId", "BoardId"], Names(ForeignKey<BoardLabel, Board>(model).Properties));
    Assert.Equal(["TenantId", "LabelId"], Names(ForeignKey<BoardLabel, Label>(model).Properties));
  }

  // Testa que a chave já composta pela aplicação fica como está, sem uma segunda chave alternativa
  [Fact]
  public void Model_WithOptionOn_ShouldKeepCompositeForeignKeyDeclaredByApplication()
  {
    // Arrange & Act
    var model = Model("ja-composta", modelBuilder =>
    {
      modelBuilder.Entity<Folder>();
      modelBuilder.Entity<Memo>()
        .HasOne(memo => memo.Folder)
        .WithMany()
        .HasForeignKey(memo => new { memo.TenantId, memo.FolderId })
        .HasPrincipalKey(folder => new { folder.TenantId, folder.Id });
    });

    // Assert
    Assert.Equal(["TenantId", "FolderId"], Names(ForeignKey<Memo, Folder>(model).Properties));
    Assert.Equal(2, model.FindEntityType(typeof(Folder))!.GetKeys().Count());
  }

  // Testa que a dependente sem chave, que não grava, e o tipo owned sem referência ficam fora da conversão
  [Fact]
  public void Model_WithOptionOn_ShouldSkipKeylessDependentAndOwnership()
  {
    // Arrange & Act
    var model = Model("sem-chave-e-owned", modelBuilder =>
    {
      modelBuilder.Entity<FolderView>().HasNoKey().ToView("FolderViews");
      modelBuilder.Entity<Drawer>().OwnsOne(drawer => drawer.Label, label => label.Ignore(item => item.Folder));
    });

    // Assert
    Assert.Equal(["FolderId"], Names(ForeignKey<FolderView, Folder>(model).Properties));
    Assert.True(model.FindEntityType(typeof(DrawerLabel))!.FindOwnership()!.IsOwnership);
  }

  // Testa que a entidade sem tenant que referencia uma com tenant faz a montagem falhar
  [Fact]
  public void Model_WithOptionOn_ShouldRejectEntityWithoutTenant()
  {
    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => Model("sem-tenant", modelBuilder => modelBuilder.Entity<Remark>()));

    // Assert
    Assert.Equal("Entities.Conventions.TenantForeignKeyWithoutTenant;Remark;Memo", exception.Message);
  }

  // Testa que a junção implícita da relação muitos-para-muitos, sem tenant, faz a montagem falhar
  [Fact]
  public void Model_WithOptionOn_ShouldRejectImplicitJoinTable()
  {
    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() =>
      Model("juncao-implicita", modelBuilder => modelBuilder.Entity<Board>().HasMany(board => board.Labels).WithMany(label => label.Boards)));

    // Assert
    Assert.StartsWith("Entities.Conventions.TenantForeignKeyWithoutTenant;BoardLabel (Dictionary<string, object>);", exception.Message);
  }

  // Testa que o tipo owned que referencia uma entidade com tenant faz a montagem falhar
  [Fact]
  public void Model_WithOptionOn_ShouldRejectOwnedTypeReferencingTenantEntity()
  {
    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() =>
      Model("owned-com-referencia", modelBuilder => modelBuilder.Entity<Drawer>().OwnsOne(drawer => drawer.Label)));

    // Assert
    Assert.Equal("Entities.Conventions.TenantForeignKeyWithoutTenant;DrawerLabel;Folder", exception.Message);
  }

  // Testa que a exclusão que anula a chave no banco faz a montagem falhar, porque anularia também o tenant
  [Fact]
  public void Model_WithOptionOn_ShouldRejectSetNull()
  {
    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => Model("set-null", modelBuilder =>
    {
      modelBuilder.Entity<Folder>();
      modelBuilder.Entity<Memo>().HasOne(memo => memo.Folder).WithMany().OnDelete(DeleteBehavior.SetNull);
    }));

    // Assert
    Assert.Equal("Entities.Conventions.TenantForeignKeySetNull;Memo;Folder", exception.Message);
  }

  // Testa que o tenant em posições diferentes nos dois lados faz a montagem falhar
  [Fact]
  public void Model_WithOptionOn_ShouldRejectTenantInAnotherPosition()
  {
    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => Model("outra-posicao", modelBuilder =>
    {
      modelBuilder.Entity<Folder>();
      modelBuilder.Entity<Memo>()
        .HasOne(memo => memo.Folder)
        .WithMany()
        .HasForeignKey(memo => new { memo.TenantId, memo.FolderId })
        .HasPrincipalKey(folder => new { folder.Id, folder.TenantId });
    }));

    // Assert
    Assert.Equal("Entities.Conventions.TenantForeignKeyNotSupported;Memo;Folder", exception.Message);
  }

  // Testa que o tenant só na chave do principal faz a montagem falhar
  [Fact]
  public void Model_WithOptionOn_ShouldRejectTenantOnlyInPrincipalKey()
  {
    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => Model("so-no-principal", modelBuilder =>
    {
      modelBuilder.Entity<Receipt>().Property<Guid>("OwnerTenant");
      modelBuilder.Entity<Receipt>()
        .HasOne<Folder>()
        .WithMany()
        .HasForeignKey("OwnerTenant", nameof(Receipt.FolderId))
        .HasPrincipalKey(folder => new { folder.TenantId, folder.Id });
    }));

    // Assert
    Assert.Equal("Entities.Conventions.TenantForeignKeyNotSupported;Receipt;Folder", exception.Message);
  }

  #endregion

  #region Gravação

  // Testa que o banco recusa a referência, pelo identificador, a uma linha de outro tenant
  [Fact]
  public async Task Save_ForeignKeyToRowOfAnotherTenant_ShouldFailInDatabase()
  {
    // Arrange
    var open = Scenario("id-de-outro-tenant", FoldersAndMemos);
    var folderOfA = await SaveFolderAsync(open(TenantA), "A");
    var contextB = open(TenantB);

    contextB.Set<Memo>().Add(new Memo { FolderId = folderOfA.Id, Text = "B" });

    // Act
    var exception = await Assert.ThrowsAsync<DbUpdateException>(() => contextB.SaveChangesAsync(Token));

    // Assert
    Assert.Contains("FOREIGN KEY", exception.InnerException!.Message);
    Assert.Empty(await open(TenantB).Set<Memo>().ToListAsync(Token));
  }

  // Testa que a referência a uma linha do mesmo tenant é gravada e carregada pela navegação
  [Fact]
  public async Task Save_ForeignKeyToRowOfSameTenant_ShouldWork()
  {
    // Arrange
    var open = Scenario("id-do-mesmo-tenant", FoldersAndMemos);
    var folder = await SaveFolderAsync(open(TenantA), "A");
    var context = open(TenantA);

    context.Set<Memo>().Add(new Memo { FolderId = folder.Id, Text = "A" });

    // Act
    await context.SaveChangesAsync(Token);

    // Assert
    var stored = await open(TenantA).Set<Memo>().Include(memo => memo.Folder).SingleAsync(Token);

    Assert.Equal(TenantA, stored.TenantId);
    Assert.Equal("A", stored.Folder!.Name);
  }

  // Testa que a navegação para a linha de outro tenant, carregada sem o filtro, copia o tenant dela e o interceptor
  // recusa a inclusão
  [Fact]
  public async Task Save_NavigationToRowOfAnotherTenant_ShouldFailWithMismatch()
  {
    // Arrange
    var open = Scenario("navegacao-na-inclusao", FoldersAndMemos);
    var folderOfA = await SaveFolderAsync(open(TenantA), "A");
    var contextB = open(TenantB);
    var loaded = await contextB.Set<Folder>().IgnoreQueryFilters(TenantFilter).SingleAsync(folder => folder.Id == folderOfA.Id, Token);

    contextB.Set<Memo>().Add(new Memo { Folder = loaded, Text = "B" });

    // Act
    var exception = await Assert.ThrowsAsync<InternalServerErrorException>(() => contextB.SaveChangesAsync(Token));

    // Assert
    Assert.Equal("Entities.Tenant.Mismatch;Memo", exception.Message);
  }

  // Testa que apontar uma linha já gravada para a de outro tenant troca o tenant dela, e o interceptor recusa
  [Fact]
  public async Task Save_NavigationReassignedToRowOfAnotherTenant_ShouldFailWithChanged()
  {
    // Arrange
    var open = Scenario("navegacao-na-alteracao", FoldersAndMemos);
    var folderOfA = await SaveFolderAsync(open(TenantA), "A");
    var contextB = open(TenantB);

    contextB.Set<Memo>().Add(new Memo { Text = "B" });
    await contextB.SaveChangesAsync(Token);

    var contextMove = open(TenantB);
    var memo = await contextMove.Set<Memo>().SingleAsync(Token);

    memo.Folder = await contextMove.Set<Folder>().IgnoreQueryFilters(TenantFilter).SingleAsync(folder => folder.Id == folderOfA.Id, Token);

    // Act
    var exception = await Assert.ThrowsAsync<InternalServerErrorException>(() => contextMove.SaveChangesAsync(Token));

    // Assert
    Assert.Equal("Entities.Tenant.Changed;Memo", exception.Message);
  }

  // Testa que a pasta e a subpasta novas, ligadas pela navegação e sem tenant informado, recebem o tenant corrente
  [Fact]
  public async Task Save_SelfReferenceAddedTogether_ShouldStampBoth()
  {
    // Arrange
    var open = Scenario("autorreferencia", FoldersAndMemos);
    var context = open(TenantA);
    var root = new Folder { Name = "raiz" };

    context.Set<Folder>().Add(new Folder { Name = "filha", Parent = root });

    // Act
    await context.SaveChangesAsync(Token);

    // Assert
    var stored = await open(TenantA).Set<Folder>().ToListAsync(Token);

    Assert.Equal(2, stored.Count);
    Assert.All(stored, folder => Assert.Equal(TenantA, folder.TenantId));
    Assert.Equal(root.Id, stored.Single(folder => folder.Name == "filha").ParentId);
  }

  // Testa que a chave opcional nula é aceita: o banco não confere a chave composta com uma coluna nula
  [Fact]
  public async Task Save_OptionalForeignKeyNull_ShouldWork()
  {
    // Arrange
    var open = Scenario("opcional-nula", FoldersAndMemos);
    var context = open(TenantB);

    context.Set<Memo>().Add(new Memo { Text = "solto" });

    // Act
    await context.SaveChangesAsync(Token);

    // Assert
    var stored = await open(TenantB).Set<Memo>().SingleAsync(Token);

    Assert.Equal(TenantB, stored.TenantId);
    Assert.Null(stored.FolderId);
  }

  // Testa que limpar a referência anula só a chave, e o tenant fica
  [Fact]
  public async Task Save_OptionalReferenceCleared_ShouldKeepTenant()
  {
    // Arrange
    var open = Scenario("opcional-limpa", FoldersAndMemos);
    var context = open(TenantA);

    context.Set<Memo>().Add(new Memo { Text = "m", Folder = new Folder { Name = "f" } });
    await context.SaveChangesAsync(Token);

    var contextClear = open(TenantA);
    var memo = await contextClear.Set<Memo>().Include(item => item.Folder).SingleAsync(Token);

    memo.Folder = null;

    // Act
    await contextClear.SaveChangesAsync(Token);

    // Assert
    var stored = await open(TenantA).Set<Memo>().SingleAsync(Token);

    Assert.Equal(TenantA, stored.TenantId);
    Assert.Null(stored.FolderId);
  }

  // Testa que excluir o principal com a dependente carregada anula só a chave da dependente (ClientSetNull)
  [Fact]
  public async Task Save_DeletePrincipalWithTrackedDependent_ShouldClearForeignKeyAndKeepTenant()
  {
    // Arrange
    var open = Scenario("exclusao-do-principal", FoldersAndMemos);
    var context = open(TenantA);

    context.Set<Memo>().Add(new Memo { Text = "m", Folder = new Folder { Name = "f" } });
    await context.SaveChangesAsync(Token);

    var contextDelete = open(TenantA);
    var folder = await contextDelete.Set<Folder>().SingleAsync(Token);

    await contextDelete.Set<Memo>().LoadAsync(Token);
    contextDelete.Set<Folder>().Remove(folder);

    // Act
    await contextDelete.SaveChangesAsync(Token);

    // Assert
    var stored = await open(TenantA).Set<Memo>().SingleAsync(Token);

    Assert.Equal(TenantA, stored.TenantId);
    Assert.Null(stored.FolderId);
    Assert.Empty(await open(TenantA).Set<Folder>().ToListAsync(Token));
  }

  // Testa que o ExecuteUpdate, que não passa pelo interceptor, também é recusado pelo banco
  [Fact]
  public async Task ExecuteUpdate_ForeignKeyToRowOfAnotherTenant_ShouldFailInDatabase()
  {
    // Arrange
    var open = Scenario("execute-update", FoldersAndMemos);
    var folderOfA = await SaveFolderAsync(open(TenantA), "A");
    var contextB = open(TenantB);

    contextB.Set<Memo>().Add(new Memo { Text = "B" });
    await contextB.SaveChangesAsync(Token);

    // Act
    var exception = await Assert.ThrowsAsync<SqliteException>(() =>
      open(TenantB).Set<Memo>().ExecuteUpdateAsync(setters => setters.SetProperty(memo => memo.FolderId, folderOfA.Id), Token));

    // Assert
    Assert.Contains("FOREIGN KEY", exception.Message);
    Assert.Null((await open(TenantB).Set<Memo>().SingleAsync(Token)).FolderId);
  }

  // Testa que a etiqueta de outro tenant, ligada ao quadro pela relação muitos-para-muitos, é recusada
  [Fact]
  public async Task Save_JoinToRowOfAnotherTenant_ShouldBeRefused()
  {
    // Arrange
    var open = Scenario("juncao-entre-tenants", modelBuilder =>
      modelBuilder.Entity<Board>()
        .HasMany(board => board.Labels)
        .WithMany(label => label.Boards)
        .UsingEntity<BoardLabel>(
          right => right.HasOne<Label>().WithMany().HasForeignKey(join => join.LabelId),
          left => left.HasOne<Board>().WithMany().HasForeignKey(join => join.BoardId),
          join => join.HasKey(item => new { item.BoardId, item.LabelId })));

    var labelOfA = new Label();
    var contextA = open(TenantA);

    contextA.Set<Label>().Add(labelOfA);
    await contextA.SaveChangesAsync(Token);

    var contextB = open(TenantB);
    var board = new Board();

    board.Labels.Add(await contextB.Set<Label>().IgnoreQueryFilters(TenantFilter).SingleAsync(label => label.Id == labelOfA.Id, Token));
    contextB.Set<Board>().Add(board);

    // Act
    var exception = await Record.ExceptionAsync(() => contextB.SaveChangesAsync(Token));

    // Assert
    Assert.NotNull(exception);
    Assert.Empty(await open(TenantB).Set<BoardLabel>().IgnoreQueryFilters().ToListAsync(Token));
  }

  // Testa que, com o tenant numa chave do principal, o Entity Framework Core recusa a troca do tenant de uma pasta já
  // gravada antes do interceptor
  [Fact]
  public async Task Save_TenantOfPrincipalChanged_ShouldBeRefusedByEntityFramework()
  {
    // Arrange
    var open = Scenario("troca-no-principal", FoldersAndMemos);
    await SaveFolderAsync(open(TenantA), "A");

    var context = open(TenantA);
    var folder = await context.Set<Folder>().SingleAsync(Token);

    // Act
    var exception = Record.Exception(() => context.Entry(folder).Property(item => item.TenantId).CurrentValue = TenantB);

    // Assert
    Assert.IsType<InvalidOperationException>(exception);
    Assert.Contains("part of a key", exception.Message);
  }

  // Testa que, com Restrict numa relação obrigatória, a exclusão de verdade do principal falha enquanto houver
  // dependentes: no Remove, pela cascata imediata do Entity Framework Core, quando estão carregados, e no banco quando
  // não estão
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task Delete_PrincipalWithRestrictOnRequiredRelationship_ShouldFailWhileDependentsExist(bool loadDependents)
  {
    // Arrange
    var open = Scenario($"restrict-obrigatoria-{loadDependents}", modelBuilder =>
      modelBuilder.Entity<Receipt>().HasOne<Folder>().WithMany().HasForeignKey(receipt => receipt.FolderId).OnDelete(DeleteBehavior.Restrict));

    var folder = await SaveFolderAsync(open(TenantA), "f");
    var context = open(TenantA);

    context.Set<Receipt>().Add(new Receipt { FolderId = folder.Id });
    await context.SaveChangesAsync(Token);

    var contextDelete = open(TenantA);

    if (loadDependents)
    {
      await contextDelete.Set<Receipt>().LoadAsync(Token);
    }

    var loaded = await contextDelete.Set<Folder>().SingleAsync(Token);

    // Act
    var exception = await Record.ExceptionAsync(() =>
    {
      contextDelete.Set<Folder>().Remove(loaded);

      return contextDelete.SaveChangesAsync(Token);
    });

    // Assert
    Assert.IsType(loadDependents ? typeof(InvalidOperationException) : typeof(DbUpdateException), exception);
    Assert.Single(await open(TenantA).Set<Folder>().ToListAsync(Token));
    Assert.Single(await open(TenantA).Set<Receipt>().ToListAsync(Token));
  }

  // Testa que, com Restrict numa relação opcional, o banco recusa excluir o principal enquanto houver dependentes não
  // carregados, e os carregados só perdem a referência
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task Delete_PrincipalWithRestrictOnOptionalRelationship_ShouldNeverDeleteDependents(bool loadDependents)
  {
    // Arrange
    var open = Scenario($"restrict-opcional-{loadDependents}", modelBuilder =>
    {
      modelBuilder.Entity<Folder>();
      modelBuilder.Entity<Memo>().HasOne(memo => memo.Folder).WithMany().OnDelete(DeleteBehavior.Restrict);
    });

    var context = open(TenantA);

    context.Set<Memo>().Add(new Memo { Text = "m", Folder = new Folder { Name = "f" } });
    await context.SaveChangesAsync(Token);

    var contextDelete = open(TenantA);

    if (loadDependents)
    {
      await contextDelete.Set<Memo>().LoadAsync(Token);
    }

    contextDelete.Set<Folder>().Remove(await contextDelete.Set<Folder>().SingleAsync(Token));

    // Act
    var exception = await Record.ExceptionAsync(() => contextDelete.SaveChangesAsync(Token));

    // Assert
    var memo = await open(TenantA).Set<Memo>().SingleAsync(Token);

    if (loadDependents)
    {
      Assert.Null(exception);
      Assert.Null(memo.FolderId);
      Assert.Empty(await open(TenantA).Set<Folder>().ToListAsync(Token));
    }
    else
    {
      Assert.IsType<DbUpdateException>(exception);
      Assert.NotNull(memo.FolderId);
      Assert.Single(await open(TenantA).Set<Folder>().ToListAsync(Token));
    }
  }

  // Testa que, com Restrict, o principal com exclusão lógica e dependentes não carregados é marcado como excluído e os
  // dependentes ficam: a exclusão lógica é um UPDATE, e o banco não tem o que recusar
  [Fact]
  public async Task Delete_SoftDeletablePrincipalWithRestrict_ShouldKeepDependentsNotLoaded()
  {
    // Arrange
    var open = Scenario("restrict-exclusao-logica", modelBuilder =>
      modelBuilder.Entity<Milestone>().HasOne(milestone => milestone.Project).WithMany().OnDelete(DeleteBehavior.Restrict));

    var context = open(TenantA);
    var project = new Project { Name = "P" };

    context.Set<Milestone>().Add(new Milestone { Project = project, Title = "M" });
    await context.SaveChangesAsync(Token);

    var contextDelete = open(TenantA);

    contextDelete.Set<Project>().Remove(await contextDelete.Set<Project>().SingleAsync(Token));

    // Act
    await contextDelete.SaveChangesAsync(Token);

    // Assert
    var verify = open(TenantA);

    Assert.Empty(await verify.Set<Project>().ToListAsync(Token));
    Assert.True((await verify.Set<Project>().IgnoreQueryFilters(SoftDeleteFilter).SingleAsync(Token)).Deleted);
    Assert.Equal(project.Id, (await verify.Set<Milestone>().SingleAsync(Token)).ProjectId);
  }

  // Testa que, com Restrict numa relação obrigatória, remover o principal com exclusão lógica e dependentes carregados
  // falha já no Remove, pela cascata imediata do Entity Framework Core, antes de o interceptor converter a exclusão, e
  // nada é gravado
  [Fact]
  public async Task Delete_SoftDeletablePrincipalWithRestrictAndLoadedDependents_ShouldFail()
  {
    // Arrange
    var open = Scenario("restrict-exclusao-logica-carregados", modelBuilder =>
      modelBuilder.Entity<Milestone>().HasOne(milestone => milestone.Project).WithMany().OnDelete(DeleteBehavior.Restrict));

    var context = open(TenantA);

    context.Set<Milestone>().Add(new Milestone { Project = new Project { Name = "P" }, Title = "M" });
    await context.SaveChangesAsync(Token);

    var contextDelete = open(TenantA);

    await contextDelete.Set<Milestone>().LoadAsync(Token);

    var project = await contextDelete.Set<Project>().SingleAsync(Token);

    // Act
    var exception = Assert.Throws<InvalidOperationException>(() => contextDelete.Set<Project>().Remove(project));

    // Assert
    Assert.Contains("severed", exception.Message);
    Assert.Single(await open(TenantA).Set<Project>().ToListAsync(Token));
  }

  // Testa que, com ClientCascade, remover o projeto com as etapas carregadas marca os dois como excluídos: a cascata
  // do Entity Framework Core alcança as etapas, e o interceptor converte as duas exclusões
  [Fact]
  public async Task Delete_SoftDeletablePrincipalWithClientCascadeAndLoadedDependents_ShouldSoftDeleteBoth()
  {
    // Arrange
    var open = await ProjectWithStageAsync("client-cascade-carregados", DeleteBehavior.ClientCascade);
    var context = open(TenantA);

    await context.Set<Stage>().LoadAsync(Token);
    context.Set<Project>().Remove(await context.Set<Project>().SingleAsync(Token));

    // Act
    await context.SaveChangesAsync(Token);

    // Assert
    var verify = open(TenantA);

    Assert.True((await verify.Set<Project>().IgnoreQueryFilters(SoftDeleteFilter).SingleAsync(Token)).Deleted);
    Assert.True((await verify.Set<Stage>().IgnoreQueryFilters(SoftDeleteFilter).SingleAsync(Token)).Deleted);
  }

  // Testa a exclusão de verdade de um projeto já excluído logicamente, com a etapa não carregada: com Cascade, o banco
  // apaga a etapa sem que a aplicação a tenha lido; com ClientCascade, o banco recusa e nada é apagado
  [Theory]
  [InlineData(DeleteBehavior.Cascade)]
  [InlineData(DeleteBehavior.ClientCascade)]
  public async Task Delete_PurgedPrincipalWithDependentsNotLoaded_ShouldFollowDeleteBehavior(DeleteBehavior behavior)
  {
    // Arrange
    var open = await ProjectWithStageAsync($"expurgo-{behavior}", behavior);
    var softDelete = open(TenantA);

    softDelete.Set<Project>().Remove(await softDelete.Set<Project>().SingleAsync(Token));
    await softDelete.SaveChangesAsync(Token);

    var purge = open(TenantA);

    purge.Set<Project>().Remove(await purge.Set<Project>().IgnoreQueryFilters(SoftDeleteFilter).SingleAsync(Token));

    // Act
    var exception = await Record.ExceptionAsync(() => purge.SaveChangesAsync(Token));

    // Assert
    var verify = open(TenantA);
    var projects = await verify.Set<Project>().IgnoreQueryFilters(SoftDeleteFilter).CountAsync(Token);
    var stages = await verify.Set<Stage>().IgnoreQueryFilters(SoftDeleteFilter).CountAsync(Token);

    if (behavior == DeleteBehavior.Cascade)
    {
      Assert.Null(exception);
      Assert.Equal((0, 0), (projects, stages));
    }
    else
    {
      Assert.IsType<DbUpdateException>(exception);
      Assert.Equal((1, 1), (projects, stages));
    }
  }

  // Testa que, com o tenant nas chaves estrangeiras, o banco recusa mover para outro tenant uma pasta referenciada,
  // tanto o principal primeiro quanto a dependente primeiro
  [Fact]
  public async Task ExecuteUpdate_MoveReferencedRowToAnotherTenant_ShouldFailInDatabase()
  {
    // Arrange
    var open = Scenario("mover-tenant", FoldersAndMemos);
    var context = open(TenantA);

    context.Set<Memo>().Add(new Memo { Text = "m", Folder = new Folder { Name = "f" } });
    await context.SaveChangesAsync(Token);

    var admin = open(null);

    // Act
    var movePrincipal = await Record.ExceptionAsync(() => admin.Set<Folder>().IgnoreQueryFilters(TenantFilter)
      .ExecuteUpdateAsync(setters => setters.SetProperty(folder => folder.TenantId, TenantB), Token));
    var moveDependent = await Record.ExceptionAsync(() => admin.Set<Memo>().IgnoreQueryFilters(TenantFilter)
      .ExecuteUpdateAsync(setters => setters.SetProperty(memo => memo.TenantId, TenantB), Token));

    // Assert
    Assert.Contains("FOREIGN KEY", Assert.IsType<SqliteException>(movePrincipal).Message);
    Assert.Contains("FOREIGN KEY", Assert.IsType<SqliteException>(moveDependent).Message);
    Assert.NotNull((await open(TenantA).Set<Memo>().SingleAsync(Token)).FolderId);
  }

  // Testa o esquema gerado: a chave alternativa no principal, a chave estrangeira composta e nenhum índice só no tenant
  // do principal
  [Fact]
  public void Schema_WithOptionOn_ShouldCreateCompositeConstraints()
  {
    // Arrange
    var context = Scenario("esquema", FoldersAndMemos)(TenantA);

    // Act
    var script = context.Database.GenerateCreateScript();

    // Assert
    Assert.Contains("UNIQUE (\"TenantId\", \"id\")", script);
    Assert.Contains("FOREIGN KEY (\"TenantId\", \"FolderId\") REFERENCES \"Folder\" (\"TenantId\", \"id\")", script);
    Assert.DoesNotContain("\"IX_Folder_TenantId\"", script);
  }

  #endregion
}
