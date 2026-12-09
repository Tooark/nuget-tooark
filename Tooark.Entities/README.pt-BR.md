# Tooark.Entities

Biblioteca com entidades base para aplicações .NET, incluindo suporte a identificadores únicos, auditoria, controle de versão e exclusão lógica, e os contratos do isolamento por tenant.

📖 **Documentação:** [Tooark.Entities no site](https://tooark.com/nuget-tooark/pt-BR/packages/tooark.entities.html) · [Todos os pacotes](https://tooark.com/nuget-tooark/pt-BR/) · [Referência da API](https://tooark.com/nuget-tooark/pt-BR/api/index.html)

🌍 **Idiomas:** [🇺🇸 English](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Entities/README.md) · 🇧🇷 **Português (este arquivo)**

---

## 📑 Conteúdo

- [Conteúdo do Pacote](#-conteúdo-do-pacote)
- [Instalação](#-instalação)
- [Configuração](#️-configuração)
- [Entidades (Detalhes)](#-entidades-detalhes)
- [Interfaces de Tenant](#-interfaces-de-tenant)
- [Exemplos de Uso](#-exemplos-de-uso)
- [Dependências](#-dependências)
- [Códigos de Erro, Notificações e Soluções](#️-códigos-de-erro-notificações-e-soluções)
- [Contribuindo](#-contribuindo)
- [Ajuda & Segurança](#-ajuda--segurança)
- [Apoie](#-apoie)
- [Licença](#-licença)

---

## 📦 Conteúdo do Pacote

### Entidades

| Classe                                        | Descrição                                                                                                                                         |
| --------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------- |
| [`BaseEntity`](#baseentity)                   | Identificador único + suporte a notificações/validações                                                                                           |
| [`InitialEntity`](#initialentity)             | Informações de criação (`CreatedById`/`CreatedAt`)                                                                                                |
| [`DetailedEntity`](#detailedentity)           | Informações de atualização (`UpdatedById`/`UpdatedAt`)                                                                                            |
| [`VersionedEntity`](#versionedentity)         | Controle de versão (`Version`) incrementada em atualizações                                                                                       |
| [`SoftDeletableEntity`](#softdeletableentity) | Exclusão lógica simples (`Deleted`) + atualização via `UpdatedById`                                                                               |
| [`AuditableEntity`](#auditableentity)         | Auditoria completa: versão (`Version`) + exclusão(`Deleted`)/restauração com usuário/data (`DeletedById`/`DeletedAt`/`RestoredById`/`RestoredAt`) |
| [`FileEntity`](#fileentity)                   | Entidade base para arquivos (`FileName`, `Title`, `Link`, `FileFormat`, `Type`, `Size`)                                                           |

### Value Objects usados nas entidades

As entidades recebem Value Objects do pacote `Tooark.ValueObjects` — `CreatedBy`, `UpdatedBy`,
`DeletedBy`, `RestoredBy`, `FileStorage` e `Title` — e guardam o valor já convertido. O que entra é o
objeto de valor (`CreatedBy`); o que a entidade expõe é o `Guid` (`CreatedById`).

### Interfaces de capacidade

| Interface        | Implementada por                         | Descrição                                           |
| ---------------- | ---------------------------------------- | --------------------------------------------------- |
| `ISoftDeletable` | `SoftDeletableEntity`, `AuditableEntity` | A entidade suporta exclusão lógica (`bool Deleted`) |
| `IVersioned`     | `VersionedEntity`, `AuditableEntity`     | A entidade tem versão (`long Version`)              |

As três classes herdam de `DetailedEntity` lado a lado, então as interfaces reconhecem a exclusão lógica e a versão sem
testar cada classe: `entity is ISoftDeletable`. Elas ficam no namespace `Tooark.Entities.Interfaces`. O
[`Tooark.Entities.EntityFrameworkCore`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Entities.EntityFrameworkCore/README.pt-BR.md#-convenções)
aplica por elas o filtro de excluídos e o token de concorrência. Uma entidade da aplicação que as implementa sem uma
das classes base recebe o filtro e o token, mas não tem autor na exclusão lógica nem incremento automático da versão.
O `Deleted` dela precisa estar mapeado como `bool`: sem ele, as convenções e o interceptor lançam exceção em vez de
apagar a linha.

### Interfaces de tenant

| Interface                             | Descrição                                                                    |
| ------------------------------------- | ---------------------------------------------------------------------------- |
| [`ITenantEntity`](#itenantentity)     | Marca a entidade que pertence a um tenant (`Guid TenantId`)                  |
| [`ITenantProvider`](#itenantprovider) | Informa o tenant corrente (`Guid? TenantId`), ou `null` quando não há tenant |

---

## 🔧 Instalação

```bash
dotnet add package Tooark.Entities
```

---

## ⚙️ Configuração

Não há configuração adicional.

### Como as operações de escrita reagem a valor inválido

Os métodos `Set*` **lançam `BadRequestException`** e **não deixam notificação na entidade**. Uma chamada
recusada não altera nada: a entidade segue íntegra e a chamada seguinte, se correta, é aceita
normalmente.

```csharp
using Tooark.Entities;
using Tooark.Exceptions;

public static class Exemplo
{
  public static void Excluir(AuditableEntity entidade, Guid usuario)
  {
    try
    {
      // Recusada: o identificador é vazio
      entidade.SetDeleted(Guid.Empty);
    }
    catch (BadRequestException)
    {
      // A entidade não guardou nada da chamada recusada e segue íntegra
    }

    // Aceita normalmente
    entidade.SetDeleted(usuario);
  }
}
```

A exceção do valor ausente é diferente da do valor inválido: `null` produz `Field.Required;<campo>`, e
valor presente mas reprovado produz `Field.Invalid;<campo>`.

O `SetId` do `BaseEntity` segue a mesma regra desde a v4.10.0: lança `BadRequestException` com `T.ENT.BAS1` para
identificador vazio e `T.ENT.BAS2` quando a entidade já tem outro identificador. Até a v4.9.0 ele acumulava
notificação, e um identificador recusado passava despercebido se ninguém conferisse o `IsValid`.

Já `ValidateNotDeleted()` acumula notificação de propósito — é o método para checar sem interromper o
fluxo. Quem quer interromper usa `EnsureNotDeleted()`, que lança.

---

## 🧩 Entidades (Detalhes)

### BaseEntity

- **Propriedades**
  - `Id` (Guid) — coluna `id` (`uuid`)
- **Construtores (para classes derivadas)**
  - `BaseEntity()` — gera `Id` automaticamente
  - `BaseEntity(Guid id)` — define `Id` determinístico (seed/testes/factories)
- **Observações**
  - O `Id` tem setter privado. Classes derivadas definem o identificador pelo `SetId` protegido, que lança
    `BadRequestException` para `Guid.Empty` (`T.ENT.BAS1`) e para a troca da identidade de uma entidade já
    criada (`T.ENT.BAS2`). Informar de novo o mesmo identificador é aceito, sem efeito.
  - O construtor sem parâmetros já gera um `Id`, e os construtores que recebem só o criador também. Uma
    classe derivada que chama o `SetId` depois de um deles recebe `T.ENT.BAS2`. Para criar a entidade com um
    identificador informado, use o construtor que recebe o `id`: toda classe base tem um.
  - A igualdade compara **tipo e identificador**: entidades de tipos diferentes com o mesmo `Id` não
    são iguais. A comparação aceita herança nos dois sentidos, para não quebrar com os proxies de
    carregamento tardio do Entity Framework.
  - [Exemplos de Uso](#entidade-base).

### InitialEntity

- **Propriedades**
  - `CreatedById` (Guid) — coluna `created_by` (`uuid`)
  - `CreatedAt` (DateTime/UTC) — coluna `created_at` (`timestamp with time zone`)
- **Construtores (para classes derivadas)**
  - `InitialEntity()` — gera `Id`, sem criador (Entity Framework)
  - `InitialEntity(CreatedBy createdById)` — gera `Id` e registra o criador
  - `InitialEntity(Guid id, CreatedBy createdById)` — usa o `Id` informado e registra o criador
- **Métodos**
  - `SetCreatedBy(CreatedBy createdById)`
- **Observações**
  - Herda de `BaseEntity`.
  - Não há construtor só com o `id`: o `CreatedBy` converte implicitamente de `Guid`, então o
    `: base(algumGuid)` de uma classe derivada continua significando o criador.
  - `SetCreatedBy` recebe o Value Object `CreatedBy`, que aceita conversão implícita a partir de `Guid`.
  - Em caso de dados inválidos, lança `BadRequestException`.
  - [Exemplos de Uso](#entidade-inicial).

### DetailedEntity

- **Propriedades**
  - `UpdatedById` (Guid) — coluna `updated_by` (`uuid`)
  - `UpdatedAt` (DateTime/UTC) — coluna `updated_at` (`timestamp with time zone`)
- **Construtores (para classes derivadas)**
  - `DetailedEntity()`, `DetailedEntity(CreatedBy createdById)` e `DetailedEntity(Guid id, CreatedBy createdById)`
- **Métodos**
  - `SetCreatedBy(CreatedBy createdById)` — define também `UpdatedById` e `UpdatedAt`, iguais aos da criação
  - `SetUpdatedBy(UpdatedBy updatedById)`
- **Observações**
  - Herda de `InitialEntity`.
  - `SetUpdatedBy` recebe o Value Object `UpdatedBy`, que aceita conversão implícita a partir de `Guid`.
  - Em caso de dados inválidos, lança `BadRequestException`.
  - [Exemplos de Uso](#entidade-detalhada).

### VersionedEntity

- **Propriedades**
  - `Version` (long) — coluna `version` (`bigint`), valor padrão `1`
- **Construtores (para classes derivadas)**
  - `VersionedEntity()`, `VersionedEntity(CreatedBy createdById)` e `VersionedEntity(Guid id, CreatedBy createdById)`
- **Métodos**
  - `SetUpdatedBy(UpdatedBy updatedById)` — atualiza e incrementa a versão
- **Observações**
  - Herda de `DetailedEntity` e implementa `IVersioned`.
  - Em caso de dados inválidos, lança `BadRequestException`.
  - [Exemplos de Uso](#entidade-versionada).

### SoftDeletableEntity

- **Propriedades**
  - `Deleted` (bool) — coluna `deleted` (`bool`), valor padrão `false`
- **Construtores (para classes derivadas)**
  - `SoftDeletableEntity()`, `SoftDeletableEntity(CreatedBy createdById)` e `SoftDeletableEntity(Guid id, CreatedBy createdById)`
- **Métodos**
  - `ValidateNotDeleted()` — valida se não está deletada e adiciona notificação
  - `EnsureNotDeleted()` — lança exception se estiver deletada
  - `SetDeleted(UpdatedBy changedById)` — marca como deletada e atualiza; ignorada se já estiver deletada
  - `SetRestored(UpdatedBy changedById)` — restaura e atualiza; ignorada se não estiver deletada
- **Observações**
  - Herda de `DetailedEntity` e implementa `ISoftDeletable`.
  - Em caso de dados inválidos, lança `BadRequestException`.
  - [Exemplos de Uso](#entidade-deletável).

### AuditableEntity

- **Propriedades**
  - `Version` (long)
  - `Deleted` (bool)
  - `DeletedById` (Guid?) — coluna `deleted_by` (`uuid`)
  - `DeletedAt` (DateTime?) — coluna `deleted_at` (`timestamp with time zone`)
  - `RestoredById` (Guid?) — coluna `restored_by` (`uuid`)
  - `RestoredAt` (DateTime?) — coluna `restored_at` (`timestamp with time zone`)
- **Construtores (para classes derivadas)**
  - `AuditableEntity()`, `AuditableEntity(CreatedBy createdById)` e `AuditableEntity(Guid id, CreatedBy createdById)`
- **Métodos**
  - `ValidateNotDeleted()` — valida se não está deletada e adiciona notificação
  - `EnsureNotDeleted()` — lança exception se estiver deletada
  - `SetUpdatedBy(UpdatedBy updatedById)` — atualiza e incrementa a versão
  - `SetDeleted(DeletedBy deletedById)` — marca como deletada, registra o usuário e a data da exclusão, atualiza `UpdatedById`/`UpdatedAt` e incrementa a versão; ignorada se já estiver deletada
  - `SetRestored(RestoredBy restoredById)` — restaura, registra o usuário e a data da restauração, atualiza `UpdatedById`/`UpdatedAt` e incrementa a versão; ignorada se não estiver deletada. `DeletedById` e `DeletedAt` guardam a última exclusão
- **Observações**
  - Herda de `DetailedEntity` e implementa `IVersioned` e `ISoftDeletable`. Não herda de `VersionedEntity` nem de `SoftDeletableEntity`: para reconhecer a capacidade, teste as interfaces, e não essas classes.
  - Em caso de dados inválidos, lança `BadRequestException`.
  - [Exemplos de Uso](#entidade-auditável).

### FileEntity

- **Propriedades**
  - `FileName` (string) — coluna `file_name` (`text`)
  - `Title` (string) — coluna `title` (`varchar(255)`)
  - `Link` (string) — coluna `link` (`text`)
  - `FileFormat` (string?) — coluna `file_format` (`varchar(10)`)
  - `Type` (EFileType) — coluna `type` (`int`)
  - `Size` (long) — coluna `size` (`bigint`)
- **Construtores (para classes derivadas)**
  - `FileEntity()` — gera `Id`, sem arquivo nem criador (Entity Framework)
  - `FileEntity(FileStorage file, Title title, CreatedBy createdById)`
  - `FileEntity(FileStorage file, Title title, string fileFormat, EFileType type, long size, CreatedBy createdById)`
  - `FileEntity(Guid id, FileStorage file, Title title, CreatedBy createdById)`
  - `FileEntity(Guid id, FileStorage file, Title title, string fileFormat, EFileType type, long size, CreatedBy createdById)`
- **Observações**
  - Herda de `InitialEntity`.
  - `FileStorage` e `Title` são Value Objects. Em caso de dados inválidos, lança `BadRequestException`.
  - [Exemplos de Uso](#entidade-de-arquivo).

---

## 🏢 Interfaces de Tenant

O pacote define os dois contratos do isolamento por tenant, no namespace `Tooark.Entities.Interfaces`. Eles só
descrevem o tenant. O isolamento em si — preencher o tenant das linhas novas, recusar a gravação em outro tenant e
filtrar as consultas — fica com o
[`Tooark.Entities.EntityFrameworkCore`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Entities.EntityFrameworkCore/README.pt-BR.md#-isolamento-por-tenant),
e o [`Tooark.AspNetCore`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.AspNetCore/README.pt-BR.md#resolução-do-tenant)
resolve o tenant de cada requisição a partir do usuário autenticado. Os contratos ficam aqui, num pacote sem
referência ao Entity Framework Core nem ao ASP.NET Core, para que todo pacote que lê o tenant use a mesma interface.

### ITenantEntity

- **Propriedade**
  - `TenantId` (Guid) — o identificador interno do tenant dono da linha
- **Observações**
  - Declare na entidade como `public Guid TenantId { get; private set; }`. O setter privado impede que o código da
    aplicação mova uma linha para outro tenant; o Entity Framework Core continua conseguindo preenchê-la.
  - O valor é o `Guid` interno do tenant, como o `Id` das entidades do Tooark, e não o identificador usado pelo
    provedor de identidade (a claim `tid` do Microsoft Entra ID, a `org_id` do Auth0). O identificador externo é
    mapeado para o interno quando o tenant é resolvido.
  - Combina com qualquer classe base: `AuditableEntity, ITenantEntity`, `DetailedEntity, ITenantEntity` e assim por
    diante.
  - `Guid.Empty` indica que a entidade nova ainda não recebeu um tenant.
  - Implemente em toda entidade que guarda dados de um cliente, inclusive nos filhos cujo pai já tem tenant: o filtro
    vale para a entidade consultada, e um filho sem tenant é lido por qualquer tenant (veja
    [Tabelas sem tenant](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Entities.EntityFrameworkCore/README.pt-BR.md#tabelas-sem-tenant)).
  - [Exemplos de Uso](#entidade-com-tenant).

### ITenantProvider

- **Propriedade**
  - `TenantId` (Guid?) — o tenant corrente, ou `null` quando não há tenant
- **Observações**
  - `null` cobre a requisição sem usuário autenticado, o identificador externo que não corresponde a nenhum tenant e o
    código administrativo ou em segundo plano. Sem tenant, as consultas filtradas por tenant não devolvem nada (falha
    fechada). `Guid.Empty` conta como ausente.
  - Numa API, o `Tooark.AspNetCore` traz uma implementação resolvida uma vez por requisição (`AddTooarkTenant`). Num
    worker, a implementação é da aplicação.
  - A configuração de cada tenant (plano, limites, chaves) continua na aplicação: o provedor só informa qual é o
    tenant corrente.

---

## 📝 Exemplos de Uso

### [Entidade Base](#baseentity)

```csharp
using Tooark.Entities;

public class Produto : BaseEntity
{
  public Produto() { }
  public Produto(Guid id) : base(id) { }

  public string Nome { get; set; } = string.Empty;
  public decimal Valor { get; set; }
}

public class Program
{
  public static void Main()
  {
    var produto = new Produto
    {
      Nome = "Produto A",
      Valor = 100.0m
    };

    var idGerado = produto.Id;
    var produtoDeterministico = new Produto(Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"));
  }
}
```

### Entidade com auditoria e identificador informado

O identificador vai para o construtor da base, junto com o criador. Não chame o `SetId` depois de um
construtor que já gerou um: ele lança `T.ENT.BAS2`.

```csharp
using Tooark.Entities;
using Tooark.ValueObjects;

public class Pedido : AuditableEntity
{
  // Entity Framework
  private Pedido() { }

  // Identificador gerado pela entidade
  public Pedido(CreatedBy createdById) : base(createdById) { }

  // Identificador informado por quem chama (chave de idempotência, importação, id gerado no cliente)
  public Pedido(Guid id, CreatedBy createdById) : base(id, createdById) { }
}

var pedido = new Pedido(Guid.CreateVersion7(), usuarioAtualId);
```

### [Entidade Inicial](#initialentity)

```csharp
using Tooark.Entities;

public class Produto : InitialEntity
{
  public string Nome { get; set; } = string.Empty;
  public decimal Valor { get; set; }
}

public class Program
{
  public static void Main()
  {
    var produto = new Produto
    {
      Nome = "Produto A",
      Valor = 100.0m
    };

    // SetCreatedBy recebe CreatedBy (Value Object), mas Guid converte implicitamente.
    produto.SetCreatedBy(Guid.NewGuid());
  }
}
```

### [Entidade Detalhada](#detailedentity)

```csharp
using Tooark.Entities;

public class Produto : DetailedEntity
{
  public string Nome { get; set; } = string.Empty;
  public decimal Valor { get; set; }
}

public class Program
{
  public static void Main()
  {
    var produto = new Produto
    {
      Nome = "Produto A",
      Valor = 100.0m
    };

    produto.SetCreatedBy(Guid.NewGuid());
    produto.SetUpdatedBy(Guid.NewGuid());
  }
}
```

### [Entidade Versionada](#versionedentity)

```csharp
using Tooark.Entities;

public class Produto : VersionedEntity
{
  public string Nome { get; set; } = string.Empty;
  public decimal Valor { get; set; }
}

public class Program
{
  public static void Main()
  {
    var produto = new Produto
    {
      Nome = "Produto A",
      Valor = 100.0m
    };

    produto.SetCreatedBy(Guid.NewGuid());
    produto.SetUpdatedBy(Guid.NewGuid());

    var version = produto.Version;
  }
}
```

### [Entidade Deletável](#softdeletableentity)

```csharp
using Tooark.Entities;

public class Produto : SoftDeletableEntity
{
  public string Nome { get; set; } = string.Empty;
  public decimal Valor { get; set; }
}

public class Program
{
  public static void Main()
  {
    var produto = new Produto
    {
      Nome = "Produto A",
      Valor = 100.0m
    };

    produto.SetCreatedBy(Guid.NewGuid());
    produto.SetDeleted(Guid.NewGuid());
    produto.SetRestored(Guid.NewGuid());
  }
}
```

### [Entidade Auditável](#auditableentity)

```csharp
using Tooark.Entities;

public class Produto : AuditableEntity
{
  public string Nome { get; set; } = string.Empty;
  public decimal Valor { get; set; }
}

public class Program
{
  public static void Main()
  {
    var produto = new Produto
    {
      Nome = "Produto A",
      Valor = 100.0m
    };

    produto.SetCreatedBy(Guid.NewGuid());
    produto.SetUpdatedBy(Guid.NewGuid());
    produto.SetDeleted(Guid.NewGuid());
    produto.SetRestored(Guid.NewGuid());
  }
}
```

### [Entidade de Arquivo](#fileentity)

```csharp
using Tooark.Entities;
using Tooark.Enums;
using Tooark.ValueObjects;

public class Arquivo : FileEntity
{
  public Arquivo(string link, string name, string title, Guid createdById)
    : base(new FileStorage(link, name), new Title(title), new CreatedBy(createdById))
  { }

  public Arquivo(string link, string name, string title, string fileFormat, EFileType type, long size, Guid createdById)
    : base(new FileStorage(link, name), new Title(title), fileFormat, type, size, createdById)
  { }
}

public class Program
{
  public static void Main()
  {
    var arquivo = new Arquivo(
      link: "https://bucket.com/arquivo.pdf",
      name: "Arquivo.pdf",
      title: "Arquivo de teste",
      createdById: Guid.NewGuid()
    );

    var arquivoDetalhado = new Arquivo(
      link: "https://bucket.com/arquivo.pdf",
      name: "Arquivo.pdf",
      title: "Arquivo de teste",
      fileFormat: "pdf",
      type: EFileType.Document,
      size: 1024,
      createdById: Guid.NewGuid()
    );
  }
}
```

### Entidade com tenant

```csharp
using Tooark.Entities;
using Tooark.Entities.Interfaces;

public sealed class Projeto : AuditableEntity, ITenantEntity
{
  private Projeto() { }

  public Projeto(string nome) => Nome = nome;

  // Preenchido com o tenant corrente quando a entidade é adicionada (Tooark.Entities.EntityFrameworkCore)
  public Guid TenantId { get; private set; }

  public string Nome { get; private set; } = string.Empty;
}
```

Um worker que processa os jobs de um tenant por vez implementa o provedor e informa o tenant no escopo de cada job:

```csharp
using Tooark.Entities.Interfaces;

public sealed class TenantDoJob : ITenantProvider
{
  public Guid? TenantId { get; set; }
}
```

---

## 📋 Dependências

| Pacote                                                                        | Versão | Descrição                                                 |
| ----------------------------------------------------------------------------- | ------ | --------------------------------------------------------- |
| [`Tooark.Enums`](https://www.nuget.org/packages/Tooark.Enums)                 | 5.x    | Tipos compartilhados, como o `EFileType`                  |
| [`Tooark.Exceptions`](https://www.nuget.org/packages/Tooark.Exceptions)       | 5.x    | `BadRequestException`, lançada pelas operações de escrita |
| [`Tooark.Notifications`](https://www.nuget.org/packages/Tooark.Notifications) | 5.x    | Base de notificações das entidades                        |
| [`Tooark.Validations`](https://www.nuget.org/packages/Tooark.Validations)     | 5.x    | Regras usadas na validação do `FileEntity`                |
| [`Tooark.ValueObjects`](https://www.nuget.org/packages/Tooark.ValueObjects)   | 5.x    | Objetos de valor recebidos pelos construtores e métodos   |

---

## ⚠️ Códigos de Erro, Notificações e Soluções

Os códigos de erro para notificações seguem o padrão `T.ENT.<SIGLA><N>` (ex.: `T.ENT.BAS1`).

Códigos emitidos pelas entidades:

| Código       | Emissor                                                       | Situação                            |
| ------------ | ------------------------------------------------------------- | ----------------------------------- |
| `T.ENT.BAS1` | `BaseEntity.SetId` e os construtores com `id`                 | Identificador vazio                 |
| `T.ENT.BAS2` | `BaseEntity.SetId`                                            | Tentativa de trocar o identificador |
| `T.ENT.INI1` | `InitialEntity.SetCreatedBy`                                  | Autoria da criação já registrada    |
| `T.ENT.SOF1` | `SoftDeletableEntity.ValidateNotDeleted` e `EnsureNotDeleted` | Registro excluído logicamente       |
| `T.ENT.AUD1` | `AuditableEntity.ValidateNotDeleted` e `EnsureNotDeleted`     | Registro excluído logicamente       |

O código acompanha a notificação, esteja ela registrada na entidade ou transportada pela exceção. As
mensagens que vêm dos objetos de valor — `Field.Invalid;CreatedBy` e as demais — são emitidas pelo
`Tooark.ValueObjects` com as regras do `Tooark.Validations` e carregam um código `T.VLD.*`, não um `T.ENT.*`.
Repare que o link reprovado do `FileEntity` reporta `ProtocolHttp`, que é o objeto de valor interno do
`FileStorage`, e não `FileStorage`.

Tabela de erros/notificações:

| Entidade              | Mensagem                        | Descrição                           | Solução                                                                  | Retorno      |
| --------------------- | ------------------------------- | ----------------------------------- | ------------------------------------------------------------------------ | ------------ |
| `BaseEntity`          | `Field.Empty;Id`                | Identificador vazio                 | Defina um identificador válido para a entidade                           | Exception    |
| `BaseEntity`          | `Field.ChangeBlocked;Id`        | Identificador não pode ser alterado | Passe o identificador ao construtor da base em vez de chamar o `SetId`   | Exception    |
| `InitialEntity`       | `Field.ChangeBlocked;CreatedBy` | Criador já registrado               | A autoria da criação é definida uma única vez; não a redefina            | Exception    |
| `InitialEntity`       | `Field.Invalid;CreatedBy`       | Campo do Criador inválido           | Informe um criador válido                                                | Exception    |
| `DetailedEntity`      | `Field.ChangeBlocked;CreatedBy` | Criador já registrado               | A autoria da criação é definida uma única vez; não a redefina            | Exception    |
| `DetailedEntity`      | `Field.Invalid;CreatedBy`       | Campo do Criador inválido           | Informe um criador válido                                                | Exception    |
| `DetailedEntity`      | `Field.Invalid;UpdatedBy`       | Campo do Atualizador inválido       | Informe um atualizador válido                                            | Exception    |
| `VersionedEntity`     | `Field.ChangeBlocked;CreatedBy` | Criador já registrado               | A autoria da criação é definida uma única vez; não a redefina            | Exception    |
| `VersionedEntity`     | `Field.Invalid;CreatedBy`       | Campo do Criador inválido           | Informe um criador válido                                                | Exception    |
| `VersionedEntity`     | `Field.Invalid;UpdatedBy`       | Campo do Atualizador inválido       | Informe um atualizador válido                                            | Exception    |
| `SoftDeletableEntity` | `Field.ChangeBlocked;CreatedBy` | Criador já registrado               | A autoria da criação é definida uma única vez; não a redefina            | Exception    |
| `SoftDeletableEntity` | `Field.Invalid;CreatedBy`       | Campo do Criador inválido           | Informe um criador válido                                                | Exception    |
| `SoftDeletableEntity` | `Field.Invalid;UpdatedBy`       | Campo do Atualizador inválido       | Informe um atualizador válido                                            | Exception    |
| `SoftDeletableEntity` | `Record.Deleted`                | Registro deletado                   | Analise se é necessário restaurar o registro antes de realizar operações | Notification |
| `SoftDeletableEntity` | `Record.Deleted`                | Registro deletado                   | Restaure o registro se necessário antes de realizar operações            | Exception    |
| `AuditableEntity`     | `Field.ChangeBlocked;CreatedBy` | Criador já registrado               | A autoria da criação é definida uma única vez; não a redefina            | Exception    |
| `AuditableEntity`     | `Field.Invalid;CreatedBy`       | Campo do Criador inválido           | Informe um criador válido                                                | Exception    |
| `AuditableEntity`     | `Field.Invalid;UpdatedBy`       | Campo do Atualizador inválido       | Informe um atualizador válido                                            | Exception    |
| `AuditableEntity`     | `Field.Invalid;DeletedBy`       | Campo do Deletador inválido         | Informe um deletador válido                                              | Exception    |
| `AuditableEntity`     | `Field.Invalid;RestoredBy`      | Campo do Restaurador inválido       | Informe um restaurador válido                                            | Exception    |
| `AuditableEntity`     | `Record.Deleted`                | Registro deletado                   | Analise se é necessário restaurar o registro antes de realizar operações | Notification |
| `AuditableEntity`     | `Record.Deleted`                | Registro deletado                   | Restaure o registro se necessário antes de realizar operações            | Exception    |
| `FileEntity`          | `Field.ChangeBlocked;CreatedBy` | Criador já registrado               | A autoria da criação é definida uma única vez; não a redefina            | Exception    |
| `FileEntity`          | `Field.Invalid;CreatedBy`       | Campo do Criador inválido           | Informe um criador válido                                                | Exception    |
| `FileEntity`          | `Field.Invalid;ProtocolHttp`    | Link do arquivo inválido            | Informe um link HTTP ou HTTPS válido                                     | Exception    |
| `FileEntity`          | `Field.Invalid;Title`           | Título do arquivo inválido          | Informe um título válido                                                 | Exception    |
| `FileEntity`          | `Field.Required;FileStorage`    | Arquivo não informado               | Informe o `FileStorage` do arquivo                                       | Exception    |
| `FileEntity`          | `Field.Required;Title`          | Título não informado                | Informe o `Title` do arquivo                                             | Exception    |
| `FileEntity`          | `Field.Required;FileFormat`     | Formato do arquivo não informado    | Informe o formato do arquivo                                             | Exception    |
| `FileEntity`          | `Field.Invalid;Size`            | Tamanho do arquivo negativo         | Informe um tamanho maior ou igual a zero                                 | Exception    |

Vale para todas as entidades: argumento **nulo** produz `Field.Required;<campo>` — `CreatedBy`,
`UpdatedBy`, `DeletedBy` ou `RestoredBy`, conforme a operação — como `Exception`.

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
