using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Tooark.Entities;
using Tooark.Entities.EntityFrameworkCore.Extensions;
using Tooark.Entities.EntityFrameworkCore.Interfaces;
using Tooark.Entities.EntityFrameworkCore.Options;
using Tooark.Entities.Interfaces;

namespace Tooark.Tests.Entities.EntityFrameworkCore;

// Pasta com tenant, que pode ficar dentro de outra pasta do mesmo tenant (autorreferência opcional)
public class Folder : DetailedEntity, ITenantEntity
{
  public Guid TenantId { get; private set; }

  public Guid? ParentId { get; set; }

  public Folder? Parent { get; set; }

  public string Name { get; set; } = string.Empty;
}

// Memorando com tenant, ligado a uma pasta por uma chave estrangeira opcional
public class Memo : DetailedEntity, ITenantEntity
{
  public Guid TenantId { get; private set; }

  public Guid? FolderId { get; set; }

  public Folder? Folder { get; set; }

  public string Text { get; set; } = string.Empty;
}

// Clipe com tenant, ligado à pasta só pela navegação: a chave estrangeira fica na sombra
public class Clip : DetailedEntity, ITenantEntity
{
  public Guid TenantId { get; private set; }

  public Folder? Folder { get; set; }
}

// Recibo com tenant, ligado à pasta só pela chave, sem navegação
public class Receipt : DetailedEntity, ITenantEntity
{
  public Guid TenantId { get; private set; }

  public Guid FolderId { get; set; }
}

// Perfil com tenant, ligado à pasta numa relação um-para-um
public class Profile : DetailedEntity, ITenantEntity
{
  public Guid TenantId { get; private set; }

  public Guid FolderId { get; set; }

  public Folder? Folder { get; set; }
}

// País sem tenant, dado global que as entidades com tenant referenciam
public class Country : BaseEntity
{
  public string Name { get; set; } = string.Empty;
}

// Cliente com tenant, com um país global e um código único dentro do tenant
public class Customer : DetailedEntity, ITenantEntity
{
  public Guid TenantId { get; private set; }

  public Guid CountryId { get; set; }

  public Country? Country { get; set; }

  public string Code { get; set; } = string.Empty;
}

// Compra com tenant, que referencia o cliente pelo código, uma chave alternativa
public class Purchase : DetailedEntity, ITenantEntity
{
  public Guid TenantId { get; private set; }

  public string CustomerCode { get; set; } = string.Empty;

  public Customer? Customer { get; set; }
}

// Observação sem tenant que referencia um memorando, que tem tenant
public class Remark : BaseEntity
{
  public Guid MemoId { get; set; }

  public Memo? Memo { get; set; }
}

// Quadro e etiqueta com tenant, ligados numa relação muitos-para-muitos
public class Board : DetailedEntity, ITenantEntity
{
  public Guid TenantId { get; private set; }

  public List<Label> Labels { get; } = [];
}

public class Label : DetailedEntity, ITenantEntity
{
  public Guid TenantId { get; private set; }

  public List<Board> Boards { get; } = [];
}

// Entidade de junção com tenant, para a relação muitos-para-muitos declarada pela aplicação
public class BoardLabel : ITenantEntity
{
  public Guid TenantId { get; private set; }

  public Guid BoardId { get; set; }

  public Guid LabelId { get; set; }
}

// Hierarquia com tenant na raiz e a chave estrangeira declarada no tipo derivado
public class Paper : DetailedEntity, ITenantEntity
{
  public Guid TenantId { get; private set; }
}

public class Bill : Paper
{
  public Guid FolderId { get; set; }

  public Folder? Folder { get; set; }
}

// Gaveta com tenant e um tipo owned que referencia uma pasta
public class Drawer : DetailedEntity, ITenantEntity
{
  public Guid TenantId { get; private set; }

  public DrawerLabel Label { get; set; } = new();
}

public class DrawerLabel
{
  public string Color { get; set; } = string.Empty;

  public Guid? FolderId { get; set; }

  public Folder? Folder { get; set; }
}

// Etapa com tenant e exclusão lógica, parte obrigatória de um projeto (que também tem exclusão lógica)
public class Stage : AuditableEntity, ITenantEntity
{
  public Guid TenantId { get; private set; }

  public Guid ProjectId { get; set; }

  public Project? Project { get; set; }

  public string Title { get; set; } = string.Empty;
}

// Visão sem chave, com tenant, que referencia uma pasta
public class FolderView : ITenantEntity
{
  public Guid TenantId { get; private set; }

  public Guid FolderId { get; set; }

  public Folder? Folder { get; set; }
}

// Contexto montado por cenário: cada cenário tem o próprio modelo, com as opções das convenções informadas ou com a
// sobrecarga sem opções
public sealed class TenantForeignKeyDbContext(
  DbContextOptions<TenantForeignKeyDbContext> options,
  ITenantProvider tenantProvider,
  string scenario,
  Action<ModelBuilder> configure,
  Action<EntityConventionOptions>? conventions
) : DbContext(options), ITenantDbContext
{
  public Guid? CurrentTenantId => tenantProvider.TenantId;

  public string Scenario => scenario;

  protected override void OnModelCreating(ModelBuilder modelBuilder)
  {
    configure(modelBuilder);

    if (conventions is null)
    {
      modelBuilder.ApplyTooarkConventions(this);
    }
    else
    {
      modelBuilder.ApplyTooarkConventions(this, conventions);
    }
  }
}

// Separa o modelo em cache por cenário, que o Entity Framework Core guardaria um só por tipo de contexto
public sealed class ScenarioModelCacheKeyFactory : IModelCacheKeyFactory
{
  public object Create(DbContext context, bool designTime) =>
    (context.GetType(), ((TenantForeignKeyDbContext)context).Scenario, designTime);
}
