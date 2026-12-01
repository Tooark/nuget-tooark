# Tooark.Entities.EntityFrameworkCore

Biblioteca que liga as entidades do Tooark ao Entity Framework Core: um interceptor que preenche os campos de auditoria e o tenant, recusa a gravação em outro tenant e converte o `Remove()` em exclusão lógica, e convenções de modelo para os filtros de tenant e de excluídos e o token de concorrência.

📖 **Documentação:** [Tooark.Entities.EntityFrameworkCore no site](https://tooark.com/nuget-tooark/pt-BR/packages/tooark.entities.entityframeworkcore.html) · [Todos os pacotes](https://tooark.com/nuget-tooark/pt-BR/) · [Referência da API](https://tooark.com/nuget-tooark/pt-BR/api/index.html)

🌍 **Idiomas:** [🇺🇸 English](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Entities.EntityFrameworkCore/README.md) · 🇧🇷 **Português (este arquivo)**

---

## 📑 Conteúdo

- [Visão Geral](#-visão-geral)
- [Instalação](#-instalação)
- [Configuração](#️-configuração)
- [O que o Interceptor Faz](#-o-que-o-interceptor-faz)
- [Exclusão Lógica](#-exclusão-lógica)
- [Convenções](#-convenções)
- [Isolamento por Tenant](#-isolamento-por-tenant)
- [Tempos de Vida e AddDbContextPool](#-tempos-de-vida-e-adddbcontextpool)
- [Jobs em Segundo Plano](#-jobs-em-segundo-plano)
- [Com o Tooark.Mediator.EntityFrameworkCore](#-com-o-tooarkmediatorentityframeworkcore)
- [Limitações](#-limitações)
- [Exemplos de Uso](#-exemplos-de-uso)
- [Dependências](#-dependências)
- [Boas Práticas](#-boas-práticas)
- [Códigos de Erro e Soluções](#️-códigos-de-erro-e-soluções)
- [Contribuindo](#-contribuindo)
- [Ajuda & Segurança](#-ajuda--segurança)
- [Apoie](#-apoie)
- [Licença](#-licença)

---

## 📖 Visão Geral

As entidades do [`Tooark.Entities`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Entities/README.pt-BR.md) têm campos de auditoria (`CreatedById`, `UpdatedById`, `Version`, `Deleted`, `DeletedById`, …), mas sozinhas nada preenche esses campos quando o contexto salva e nada esconde das consultas as linhas excluídas. Este pacote faz as duas coisas para o Entity Framework Core:

- um interceptor de `SaveChanges` que preenche os campos de criação e de atualização com o usuário atual, chamando os métodos da própria entidade (`SetCreatedBy`, `SetUpdatedBy`);
- o mesmo interceptor converte o `Remove()` em exclusão lógica (`SetDeleted`) nas entidades que a suportam;
- o `ApplyTooarkConventions()` adiciona um filtro de consulta que esconde as linhas excluídas logicamente e marca a `Version` como token de concorrência;
- nas entidades que implementam `ITenantEntity`, o interceptor preenche o tenant das linhas novas e recusa a gravação em outro tenant, e o `ApplyTooarkConventions(this)` adiciona um filtro que deixa só as linhas do tenant corrente (veja [Isolamento por Tenant](#-isolamento-por-tenant)).

A entidade que a aplicação já carimbou na mesma unidade de trabalho não é carimbada de novo, então a `Version` sobe uma vez por gravação.

O pacote roda no runtime base, sem referência ao ASP.NET Core: funciona do mesmo jeito em uma API, em um worker ou em uma aplicação de console.

---

## 🔧 Instalação

```bash
dotnet add package Tooark.Entities.EntityFrameworkCore
```

---

## ⚙️ Configuração

### Registro

```csharp
using Tooark.Entities.EntityFrameworkCore.Extensions;
using Tooark.Entities.EntityFrameworkCore.Injections;

builder.Services.AddHttpContextAccessor();
builder.Services.AddTooarkEntityFrameworkCore<HttpContextCurrentUser>();

builder.Services.AddDbContext<AppDbContext>((sp, options) => options
  .UseNpgsql(connectionString)
  .AddTooarkInterceptors(sp));
```

```csharp
protected override void OnModelCreating(ModelBuilder modelBuilder)
{
  // ... a configuração da própria aplicação ...

  modelBuilder.ApplyTooarkConventions();
}
```

As chamadas são peças independentes:

| Chamada                                                   | O que faz                                                                                                                                |
| --------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------- |
| `AddTooarkEntityFrameworkCore(configure)`                 | Registra as opções e o interceptor. Não registra um `ICurrentUser`                                                                       |
| `AddTooarkEntityFrameworkCore<TUser>(configure)`          | O mesmo, e registra o `ICurrentUser` com escopo, a menos que a aplicação já tenha registrado um                                          |
| `AddTooarkEntityFrameworkCore<TUser, TTenant>(configure)` | O mesmo, e registra o `ITenantProvider` com escopo, a menos que a aplicação já tenha registrado um                                       |
| `AddTooarkInterceptors(sp)`                               | Adiciona o interceptor ao contexto. Use a sobrecarga do `AddDbContext` que recebe o `sp`                                                 |
| `ApplyTooarkConventions()`                                | Adiciona ao modelo o filtro de excluídos e o token de concorrência                                                                       |
| `ApplyTooarkConventions(this)`                            | O mesmo, mais o filtro de tenant, num contexto que implementa `ITenantDbContext` (veja [Isolamento por Tenant](#-isolamento-por-tenant)) |

### O usuário atual

O `ICurrentUser` informa ao interceptor quem está fazendo a alteração. A implementação é da aplicação, porque a origem do usuário depende do host. Para uma API ASP.NET Core que lê o identificador das claims do token:

```csharp
using System.Security.Claims;
using Tooark.Entities.EntityFrameworkCore.Interfaces;

public sealed class HttpContextCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
  public Guid? Id
  {
    get
    {
      var user = accessor.HttpContext?.User;
      var value = user?.FindFirst("sub")?.Value
        ?? user?.FindFirst("id")?.Value
        ?? user?.FindFirst(ClaimTypes.NameIdentifier)?.Value;

      return Guid.TryParse(value, out var id) ? id : null;
    }
  }
}
```

O `Id` devolve `null` quando não há usuário autenticado. O handler de JWT bearer renomeia a `sub` para `ClaimTypes.NameIdentifier`, a menos que `MapInboundClaims` seja `false`, e por isso o exemplo olha as duas.

### Opções

As opções só são definidas por código, pela `Action<EntityAuditOptions>` do `AddTooarkEntityFrameworkCore`: não há
seção de configuração. Valem só para o contexto que recebe o interceptor com `AddTooarkInterceptors`.

| Propriedade    | Tipo  | Padrão | Para que serve                                                             |
| -------------- | ----- | ------ | -------------------------------------------------------------------------- |
| `SystemUserId` | Guid? | `null` | Autor das gravações quando não há usuário atual (jobs, seeders, workers)   |
| `StampAudit`   | bool  | `true` | Preenche os campos de criação e de atualização das entidades com auditoria |
| `SoftDelete`   | bool  | `true` | Converte o `Remove()` em exclusão lógica nas entidades que a suportam      |

```csharp
builder.Services.AddTooarkEntityFrameworkCore<HttpContextCurrentUser>(options =>
{
  options.SystemUserId = Guid.Parse("00000000-0000-0000-0000-000000000001");
});
```

- **`SystemUserId`**: vale quando o `ICurrentUser.Id` é nulo ou `Guid.Empty`, ou quando nenhum `ICurrentUser` está
  registrado; o usuário atual prevalece quando tem identificador. Sem os dois, a gravação que precisa de autor lança
  `Entities.Audit.CurrentUserRequired` e nada é gravado (veja [Quem é o autor](#quem-é-o-autor)). `Guid.Empty` aqui
  conta como ausente.
- **`StampAudit`**: com `true`, o interceptor carimba só o que a aplicação ainda não carimbou (veja
  [Sem carimbo duplo](#sem-carimbo-duplo)). Com `false`, a aplicação chama `SetCreatedBy` e `SetUpdatedBy`: sem a
  chamada, os campos ficam vazios e a `Version` não sobe, e o controle de concorrência deixa de detectar o conflito.
- **`SoftDelete`**: com `true`, o `Remove()` de uma `SoftDeletableEntity` ou de uma `AuditableEntity` vira uma
  atualização com `Deleted = true`; a linha que já estava excluída no banco e os dependentes sem exclusão lógica
  são apagados de verdade (veja [Exclusão Lógica](#-exclusão-lógica)). Com `false`, o `Remove()` apaga a linha
  também nessas entidades. O filtro de consulta do `ApplyTooarkConventions` não depende da opção: as linhas já
  excluídas logicamente continuam fora das consultas.

As duas chaves são independentes: com `StampAudit = false` e `SoftDelete = true`, o `Remove()` continua registrando
quem excluiu, porque é a exclusão lógica que chama o `SetDeleted`. Com as duas desligadas, o interceptor não carimba
nada e não resolve o usuário. As [regras de tenant](#regras-de-gravação) não dependem das opções: valem para as
entidades que implementam `ITenantEntity` com qualquer combinação das chaves.

---

## 🧾 O que o Interceptor Faz

O interceptor roda dentro do `SaveChanges` e do `SaveChangesAsync`, antes do envio dos comandos, e olha o estado de cada entidade rastreada:

| Classe base                   | Adicionada (com `CreatedById` vazio)                   | Modificada (ainda sem carimbo)           | Removida                                                                                     |
| ----------------------------- | ------------------------------------------------------ | ---------------------------------------- | -------------------------------------------------------------------------------------------- |
| `InitialEntity`, `FileEntity` | `CreatedById`, `CreatedAt`                             | nada                                     | a linha é apagada                                                                            |
| `DetailedEntity`              | `CreatedById`, `CreatedAt`, `UpdatedById`, `UpdatedAt` | `UpdatedById`, `UpdatedAt`               | a linha é apagada                                                                            |
| `VersionedEntity`             | igual à `DetailedEntity`; a `Version` fica em 1        | `UpdatedById`, `UpdatedAt`, `Version` +1 | a linha é apagada                                                                            |
| `SoftDeletableEntity`         | igual à `DetailedEntity`                               | `UpdatedById`, `UpdatedAt`               | atualização: `Deleted`, `UpdatedById`, `UpdatedAt`                                           |
| `AuditableEntity`             | igual à `DetailedEntity`; a `Version` fica em 1        | `UpdatedById`, `UpdatedAt`, `Version` +1 | atualização: `Deleted`, `DeletedById`, `DeletedAt`, `UpdatedById`, `UpdatedAt`, `Version` +1 |

As entidades que não descendem das classes base do Tooark passam sem alteração, salvo as
[regras de tenant](#regras-de-gravação) quando implementam `ITenantEntity`.

### Quem é o autor

1. O `ICurrentUser.Id`, quando tem valor.
2. O `EntityAuditOptions.SystemUserId`, quando o usuário atual é nulo ou `Guid.Empty`, ou quando nenhum `ICurrentUser` está registrado.
3. Nenhum dos dois: a gravação lança `InternalServerErrorException` com `Entities.Audit.CurrentUserRequired` e nada é gravado. Gravar a linha com autor vazio em silêncio seria pior do que falhar.

O usuário é resolvido uma vez por gravação e só quando alguma entidade precisa de autor. A gravação que só mexe em entidades sem campos de auditoria não precisa de usuário.

### Sem carimbo duplo

O `SetUpdatedBy` incrementa a `Version` na `VersionedEntity` e na `AuditableEntity`, e o `SetCreatedBy` lança quando a criação já foi registrada. É comum a aplicação chamar esses métodos no handler, então o interceptor carimba só o que ainda falta:

- **Adicionada:** o `SetCreatedBy` só é chamado quando o `CreatedById` ainda é `Guid.Empty`. A entidade criada com `new Product(createdById)` mantém o autor.
- **Modificada:** o `SetUpdatedBy` só é chamado quando `UpdatedAt`, `UpdatedById` e `Version` ainda têm os valores carregados do banco (ou gravados pelo `SaveChanges` anterior do mesmo contexto). Se algum deles difere, a aplicação já carimbou a entidade nesta unidade de trabalho — com `SetUpdatedBy`, `SetDeleted` ou `SetRestored` — e o interceptor a deixa como está.
- **Sem alteração:** a entidade carregada e não alterada não é carimbada. Atribuir o mesmo valor a uma propriedade não é uma alteração.

O resultado é um incremento da `Version` por `SaveChanges` que alterou a entidade, com ou sem carimbo do handler. Salvar duas vezes no mesmo contexto incrementa uma vez por gravação.

---

## 🧹 Exclusão Lógica

O `Remove()` de uma `SoftDeletableEntity` ou de uma `AuditableEntity` vira uma atualização: o interceptor chama o `SetDeleted` da entidade com o autor e a linha fica no banco com `Deleted = true`. Qualquer outra entidade é apagada de verdade.

```csharp
context.Products.Remove(product);

await context.SaveChangesAsync(cancellationToken); // UPDATE ... SET deleted = TRUE, ...
```

A alteração feita na entidade antes do `Remove()`, na mesma unidade de trabalho, é gravada junto com a exclusão lógica.

### Lendo as linhas excluídas

Com o `ApplyTooarkConventions()`, as consultas não devolvem as linhas excluídas logicamente. Para lê-las:

```csharp
var all = await context.Products.IgnoreQueryFilters().ToListAsync(cancellationToken);
```

Numa entidade que implementa `ITenantEntity`, o `IgnoreQueryFilters()` também desliga o filtro de tenant e devolve as
linhas excluídas de **todos** os tenants. Para ver só as excluídas do tenant corrente, desligue o filtro de excluídos
pelo nome, aqui e nos dois exemplos abaixo:

```csharp
var comExcluidos = await context.Projetos
  .IgnoreQueryFilters([ModelBuilderExtensions.SoftDeleteFilterName])
  .SingleAsync(p => p.Id == id, cancellationToken);
```

### Restaurando

Restaurar é uma atualização comum. Carregue a linha sem os filtros e chame o `SetRestored` da entidade:

```csharp
var product = await context.Products.IgnoreQueryFilters().SingleAsync(p => p.Id == id, cancellationToken);

product.SetRestored(currentUserId);

await context.SaveChangesAsync(cancellationToken);
```

O `SetRestored` já carimba a entidade, então o interceptor não incrementa a `Version` uma segunda vez.

### Removendo uma entidade que já está excluída

O `Remove()` de uma linha que **já está excluída logicamente no banco** apaga a linha de verdade. É o caminho para expurgar uma linha excluída sem desligar a opção:

```csharp
var product = await context.Products.IgnoreQueryFilters().SingleAsync(p => p.Id == id, cancellationToken);

context.Products.Remove(product); // product.Deleted veio como true do banco

await context.SaveChangesAsync(cancellationToken); // DELETE
```

A decisão usa o valor lido do banco, e não o valor em memória: o handler que chama `SetDeleted(...)` e depois `Remove(...)` em uma entidade ativa continua tendo uma exclusão lógica, com um único incremento da `Version`.

### Cascata

Quando a aplicação remove um principal, o Entity Framework Core marca para remoção também os dependentes **carregados** das relações obrigatórias dele. O interceptor decide entidade por entidade:

| Situação                                                                      | Resultado                                                                                                                                         |
| ----------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------- |
| Principal com exclusão lógica, dependentes carregados com exclusão lógica     | O principal e os dependentes são excluídos logicamente                                                                                            |
| Principal com exclusão lógica, dependentes carregados sem exclusão lógica     | O principal é excluído logicamente e esses dependentes são **apagados de verdade**                                                                |
| Principal com exclusão lógica, dependentes que **não foram carregados**       | Só o principal é excluído logicamente. Os dependentes continuam ativos: a cascata do banco não dispara, porque a linha do principal não é apagada |
| Principal com exclusão lógica, dependentes carregados de uma relação opcional | O Entity Framework Core grava `null` na chave estrangeira deles quando o principal é removido, embora a linha do principal continue lá            |
| Principal apagado de verdade, dependentes com exclusão lógica                 | Os dependentes das relações obrigatórias também são **apagados de verdade**: o Entity Framework Core reaplica a cascata ao salvar                 |
| Tipos owned de um dono excluído logicamente                                   | Mantidos, com os valores deles                                                                                                                    |
| Dependente obrigatório tirado da coleção do principal (órfão)                 | Excluído logicamente quando suporta, mantendo a chave estrangeira                                                                                 |

O principal é apagado de verdade quando não suporta exclusão lógica, quando já está excluído logicamente ou quando o `SoftDelete` está desligado. A remoção de um principal dá o mesmo resultado quando o contexto adia a cascata (`ChangeTracker.CascadeDeleteTiming`).

Para excluir logicamente um principal junto com todos os dependentes, carregue-os (`Include`) antes de chamar o `Remove()`.

---

## 📐 Convenções

O `ApplyTooarkConventions()` percorre os tipos de entidade que já estão no modelo e aplica:

| Convenção             | Vale para as descendentes de             | Efeito                                                                                                                                                    |
| --------------------- | ---------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Filtro de excluídos   | `SoftDeletableEntity`, `AuditableEntity` | Filtro de consulta `!Deleted` na entidade (na raiz da hierarquia)                                                                                         |
| Token de concorrência | `VersionedEntity`, `AuditableEntity`     | A `Version` vira token de concorrência                                                                                                                    |
| Tenant                | `ITenantEntity`                          | Filtro nomeado `Tooark.Tenant`, `TenantId` como token de concorrência e um índice (com o contexto; veja [Isolamento por Tenant](#-isolamento-por-tenant)) |

### Chame por último

Chame o `ApplyTooarkConventions()` no fim do `OnModelCreating`:

- o método só enxerga os tipos de entidade que já estão no modelo;
- um tipo de entidade tem um único filtro de consulta sem nome. Quando a entidade **já tem** um filtro, o método o mantém e combina os dois com E. Um `HasQueryFilter` chamado **depois** do método substitui o filtro de excluídos, e as linhas excluídas voltam a aparecer nas consultas.

```csharp
protected override void OnModelCreating(ModelBuilder modelBuilder)
{
  modelBuilder.Entity<Product>().HasQueryFilter(product => product.Active);

  // Resultado: product.Active && !product.Deleted
  modelBuilder.ApplyTooarkConventions();
}
```

O `IgnoreQueryFilters()` desliga o filtro combinado por inteiro: o da aplicação e o de excluídos.

### Filtros nomeados (Entity Framework Core 10)

O Entity Framework Core 10 tem filtros de consulta nomeados e não aceita um filtro nomeado e um sem nome na mesma entidade. Por padrão o filtro de excluídos é um filtro sem nome, combinado com o da aplicação, com uma exceção: quando a entidade já tem filtros **nomeados**, o filtro de excluídos também entra como filtro nomeado, com o nome `ModelBuilderExtensions.SoftDeleteFilterName` (`"Tooark.SoftDelete"`). Toda entidade que implementa `ITenantEntity` está nesse caso, porque o filtro de tenant é sempre nomeado. Assim ele pode ser desligado sozinho:

```csharp
var withDeleted = await context.Products
  .IgnoreQueryFilters([ModelBuilderExtensions.SoftDeleteFilterName])
  .ToListAsync(cancellationToken);
```

### Herança

O Entity Framework Core só aceita filtro de consulta na raiz de uma hierarquia. Quando a raiz tem exclusão lógica, o filtro vai para a raiz e cobre todos os tipos derivados. Um tipo com exclusão lógica abaixo de uma raiz que não a suporta — o que exige mapear uma classe base do próprio Tooark, como a `DetailedEntity`, como raiz — faz o método lançar `Entities.Conventions.SoftDeleteRootNotSupported`, porque não há onde colocar o filtro.

### Tipos owned e sem chave

Os tipos owned são ignorados: eles seguem o dono. Os tipos sem chave recebem o filtro, mas não o token de concorrência.

### Navegações obrigatórias

O dependente que exige um principal com exclusão lógica é carregado com inner join quando o principal é incluído, então some do resultado depois que o principal é excluído logicamente. O Entity Framework Core registra um aviso na validação do modelo para essas relações. Dê ao dependente um filtro equivalente ou torne a navegação opcional.

### Concorrência

Com a `Version` como token de concorrência, cada `UPDATE` e cada `DELETE` leva `WHERE version = <valor lido>`. Quando outro contexto alterou a linha nesse meio-tempo, o `SaveChanges` lança `DbUpdateConcurrencyException` — também na exclusão lógica, que é uma atualização.

A `Version` é incrementada na aplicação, pelo `SetUpdatedBy`. O token só detecta o conflito se algo o incrementa: o interceptor, ou a aplicação quando o `StampAudit` está desligado.

---

## 🏢 Isolamento por Tenant

A entidade que implementa `ITenantEntity`, do
[`Tooark.Entities`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Entities/README.pt-BR.md#-interfaces-de-tenant),
pertence a um tenant. Com o contexto passado ao `ApplyTooarkConventions(this)`, o pacote isola os tenants dos dois
lados:

- **Consultas**: um filtro de consulta nomeado, `Tooark.Tenant`, deixa só as linhas do tenant corrente. Sem tenant
  corrente, as consultas não devolvem nada (falha fechada).
- **Gravações**: o interceptor preenche o tenant das linhas novas e recusa qualquer gravação em outro tenant.

O identificador do tenant gravado na entidade é o `Guid` interno do tenant, como o `Id` das entidades do Tooark. O
identificador que vem do provedor de identidade (a claim `tid` do Microsoft Entra ID, a `org_id` do Auth0) é lido como
texto e mapeado para o `Guid` interno quando o tenant é resolvido — numa API, pelo
[`Tooark.AspNetCore`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.AspNetCore/README.pt-BR.md#resolução-do-tenant).
A configuração de cada tenant (plano, limites, chaves, conexão) continua na aplicação: o pacote só oferece o contexto
do tenant e os pontos de integração.

### As peças

| Peça                                           | Pacote                                | Papel                                                                      |
| ---------------------------------------------- | ------------------------------------- | -------------------------------------------------------------------------- |
| `ITenantEntity`                                | `Tooark.Entities`                     | Marca a entidade; expõe `Guid TenantId` com setter privado                 |
| `ITenantProvider`                              | `Tooark.Entities`                     | Informa o tenant corrente (`Guid? TenantId`), ou `null`                    |
| `ITenantDbContext`                             | `Tooark.Entities.EntityFrameworkCore` | Implementada pelo contexto: `Guid? CurrentTenantId`, lido a cada consulta  |
| `ApplyTooarkConventions(this)`                 | `Tooark.Entities.EntityFrameworkCore` | Adiciona o filtro de tenant, o token de concorrência e o índice            |
| `AddTooarkEntityFrameworkCore<TUser, TTenant>` | `Tooark.Entities.EntityFrameworkCore` | Registra o `ITenantProvider` da aplicação (com escopo) junto com o usuário |
| `AddTooarkTenant`, `UseTooarkTenant`           | `Tooark.AspNetCore`                   | Resolve o tenant de cada requisição a partir do usuário autenticado        |

### Exemplo completo

A entidade declara o `TenantId` com setter privado:

```csharp
using Tooark.Entities;
using Tooark.Entities.Interfaces;

public sealed class Projeto : AuditableEntity, ITenantEntity
{
  private Projeto() { }

  public Projeto(string nome) => Nome = nome;

  public Guid TenantId { get; private set; }

  public string Nome { get; private set; } = string.Empty;

  public void Renomear(string nome) => Nome = nome;
}
```

O contexto implementa o `ITenantDbContext` repassando o `ITenantProvider` que recebe, e passa a si mesmo ao
`ApplyTooarkConventions`:

```csharp
using Microsoft.EntityFrameworkCore;
using Tooark.Entities.EntityFrameworkCore.Extensions;
using Tooark.Entities.EntityFrameworkCore.Interfaces;
using Tooark.Entities.Interfaces;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options, ITenantProvider tenantProvider)
  : DbContext(options), ITenantDbContext
{
  public Guid? CurrentTenantId => tenantProvider.TenantId;

  public DbSet<Projeto> Projetos => Set<Projeto>();

  // A tabela de tenants da própria aplicação: não implementa ITenantEntity, então não é filtrada
  public DbSet<Tenant> Tenants => Set<Tenant>();

  protected override void OnModelCreating(ModelBuilder modelBuilder)
  {
    modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

    // Por último, com o contexto: o filtro de tenant lê o CurrentTenantId a cada consulta
    modelBuilder.ApplyTooarkConventions(this);
  }
}
```

O `Program.cs` de uma API com o Microsoft Entra ID, cuja claim `tid` já é um GUID usado como identificador do tenant:

```csharp
using Tooark.AspNetCore.Injections;
using Tooark.AspNetCore.Middlewares;
using Tooark.Entities.EntityFrameworkCore.Extensions;
using Tooark.Entities.EntityFrameworkCore.Injections;

builder.Services.AddHttpContextAccessor();
builder.Services.AddTooarkTenant();   // claim "tid"; o valor é aceito quando é um GUID
builder.Services.AddTooarkEntityFrameworkCore<HttpContextCurrentUser>();

builder.Services.AddDbContext<AppDbContext>((sp, options) => options
  .UseNpgsql(connectionString)
  .AddTooarkInterceptors(sp));

var app = builder.Build();

app.UseAuthentication();
app.UseTooarkTenant();   // depois da autenticação, antes da autorização e dos endpoints
app.UseAuthorization();
```

Com um provedor de identidade cujo identificador não é o `Guid` interno — uma organização `org_abc123` do Auth0, ou
um `tid` do Entra que a aplicação guarda ao lado do identificador próprio do tenant — um resolvedor faz o mapeamento:

```csharp
using Microsoft.EntityFrameworkCore;
using Tooark.AspNetCore.Tenancy;

public sealed class OrganizacaoTenantResolver(AppDbContext context) : ITenantResolver
{
  public async ValueTask<Guid?> ResolveAsync(string externalTenantId, CancellationToken cancellationToken = default) =>
    await context.Tenants
      .Where(tenant => tenant.OrganizacaoId == externalTenantId)   // "org_abc123"
      .Select(tenant => (Guid?)tenant.Id)
      .SingleOrDefaultAsync(cancellationToken);
}
```

```csharp
builder.Services.AddTooarkTenant<OrganizacaoTenantResolver>(options => options.ClaimType = "org_id");
```

O resolvedor roda uma vez por requisição autenticada; mantenha um cache dentro dele quando a consulta tem custo — com
o [`Tooark.Caching`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Caching/README.pt-BR.md#resolvedor-do-tenant-com-cache), no escopo `Shared`, porque
ainda não há tenant. Uma organização desconhecida devolve `null`, e a requisição fica sem tenant.

Daí em diante, o handler trabalha como se houvesse um único tenant:

```csharp
var projeto = new Projeto("Portal");

context.Projetos.Add(projeto);
await context.SaveChangesAsync(cancellationToken);   // projeto.TenantId = tenant corrente

var projetos = await context.Projetos.ToListAsync(cancellationToken);   // só o tenant corrente
```

### Como o filtro lê o tenant

O Entity Framework Core monta o modelo uma vez por tipo de contexto, então um valor capturado no `OnModelCreating`
congelaria o primeiro tenant. O filtro referencia o contexto — `entity.TenantId == context.CurrentTenantId` — e o
Entity Framework Core troca essa referência, a cada consulta, pela instância que está consultando. O tenant vai ao
banco como parâmetro: a consulta compilada é a mesma para todos os tenants, e cada execução lê o `CurrentTenantId` de
novo. `null` e `Guid.Empty` não correspondem a nenhuma linha.

O mesmo `CurrentTenantId` é a fonte do interceptor, então consultas e gravações veem sempre o mesmo tenant. Num
contexto que não implementa o `ITenantDbContext`, o interceptor lê o `ITenantProvider` do provedor informado ao
`AddTooarkInterceptors`.

### Regras de gravação

O interceptor confere as regras de tenant em todas as entradas da gravação antes de alterar qualquer coisa: a
gravação que viola uma delas não carimba nem grava nada.

| Situação                                | Com tenant corrente                                                                    | Sem tenant corrente           |
| --------------------------------------- | -------------------------------------------------------------------------------------- | ----------------------------- |
| Incluída, `TenantId` vazio              | Recebe o tenant corrente                                                               | `Entities.Tenant.NotResolved` |
| Incluída, `TenantId` informado          | Aceita quando é o tenant corrente; senão, `Entities.Tenant.Mismatch`                   | Aceita                        |
| Alterada ou removida                    | O valor lido do banco precisa ser o tenant corrente; senão, `Entities.Tenant.Mismatch` | Aceita                        |
| `TenantId` de uma linha gravada trocado | `Entities.Tenant.Changed`                                                              | `Entities.Tenant.Changed`     |

As regras valem quaisquer que sejam as `EntityAuditOptions`, também com o `StampAudit` e o `SoftDelete` desligados. A
gravação que só mexe em entidades sem tenant não lê o tenant.

Nas entidades com tenant e chave, o `TenantId` é também token de concorrência: todo `UPDATE` e `DELETE` leva
`WHERE tenant = <valor lido>`. Uma entidade desconectada anexada com `Update()` ou `Remove()` que alega o tenant
corrente para uma linha de outro tenant não altera nada: a gravação lança `DbUpdateConcurrencyException`.

### Falha fechada

Não existe modo "todos os tenants" por acidente. Sem tenant corrente — requisição sem usuário autenticado, claim que
não corresponde a nenhum tenant, job que não informou um — as entidades com tenant não aparecem nas consultas, e a
inclusão de uma entidade com tenant sem `TenantId` lança `Entities.Tenant.NotResolved`. As entidades sem
`ITenantEntity` não são afetadas.

### Código administrativo e em segundo plano

O código administrativo ou em segundo plano desliga o filtro de tenant **explicitamente**, pelo nome, e mantém o
filtro de excluídos:

```csharp
// Todos os tenants, sem as linhas excluídas
var todos = await context.Projetos
  .IgnoreQueryFilters([ModelBuilderExtensions.TenantFilterName])
  .ToListAsync(cancellationToken);

// Todos os tenants, com as linhas excluídas
var tudo = await context.Projetos.IgnoreQueryFilters().ToListAsync(cancellationToken);
```

O código que roda sem tenant corrente pode gravar em qualquer tenant, desde que informe o `TenantId` das entidades
novas: o interceptor aceita o `TenantId` informado quando não há tenant corrente. O código que trabalha para um tenant
por vez informa, em vez disso, o tenant do próprio escopo, e passa a ter o mesmo filtro e o mesmo carimbo de uma
requisição. Numa API com o `Tooark.AspNetCore`:

```csharp
await using var scope = scopeFactory.CreateAsyncScope();

scope.ServiceProvider.GetRequiredService<TenantContext>().SetTenantId(job.TenantId);

var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
// consultas filtradas pelo job.TenantId; as entidades novas o recebem
```

Num worker sem ASP.NET Core, implemente o `ITenantProvider` com uma propriedade que aceita valor, registre-o com escopo
(`AddTooarkEntityFrameworkCore<TUser, TTenant>`) e informe o tenant no início de cada job.

### Convenções nas raízes com tenant

Em cada raiz de hierarquia que implementa `ITenantEntity`, o `ApplyTooarkConventions(this)` adiciona:

- o filtro nomeado `Tooark.Tenant` (`ModelBuilderExtensions.TenantFilterName`);
- o filtro de excluídos como o filtro nomeado `Tooark.SoftDelete`, porque o Entity Framework Core 10 não aceita filtro
  nomeado e filtro sem nome na mesma entidade;
- o `TenantId` como token de concorrência, quando a entidade tem chave;
- um índice no `TenantId`, quando a entidade tem chave e a aplicação não declarou um índice que comece pelo
  `TenantId`. Toda consulta à entidade filtra pelo tenant, e sem o índice cada uma percorreria a tabela; um índice da
  aplicação como `HasIndex(p => new { p.TenantId, p.Nome })` já atende o filtro, e nenhum outro é adicionado.

O filtro fica na raiz e cobre os tipos derivados. A montagem do modelo falha com uma chave clara quando o isolamento
não pode ser garantido:

| Caso                                                                      | Chave                                          |
| ------------------------------------------------------------------------- | ---------------------------------------------- |
| `ApplyTooarkConventions()` sem o contexto, com entidades com tenant       | `Entities.Conventions.TenantContextRequired`   |
| A aplicação declarou um filtro sem nome numa entidade com tenant          | `Entities.Conventions.TenantAnonymousFilter`   |
| Um tipo com tenant abaixo de uma raiz de hierarquia sem tenant            | `Entities.Conventions.TenantRootNotSupported`  |
| `TenantId` ignorado, mapeado como propriedade de sombra ou fora do `Guid` | `Entities.Conventions.TenantPropertyNotMapped` |

Dê nome aos filtros da própria aplicação nas entidades com tenant, e desligue-os pelo nome:

```csharp
modelBuilder.Entity<Projeto>().HasQueryFilter("Ativo", projeto => projeto.Ativo);

modelBuilder.ApplyTooarkConventions(this);

// Três filtros: "Ativo", "Tooark.SoftDelete" e "Tooark.Tenant"
var comInativos = await context.Projetos.IgnoreQueryFilters(["Ativo"]).ToListAsync(cancellationToken);
```

Um modelo sem entidades com tenant recebe exatamente o que a sobrecarga sem o contexto aplica.

---

## 🔄 Tempos de Vida e AddDbContextPool

O interceptor é registrado como transitório e não guarda estado entre gravações. Ele é criado pelo provedor de serviços passado ao `AddTooarkInterceptors(sp)` e resolve o `ICurrentUser` nesse mesmo provedor a cada gravação. Qual provedor é esse depende de como o contexto é registrado:

| Registro                                                                       | Provedor recebido      | Tempo de vida do `ICurrentUser` que funciona |
| ------------------------------------------------------------------------------ | ---------------------- | -------------------------------------------- |
| `AddDbContext((sp, options) => ...)`                                           | O escopo da requisição | Com escopo, singleton ou transitório         |
| `AddDbContextPool`, `AddDbContextFactory`, `AddDbContext` com opções singleton | O provedor raiz        | Só singleton                                 |

Com as opções criadas no provedor raiz, registre o usuário atual como singleton **antes** do `AddTooarkEntityFrameworkCore`, para que o registro com escopo do pacote não aconteça:

```csharp
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<ICurrentUser, HttpContextCurrentUser>();
builder.Services.AddTooarkEntityFrameworkCore();

builder.Services.AddDbContextPool<AppDbContext>((sp, options) => options
  .UseNpgsql(connectionString)
  .AddTooarkInterceptors(sp));
```

Uma implementação sobre o `IHttpContextAccessor` é segura como singleton: o accessor é singleton e lê a requisição da chamada em curso.

Um `ICurrentUser` com escopo com as opções criadas no provedor raiz é um erro de configuração:

- com a validação de escopos ligada (o padrão do host do ASP.NET Core em Development), a gravação lança `Entities.Audit.CurrentUserNotResolved`;
- com a validação de escopos desligada, o container resolve o serviço com escopo no provedor raiz como uma instância única para a aplicação inteira, que não enxerga o estado da requisição. O pacote não consegue detectar esse caso: mantenha a validação de escopos ligada em desenvolvimento e registre o usuário como singleton.

O tenant segue outro caminho. Com o `AddDbContext`, o contexto recebe o `ITenantProvider` com escopo no construtor. Um
contexto em pool só recebe as opções, então o tenant é entregue a cada empréstimo: uma fábrica com escopo pega o
contexto do pool e entrega a ele o `ITenantProvider` da requisição, e o contexto o solta quando volta ao pool. O
interceptor lê o tenant do contexto (`ITenantDbContext`), então não precisa de nada com escopo do container:

```csharp
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), ITenantDbContext
{
  public ITenantProvider? TenantProvider { get; set; }

  // Lido a cada consulta, como no contexto fora do pool
  public Guid? CurrentTenantId => TenantProvider?.TenantId;

  public DbSet<Projeto> Projetos => Set<Projeto>();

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

public sealed class TenantDbContextFactory(IDbContextFactory<AppDbContext> pool, ITenantProvider tenantProvider)
{
  public AppDbContext CreateDbContext()
  {
    var context = pool.CreateDbContext();

    context.TenantProvider = tenantProvider;

    return context;
  }
}
```

```csharp
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<ICurrentUser, HttpContextCurrentUser>();
builder.Services.AddTooarkTenant();
builder.Services.AddTooarkEntityFrameworkCore();

builder.Services.AddPooledDbContextFactory<AppDbContext>((sp, options) => options
  .UseNpgsql(connectionString)
  .AddTooarkInterceptors(sp));

builder.Services.AddScoped<TenantDbContextFactory>();
builder.Services.AddScoped(sp => sp.GetRequiredService<TenantDbContextFactory>().CreateDbContext());
```

O contexto lê o tenant a cada consulta, então um contexto emprestado antes de o tenant ser resolvido — por um
resolvedor que o recebe, por exemplo — continua vendo o tenant da requisição. A receita depende das sobrescritas de
`Dispose` e `DisposeAsync`. Empreste o contexto só pela fábrica: um contexto pego direto do `IDbContextFactory` não
tem tenant e não vê nenhuma linha com tenant. Num contexto que não implementa o `ITenantDbContext`, o interceptor resolve o
`ITenantProvider` no provedor que recebeu, e um com escopo atrás de um pool lança `Entities.Tenant.ProviderNotResolved`.

---

## 🤖 Jobs em Segundo Plano

Um worker, um seeder ou um job agendado não tem usuário autenticado. Defina o `SystemUserId` e o interceptor o usa como autor. O `ICurrentUser` não precisa ser registrado:

```csharp
builder.Services.AddTooarkEntityFrameworkCore(options =>
{
  options.SystemUserId = Guid.Parse("00000000-0000-0000-0000-000000000001");
});

builder.Services.AddDbContext<AppDbContext>((sp, options) => options
  .UseNpgsql(connectionString)
  .AddTooarkInterceptors(sp));
```

Em uma aplicação que tem os dois — uma API com serviços hospedados — o usuário atual prevalece quando tem identificador, e o `SystemUserId` cobre o trabalho feito fora de uma requisição.

Fora de uma requisição também não há tenant corrente: as entidades com tenant não aparecem nas consultas até o job
desligar o filtro de tenant ou informar o tenant do escopo dele (veja
[Código administrativo e em segundo plano](#código-administrativo-e-em-segundo-plano)).

---

## 🧩 Com o Tooark.Mediator.EntityFrameworkCore

O [`Tooark.Mediator.EntityFrameworkCore`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Mediator.EntityFrameworkCore/README.pt-BR.md) leva o `SaveChanges` para o fim do pipeline do comando. O interceptor roda dentro desse `SaveChanges`, então os dois pacotes se combinam sem configuração extra:

```csharp
builder.Services.AddTooarkEntityFrameworkCore<HttpContextCurrentUser>();
builder.Services.AddDbContext<AppDbContext>((sp, options) => options
  .UseNpgsql(connectionString)
  .AddTooarkInterceptors(sp));

builder.Services.AddTooarkMediator(typeof(Program).Assembly);
builder.Services.AddTooarkMediatorUnitOfWork<AppDbContext>();
```

O handler altera a entidade e retorna, sem `SaveChanges` e sem `SetUpdatedBy`:

```csharp
public sealed class RenameProductHandler(AppDbContext context) : ICommandHandler<RenameProduct, Guid>
{
  public async Task<Guid> HandleAsync(RenameProduct request, CancellationToken cancellationToken = default)
  {
    var product = await context.Products.SingleAsync(p => p.Id == request.Id, cancellationToken);

    product.Rename(request.Name);

    // Sem SetUpdatedBy e sem SaveChanges: o pipeline salva e o interceptor carimba
    return product.Id;
  }
}
```

O handler que já chama o `SetUpdatedBy` continua funcionando: o interceptor reconhece o carimbo e a `Version` sobe uma vez. Na estratégia `Transaction`, o handler que salva mais de uma vez recebe um carimbo por gravação que alterou a entidade.

---

## 🚧 Limitações

- **Operações em lote.** O `ExecuteUpdate` e o `ExecuteDelete` não passam pelo `SaveChanges`: não há carimbo, não há exclusão lógica (o `ExecuteDelete` apaga as linhas), a `Version` não muda e nenhuma regra de tenant é conferida. Eles seguem os filtros de consulta: numa entidade com tenant alcançam só as linhas do tenant corrente, e nada sem tenant.
- **SQL direto.** O filtro de consulta vale para as consultas que o Entity Framework Core monta para a entidade. O SQL enviado direto ao banco enxerga todas as linhas e precisa filtrar a coluna `deleted` e o tenant por conta própria.
- **Tipos owned e filhos.** A alteração feita só em um tipo owned ou em uma entidade filha não marca o dono como modificado, então o dono não é carimbado. Chame o `SetUpdatedBy` no dono quando a alteração precisa contar como alteração do dono.
- **Entidades desconectadas.** A detecção compara os valores atuais com os originais. A entidade anexada com `Update()` toma os valores atuais como originais, então o interceptor a carimba. Não chame o `SetUpdatedBy` antes de anexar: em uma `DetailedEntity` o autor é substituído pelo usuário atual, e em uma entidade com `Version` a gravação falha com `DbUpdateConcurrencyException`, porque a versão tomada como original já não é a que está no banco.
- **Dependentes que não foram carregados.** A exclusão lógica não alcança os dependentes que não estão rastreados (veja [Cascata](#cascata)).
- **Índices únicos.** A linha excluída logicamente continua ocupando os valores dela em um índice único. Use um índice filtrado quando o valor precisa ficar disponível de novo.
- **`FileEntity.Type`.** O `EFileType` é uma classe, e o Entity Framework Core não a mapeia por convenção. O pacote não a configura: `modelBuilder.Entity<Attachment>().Property(a => a.Type).HasConversion(type => type.ToInt(), id => (EFileType)id)`.
- **Índices únicos e tenants.** Um índice único numa entidade com tenant vale entre todos os tenants. Inclua o `TenantId` nele (`HasIndex(p => new { p.TenantId, p.Codigo }).IsUnique()`) quando o valor é único por tenant; esse índice também substitui o que o pacote adicionaria.
- **As convenções de tenant mudam o modelo.** O índice e o token de concorrência no `TenantId` aparecem na próxima migração.
- **Mover uma linha para outro tenant.** O `TenantId` de uma linha gravada não muda pelo `SaveChanges`. Um preenchimento em massa ou uma mudança entre tenants passa pelo `ExecuteUpdate` com `IgnoreQueryFilters([ModelBuilderExtensions.TenantFilterName])`, ou pelo SQL.
- **Contextos sem o filtro de tenant.** O filtro só existe no contexto que chama `ApplyTooarkConventions(this)`. Um contexto que mapeia entidades com tenant sem chamar as convenções não tem filtro; o interceptor continua aplicando as regras de gravação nele.

---

## 📝 Exemplos de Uso

### Entidades

```csharp
using Tooark.Entities;

public sealed class Product : AuditableEntity
{
  private Product() { }

  public Product(string name) => Name = name;

  public string Name { get; private set; } = string.Empty;

  public void Rename(string name) => Name = name;
}
```

### Contexto

```csharp
using Microsoft.EntityFrameworkCore;
using Tooark.Entities.EntityFrameworkCore.Extensions;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
  public DbSet<Product> Products => Set<Product>();

  protected override void OnModelCreating(ModelBuilder modelBuilder)
  {
    modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

    modelBuilder.ApplyTooarkConventions();
  }
}
```

### Criar, atualizar e remover

```csharp
// Criada sem autor: o interceptor preenche CreatedById, CreatedAt, UpdatedById e UpdatedAt
var product = new Product("Caneta");

context.Products.Add(product);
await context.SaveChangesAsync(cancellationToken); // Version = 1

// Alterada sem SetUpdatedBy: o interceptor preenche UpdatedById e UpdatedAt
product.Rename("Caneta azul");
await context.SaveChangesAsync(cancellationToken); // Version = 2

// Removida: a linha fica, com Deleted, DeletedById e DeletedAt
context.Products.Remove(product);
await context.SaveChangesAsync(cancellationToken); // Version = 3
```

### Conflito de concorrência

```csharp
try
{
  await context.SaveChangesAsync(cancellationToken);
}
catch (DbUpdateConcurrencyException)
{
  // Outra requisição alterou a linha depois da leitura: recarregue e aplique a alteração de novo, ou devolva 409
}
```

---

## 📋 Dependências

| Pacote                                                                                                                                          | Versão | Uso                                                       |
| ----------------------------------------------------------------------------------------------------------------------------------------------- | ------ | --------------------------------------------------------- |
| [`Tooark.Entities`](https://www.nuget.org/packages/Tooark.Entities)                                                                             | 5.x    | Entidades base, métodos de auditoria, contratos de tenant |
| [`Tooark.Exceptions`](https://www.nuget.org/packages/Tooark.Exceptions)                                                                         | 5.x    | Erros de configuração e de autor ausente                  |
| [`Microsoft.EntityFrameworkCore`](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore)                                                 | 10.x   | Interceptor, rastreio de alterações e modelo              |
| [`Microsoft.Extensions.DependencyInjection.Abstractions`](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection.Abstractions) | 10.x   | Registro no container                                     |

O pacote integra o agregador `Tooark`, então quem instala `Tooark` já o recebe.

---

## 🎯 Boas Práticas

- Chame o `ApplyTooarkConventions()` por último no `OnModelCreating`.
- Use a sobrecarga `AddDbContext((sp, options) => ...)`, para que o interceptor receba o escopo da requisição.
- Mantenha a validação de escopos ligada em desenvolvimento: é ela que acusa um `ICurrentUser` com escopo atrás de um contexto em pool.
- Defina o `SystemUserId` em toda aplicação que grava fora de uma requisição, e use um identificador que exista na tabela de usuários quando houver chave estrangeira.
- Carregue os dependentes antes de remover um principal, quando eles precisam ser excluídos logicamente junto com ele.
- Trate a `DbUpdateConcurrencyException` onde entidades com `Version` são atualizadas.
- Não misture operações em lote com entidades que dependem dos campos de auditoria; quando uma atualização em lote for necessária, preencha as colunas de auditoria no mesmo comando.
- Nas entidades com tenant, desligue os filtros pelo nome: `IgnoreQueryFilters([ModelBuilderExtensions.TenantFilterName])` no código administrativo, `IgnoreQueryFilters([ModelBuilderExtensions.SoftDeleteFilterName])` para ler as excluídas do tenant corrente. O `IgnoreQueryFilters()` desliga os dois.
- Mantenha a configuração de cada tenant na aplicação, indexada pelo identificador interno do tenant.

---

## ⚠️ Códigos de Erro e Soluções

| Mensagem                                                        | Exceção                        | Descrição                                                                                    | Solução                                                                                                                               |
| --------------------------------------------------------------- | ------------------------------ | -------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------- |
| `Entities.Audit.CurrentUserRequired`                            | `InternalServerErrorException` | A gravação precisa de autor e não há usuário atual nem `SystemUserId`                        | Autentique o usuário, ou defina o `SystemUserId` para o trabalho feito fora de uma requisição                                         |
| `Entities.Audit.CurrentUserNotResolved`                         | `InternalServerErrorException` | O `ICurrentUser` não pôde ser resolvido no provedor informado ao `AddTooarkInterceptors`     | Com contexto em pool ou opções singleton, registre o `ICurrentUser` como singleton. Veja a `InnerException`                           |
| `Entities.Audit.InterceptorNotRegistered`                       | `InternalServerErrorException` | O `AddTooarkInterceptors` foi chamado sem o registro                                         | Chame o `AddTooarkEntityFrameworkCore` na coleção de serviços                                                                         |
| `Entities.Conventions.SoftDeleteRootNotSupported;{type};{root}` | `InternalServerErrorException` | Um tipo com exclusão lógica está abaixo de uma raiz de hierarquia que não a suporta          | Não mapeie a classe base do Tooark como raiz, ou faça a hierarquia começar em um tipo com exclusão lógica                             |
| `Entities.Conventions.TenantContextRequired;{type}`             | `InternalServerErrorException` | O `ApplyTooarkConventions()` foi chamado sem o contexto, e o modelo tem entidades com tenant | Implemente o `ITenantDbContext` no contexto e chame `ApplyTooarkConventions(this)`                                                    |
| `Entities.Conventions.TenantAnonymousFilter;{type}`             | `InternalServerErrorException` | A aplicação declarou um filtro de consulta sem nome numa entidade com tenant                 | Dê nome ao filtro: `HasQueryFilter("Nome", ...)`                                                                                      |
| `Entities.Conventions.TenantRootNotSupported;{type};{root}`     | `InternalServerErrorException` | Um tipo com tenant está abaixo de uma raiz de hierarquia sem tenant                          | Implemente o `ITenantEntity` na raiz da hierarquia                                                                                    |
| `Entities.Conventions.TenantPropertyNotMapped;{type}`           | `InternalServerErrorException` | O `TenantId` está ignorado, é propriedade de sombra ou não é `Guid`                          | Mapeie `public Guid TenantId { get; private set; }`                                                                                   |
| `Entities.Tenant.NotResolved;{type}`                            | `InternalServerErrorException` | Uma entidade com tenant foi incluída sem `TenantId`, e não há tenant corrente                | Resolva o tenant (usuário autenticado, `UseTooarkTenant`), informe-o no escopo do job, ou informe o `TenantId`                        |
| `Entities.Tenant.Mismatch;{type}`                               | `InternalServerErrorException` | A entidade pertence a outro tenant que não o corrente                                        | Grave só as linhas do tenant corrente; o código administrativo roda sem tenant corrente                                               |
| `Entities.Tenant.Changed;{type}`                                | `InternalServerErrorException` | O `TenantId` de uma linha gravada foi trocado                                                | Não mova linhas entre tenants pelo `SaveChanges`; veja [Limitações](#-limitações)                                                     |
| `Entities.Tenant.ProviderNotResolved`                           | `InternalServerErrorException` | O `ITenantProvider` não pôde ser resolvido no provedor informado ao `AddTooarkInterceptors`  | Implemente o `ITenantDbContext` no contexto, ou registre o `ITenantProvider` como singleton atrás de um pool. Veja a `InnerException` |

A `DbUpdateConcurrencyException` vem do Entity Framework Core, quando a linha foi alterada ou apagada por outra pessoa depois da leitura.

---

## 🤝 Contribuindo

Contribuições são bem-vindas! Comece pelo
[CONTRIBUTING.md](https://github.com/Tooark/nuget-tooark/blob/main/CONTRIBUTING.md) — ele cobre o fluxo de
desenvolvimento, as convenções de código e de commit e o checklist de pull request. Bugs e pedidos de
funcionalidade entram pelos [templates de issue](https://github.com/Tooark/nuget-tooark/issues/new/choose) do
repositório [Tooark](https://github.com/Tooark/nuget-tooark).

Ao participar, você concorda com o
[Código de Conduta](https://github.com/Tooark/nuget-tooark/blob/main/CODE_OF_CONDUCT.md).

---

## 🆘 Ajuda & Segurança

- ❓ **Dúvidas, bugs e ideias** — veja o
  [SUPPORT.md](https://github.com/Tooark/nuget-tooark/blob/main/SUPPORT.md) para escolher o canal certo
- 🔒 **Vulnerabilidades de segurança** — **não** abra issue pública; siga o
  [SECURITY.md](https://github.com/Tooark/nuget-tooark/blob/main/SECURITY.md)

---

## 💖 Apoie

Se o Tooark ajuda nos seus projetos, considere apoiar o desenvolvimento:

- 💙 [GitHub Sponsors](https://github.com/sponsors/paulosfjunior)
- ☕ [Ko-fi](https://ko-fi.com/paulosfjunior)

Cada contribuição ajuda a manter o projeto ativo e em evolução. Obrigado! 🙏

---

## 📄 Licença

Este projeto está licenciado sob a [Licença BSD 3-Clause](https://github.com/Tooark/nuget-tooark/blob/main/LICENSE).
