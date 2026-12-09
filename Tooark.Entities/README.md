# Tooark.Entities

Library with base entities for .NET applications, including support for unique identifiers, auditing, versioning and soft delete, and the contracts of tenant isolation.

📖 **Docs:** [Tooark.Entities on the site](https://tooark.com/nuget-tooark/packages/tooark.entities.html) · [All packages](https://tooark.com/nuget-tooark/) · [API reference](https://tooark.com/nuget-tooark/api/index.html)

🌍 **Languages:** 🇺🇸 **English (this file)** · [🇧🇷 Português](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Entities/README.pt-BR.md)

---

## 📑 Contents

- [Package Contents](#-package-contents)
- [Installation](#-installation)
- [Configuration](#️-configuration)
- [Entities (Details)](#-entities-details)
- [Tenant Interfaces](#-tenant-interfaces)
- [Usage Examples](#-usage-examples)
- [Dependencies](#-dependencies)
- [Error Codes, Notifications and Solutions](#️-error-codes-notifications-and-solutions)
- [Contributing](#-contributing)
- [Help & Security](#-help--security)
- [Support](#-support)
- [License](#-license)

---

## 📦 Package Contents

### Entities

| Class                                         | Description                                                                                                                                  |
| --------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------- |
| [`BaseEntity`](#baseentity)                   | Unique identifier + notification/validation support                                                                                          |
| [`InitialEntity`](#initialentity)             | Creation information (`CreatedById`/`CreatedAt`)                                                                                             |
| [`DetailedEntity`](#detailedentity)           | Update information (`UpdatedById`/`UpdatedAt`)                                                                                               |
| [`VersionedEntity`](#versionedentity)         | Versioning (`Version`) incremented on updates                                                                                                |
| [`SoftDeletableEntity`](#softdeletableentity) | Simple soft delete (`Deleted`) + update through `UpdatedById`                                                                                |
| [`AuditableEntity`](#auditableentity)         | Full auditing: version (`Version`) + deletion (`Deleted`)/restoration with user/date (`DeletedById`/`DeletedAt`/`RestoredById`/`RestoredAt`) |
| [`FileEntity`](#fileentity)                   | Base entity for files (`FileName`, `Title`, `Link`, `FileFormat`, `Type`, `Size`)                                                            |

### Value Objects used by the entities

The entities receive Value Objects from the `Tooark.ValueObjects` package — `CreatedBy`, `UpdatedBy`,
`DeletedBy`, `RestoredBy`, `FileStorage` and `Title` — and keep the already converted value. What goes in
is the value object (`CreatedBy`); what the entity exposes is the `Guid` (`CreatedById`).

### Capability interfaces

| Interface        | Implemented by                           | Description                                      |
| ---------------- | ---------------------------------------- | ------------------------------------------------ |
| `ISoftDeletable` | `SoftDeletableEntity`, `AuditableEntity` | The entity supports soft delete (`bool Deleted`) |
| `IVersioned`     | `VersionedEntity`, `AuditableEntity`     | The entity has a version (`long Version`)        |

The three classes inherit from `DetailedEntity` side by side, so the interfaces recognize soft delete and versioning
without testing each class: `entity is ISoftDeletable`. They live in the `Tooark.Entities.Interfaces` namespace.
[`Tooark.Entities.EntityFrameworkCore`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Entities.EntityFrameworkCore/README.md#-conventions)
applies the soft delete filter and the concurrency token through them. An entity of the application that implements
them without one of the base classes gets the filter and the token, but no author on the soft delete and no automatic
increment of the version. Its `Deleted` must be mapped as a `bool`: without it, the conventions and the interceptor
throw instead of deleting the row.

### Tenant interfaces

| Interface                             | Description                                                               |
| ------------------------------------- | ------------------------------------------------------------------------- |
| [`ITenantEntity`](#itenantentity)     | Marks an entity that belongs to a tenant (`Guid TenantId`)                |
| [`ITenantProvider`](#itenantprovider) | Tells the current tenant (`Guid? TenantId`), or `null` when there is none |

---

## 🔧 Installation

```bash
dotnet add package Tooark.Entities
```

---

## ⚙️ Configuration

There is no additional configuration.

### How write operations react to an invalid value

The `Set*` methods **throw `BadRequestException`** and **leave no notification on the entity**. A rejected
call changes nothing: the entity stays intact and the next call, if correct, is accepted normally.

```csharp
using Tooark.Entities;
using Tooark.Exceptions;

public static class Example
{
  public static void Delete(AuditableEntity entity, Guid user)
  {
    try
    {
      // Rejected: the identifier is empty
      entity.SetDeleted(Guid.Empty);
    }
    catch (BadRequestException)
    {
      // The entity kept nothing from the rejected call and stays intact
    }

    // Accepted normally
    entity.SetDeleted(user);
  }
}
```

The exception for a missing value differs from the one for an invalid value: `null` produces
`Field.Required;<field>`, and a value that is present but rejected produces `Field.Invalid;<field>`.

`BaseEntity.SetId` follows the same rule since v4.10.0: it throws `BadRequestException` with `T.ENT.BAS1` for an
empty identifier and `T.ENT.BAS2` when the entity already has another identifier. Up to v4.9.0 it accumulated a
notification, so a rejected identifier went unnoticed unless `IsValid` was checked.

`ValidateNotDeleted()`, on the other hand, accumulates a notification on purpose — it is the method to check
without interrupting the flow. To interrupt, use `EnsureNotDeleted()`, which throws.

---

## 🧩 Entities (Details)

### BaseEntity

- **Properties**
  - `Id` (Guid) — column `id` (`uuid`)
- **Constructors (for derived classes)**
  - `BaseEntity()` — generates `Id` automatically
  - `BaseEntity(Guid id)` — sets a deterministic `Id` (seed/tests/factories)
- **Notes**
  - `Id` has a private setter. Derived classes set the identifier through the protected `SetId`, which
    throws `BadRequestException` for `Guid.Empty` (`T.ENT.BAS1`) and for changing the identity of an already
    created entity (`T.ENT.BAS2`). Passing the same identifier again is accepted with no effect.
  - The parameterless constructor already generates an `Id`, and so do the constructors that only receive the
    creator. A derived class that calls `SetId` after one of them gets `T.ENT.BAS2`. To create an entity with
    a provided identifier, use the constructor that receives the `id`: every base class has one.
  - Equality compares **type and identifier**: entities of different types with the same `Id` are not
    equal. The comparison accepts inheritance in both directions, so it does not break with Entity
    Framework lazy-loading proxies.
  - [Usage Examples](#base-entity).

### InitialEntity

- **Properties**
  - `CreatedById` (Guid) — column `created_by` (`uuid`)
  - `CreatedAt` (DateTime/UTC) — column `created_at` (`timestamp with time zone`)
- **Constructors (for derived classes)**
  - `InitialEntity()` — generates `Id`, without creator (Entity Framework)
  - `InitialEntity(CreatedBy createdById)` — generates `Id` and records the creator
  - `InitialEntity(Guid id, CreatedBy createdById)` — uses the provided `Id` and records the creator
- **Methods**
  - `SetCreatedBy(CreatedBy createdById)`
- **Notes**
  - Inherits from `BaseEntity`.
  - There is no constructor with only the `id`: `CreatedBy` converts implicitly from `Guid`, so a derived
    class's `: base(someGuid)` keeps meaning the creator.
  - `SetCreatedBy` receives the `CreatedBy` Value Object, which accepts implicit conversion from `Guid`.
  - On invalid data, throws `BadRequestException`.
  - [Usage Examples](#initial-entity).

### DetailedEntity

- **Properties**
  - `UpdatedById` (Guid) — column `updated_by` (`uuid`)
  - `UpdatedAt` (DateTime/UTC) — column `updated_at` (`timestamp with time zone`)
- **Constructors (for derived classes)**
  - `DetailedEntity()`, `DetailedEntity(CreatedBy createdById)` and `DetailedEntity(Guid id, CreatedBy createdById)`
- **Methods**
  - `SetCreatedBy(CreatedBy createdById)` — also sets `UpdatedById` and `UpdatedAt`, equal to the creation ones
  - `SetUpdatedBy(UpdatedBy updatedById)`
- **Notes**
  - Inherits from `InitialEntity`.
  - `SetUpdatedBy` receives the `UpdatedBy` Value Object, which accepts implicit conversion from `Guid`.
  - On invalid data, throws `BadRequestException`.
  - [Usage Examples](#detailed-entity).

### VersionedEntity

- **Properties**
  - `Version` (long) — column `version` (`bigint`), default value `1`
- **Constructors (for derived classes)**
  - `VersionedEntity()`, `VersionedEntity(CreatedBy createdById)` and `VersionedEntity(Guid id, CreatedBy createdById)`
- **Methods**
  - `SetUpdatedBy(UpdatedBy updatedById)` — updates and increments the version
- **Notes**
  - Inherits from `DetailedEntity` and implements `IVersioned`.
  - On invalid data, throws `BadRequestException`.
  - [Usage Examples](#versioned-entity).

### SoftDeletableEntity

- **Properties**
  - `Deleted` (bool) — column `deleted` (`bool`), default value `false`
- **Constructors (for derived classes)**
  - `SoftDeletableEntity()`, `SoftDeletableEntity(CreatedBy createdById)` and `SoftDeletableEntity(Guid id, CreatedBy createdById)`
- **Methods**
  - `ValidateNotDeleted()` — validates that it is not deleted and adds a notification
  - `EnsureNotDeleted()` — throws an exception if it is deleted
  - `SetDeleted(UpdatedBy changedById)` — marks as deleted and updates; ignored if already deleted
  - `SetRestored(UpdatedBy changedById)` — restores and updates; ignored if not deleted
- **Notes**
  - Inherits from `DetailedEntity` and implements `ISoftDeletable`.
  - On invalid data, throws `BadRequestException`.
  - [Usage Examples](#soft-deletable-entity).

### AuditableEntity

- **Properties**
  - `Version` (long)
  - `Deleted` (bool)
  - `DeletedById` (Guid?) — column `deleted_by` (`uuid`)
  - `DeletedAt` (DateTime?) — column `deleted_at` (`timestamp with time zone`)
  - `RestoredById` (Guid?) — column `restored_by` (`uuid`)
  - `RestoredAt` (DateTime?) — column `restored_at` (`timestamp with time zone`)
- **Constructors (for derived classes)**
  - `AuditableEntity()`, `AuditableEntity(CreatedBy createdById)` and `AuditableEntity(Guid id, CreatedBy createdById)`
- **Methods**
  - `ValidateNotDeleted()` — validates that it is not deleted and adds a notification
  - `EnsureNotDeleted()` — throws an exception if it is deleted
  - `SetUpdatedBy(UpdatedBy updatedById)` — updates and increments the version
  - `SetDeleted(DeletedBy deletedById)` — marks as deleted, records the user and date of the deletion, updates `UpdatedById`/`UpdatedAt` and increments the version; ignored if already deleted
  - `SetRestored(RestoredBy restoredById)` — restores, records the user and date of the restoration, updates `UpdatedById`/`UpdatedAt` and increments the version; ignored if not deleted. `DeletedById` and `DeletedAt` keep the last deletion
- **Notes**
  - Inherits from `DetailedEntity` and implements `IVersioned` and `ISoftDeletable`. It does not inherit from `VersionedEntity` or `SoftDeletableEntity`: test the interfaces, not those classes, to recognize the capability.
  - On invalid data, throws `BadRequestException`.
  - [Usage Examples](#auditable-entity).

### FileEntity

- **Properties**
  - `FileName` (string) — column `file_name` (`text`)
  - `Title` (string) — column `title` (`varchar(255)`)
  - `Link` (string) — column `link` (`text`)
  - `FileFormat` (string?) — column `file_format` (`varchar(10)`)
  - `Type` (EFileType) — column `type` (`int`)
  - `Size` (long) — column `size` (`bigint`)
- **Constructors (for derived classes)**
  - `FileEntity()` — generates `Id`, without file or creator (Entity Framework)
  - `FileEntity(FileStorage file, Title title, CreatedBy createdById)`
  - `FileEntity(FileStorage file, Title title, string fileFormat, EFileType type, long size, CreatedBy createdById)`
  - `FileEntity(Guid id, FileStorage file, Title title, CreatedBy createdById)`
  - `FileEntity(Guid id, FileStorage file, Title title, string fileFormat, EFileType type, long size, CreatedBy createdById)`
- **Notes**
  - Inherits from `InitialEntity`.
  - `FileStorage` and `Title` are Value Objects. On invalid data, throws `BadRequestException`.
  - [Usage Examples](#file-entity).

---

## 🏢 Tenant Interfaces

The package defines the two contracts of tenant isolation, in the `Tooark.Entities.Interfaces` namespace. They only
describe the tenant. The isolation itself — filling the tenant of new rows, refusing writes to another tenant and
filtering the queries — is done by
[`Tooark.Entities.EntityFrameworkCore`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Entities.EntityFrameworkCore/README.md#-tenant-isolation),
and [`Tooark.AspNetCore`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.AspNetCore/README.md#tenant-resolution)
resolves the tenant of each request from the signed-in user. The contracts live here, in a package with no reference
to Entity Framework Core or ASP.NET Core, so that every package that reads the tenant uses the same interface.

### ITenantEntity

- **Property**
  - `TenantId` (Guid) — the internal identifier of the tenant that owns the row
- **Notes**
  - Declare it on the entity as `public Guid TenantId { get; private set; }`. The private setter keeps application
    code from moving a row to another tenant; Entity Framework Core still fills it.
  - The value is the internal `Guid` of the tenant, like the `Id` of the Tooark entities, and not the identifier used
    by the identity provider (the `tid` claim of Microsoft Entra ID, the `org_id` of Auth0). The external identifier
    is mapped to the internal one when the tenant is resolved.
  - It combines with any base class: `AuditableEntity, ITenantEntity`, `DetailedEntity, ITenantEntity` and so on.
  - `Guid.Empty` means that the new entity has not received a tenant yet.
  - Implement it on every entity that holds data of a customer, including the children whose parent already has a
    tenant: the filter applies to the entity being queried, and a child without a tenant is read by any tenant (see
    [Tables without a tenant](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Entities.EntityFrameworkCore/README.md#tables-without-a-tenant)).
  - [Usage Examples](#entity-with-a-tenant).

### ITenantProvider

- **Property**
  - `TenantId` (Guid?) — the current tenant, or `null` when there is none
- **Notes**
  - `null` covers a request without a signed-in user, an external identifier that matches no tenant, and
    administrative or background code. Without a tenant, the queries filtered by tenant return nothing (fail closed).
    `Guid.Empty` counts as missing.
  - In an API, `Tooark.AspNetCore` brings an implementation resolved once per request (`AddTooarkTenant`). In a
    worker, the application implements it.
  - The settings of each tenant (plan, limits, keys) stay in the application: the provider only tells which tenant
    is current.

---

## 📝 Usage Examples

### [Base Entity](#baseentity)

```csharp
using Tooark.Entities;

public class Product : BaseEntity
{
  public Product() { }
  public Product(Guid id) : base(id) { }

  public string Name { get; set; } = string.Empty;
  public decimal Price { get; set; }
}

public class Program
{
  public static void Main()
  {
    var product = new Product
    {
      Name = "Product A",
      Price = 100.0m
    };

    var generatedId = product.Id;
    var deterministicProduct = new Product(Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"));
  }
}
```

### Entity with auditing and a provided identifier

The identifier goes to the base constructor, together with the creator. Do not call `SetId` after a
constructor that has already generated one: it throws `T.ENT.BAS2`.

```csharp
using Tooark.Entities;
using Tooark.ValueObjects;

public class Order : AuditableEntity
{
  // Entity Framework
  private Order() { }

  // Identifier generated by the entity
  public Order(CreatedBy createdById) : base(createdById) { }

  // Identifier provided by the caller (idempotency key, import, identifier generated by the client)
  public Order(Guid id, CreatedBy createdById) : base(id, createdById) { }
}

var order = new Order(Guid.CreateVersion7(), currentUserId);
```

### [Initial Entity](#initialentity)

```csharp
using Tooark.Entities;

public class Product : InitialEntity
{
  public string Name { get; set; } = string.Empty;
  public decimal Price { get; set; }
}

public class Program
{
  public static void Main()
  {
    var product = new Product
    {
      Name = "Product A",
      Price = 100.0m
    };

    // SetCreatedBy receives CreatedBy (Value Object), but Guid converts implicitly.
    product.SetCreatedBy(Guid.NewGuid());
  }
}
```

### [Detailed Entity](#detailedentity)

```csharp
using Tooark.Entities;

public class Product : DetailedEntity
{
  public string Name { get; set; } = string.Empty;
  public decimal Price { get; set; }
}

public class Program
{
  public static void Main()
  {
    var product = new Product
    {
      Name = "Product A",
      Price = 100.0m
    };

    product.SetCreatedBy(Guid.NewGuid());
    product.SetUpdatedBy(Guid.NewGuid());
  }
}
```

### [Versioned Entity](#versionedentity)

```csharp
using Tooark.Entities;

public class Product : VersionedEntity
{
  public string Name { get; set; } = string.Empty;
  public decimal Price { get; set; }
}

public class Program
{
  public static void Main()
  {
    var product = new Product
    {
      Name = "Product A",
      Price = 100.0m
    };

    product.SetCreatedBy(Guid.NewGuid());
    product.SetUpdatedBy(Guid.NewGuid());

    var version = product.Version;
  }
}
```

### [Soft Deletable Entity](#softdeletableentity)

```csharp
using Tooark.Entities;

public class Product : SoftDeletableEntity
{
  public string Name { get; set; } = string.Empty;
  public decimal Price { get; set; }
}

public class Program
{
  public static void Main()
  {
    var product = new Product
    {
      Name = "Product A",
      Price = 100.0m
    };

    product.SetCreatedBy(Guid.NewGuid());
    product.SetDeleted(Guid.NewGuid());
    product.SetRestored(Guid.NewGuid());
  }
}
```

### [Auditable Entity](#auditableentity)

```csharp
using Tooark.Entities;

public class Product : AuditableEntity
{
  public string Name { get; set; } = string.Empty;
  public decimal Price { get; set; }
}

public class Program
{
  public static void Main()
  {
    var product = new Product
    {
      Name = "Product A",
      Price = 100.0m
    };

    product.SetCreatedBy(Guid.NewGuid());
    product.SetUpdatedBy(Guid.NewGuid());
    product.SetDeleted(Guid.NewGuid());
    product.SetRestored(Guid.NewGuid());
  }
}
```

### [File Entity](#fileentity)

```csharp
using Tooark.Entities;
using Tooark.Enums;
using Tooark.ValueObjects;

public class Attachment : FileEntity
{
  public Attachment(string link, string name, string title, Guid createdById)
    : base(new FileStorage(link, name), new Title(title), new CreatedBy(createdById))
  { }

  public Attachment(string link, string name, string title, string fileFormat, EFileType type, long size, Guid createdById)
    : base(new FileStorage(link, name), new Title(title), fileFormat, type, size, createdById)
  { }
}

public class Program
{
  public static void Main()
  {
    var attachment = new Attachment(
      link: "https://bucket.com/file.pdf",
      name: "File.pdf",
      title: "Test file",
      createdById: Guid.NewGuid()
    );

    var detailedAttachment = new Attachment(
      link: "https://bucket.com/file.pdf",
      name: "File.pdf",
      title: "Test file",
      fileFormat: "pdf",
      type: EFileType.Document,
      size: 1024,
      createdById: Guid.NewGuid()
    );
  }
}
```

### Entity with a tenant

```csharp
using Tooark.Entities;
using Tooark.Entities.Interfaces;

public sealed class Project : AuditableEntity, ITenantEntity
{
  private Project() { }

  public Project(string name) => Name = name;

  // Filled with the current tenant when the entity is added (Tooark.Entities.EntityFrameworkCore)
  public Guid TenantId { get; private set; }

  public string Name { get; private set; } = string.Empty;
}
```

A worker that processes the jobs of one tenant at a time implements the provider and sets the tenant in the scope of
each job:

```csharp
using Tooark.Entities.Interfaces;

public sealed class JobTenantProvider : ITenantProvider
{
  public Guid? TenantId { get; set; }
}
```

---

## 📋 Dependencies

| Package                                                                       | Version | Description                                            |
| ----------------------------------------------------------------------------- | ------- | ------------------------------------------------------ |
| [`Tooark.Enums`](https://www.nuget.org/packages/Tooark.Enums)                 | 5.x     | Shared types, such as `EFileType`                      |
| [`Tooark.Exceptions`](https://www.nuget.org/packages/Tooark.Exceptions)       | 5.x     | `BadRequestException`, thrown by the write operations  |
| [`Tooark.Notifications`](https://www.nuget.org/packages/Tooark.Notifications) | 5.x     | Notification base of the entities                      |
| [`Tooark.Validations`](https://www.nuget.org/packages/Tooark.Validations)     | 5.x     | Rules used in the `FileEntity` validation              |
| [`Tooark.ValueObjects`](https://www.nuget.org/packages/Tooark.ValueObjects)   | 5.x     | Value objects received by the constructors and methods |

---

## ⚠️ Error Codes, Notifications and Solutions

Notification error codes follow the `T.ENT.<ABBR><N>` pattern (e.g. `T.ENT.BAS1`).

Codes emitted by the entities:

| Code         | Emitter                                                         | Situation                            |
| ------------ | --------------------------------------------------------------- | ------------------------------------ |
| `T.ENT.BAS1` | `BaseEntity.SetId` and the `id` constructors                    | Empty identifier                     |
| `T.ENT.BAS2` | `BaseEntity.SetId`                                              | Attempt to change the identifier     |
| `T.ENT.INI1` | `InitialEntity.SetCreatedBy`                                    | Creation authorship already recorded |
| `T.ENT.SOF1` | `SoftDeletableEntity.ValidateNotDeleted` and `EnsureNotDeleted` | Record soft deleted                  |
| `T.ENT.AUD1` | `AuditableEntity.ValidateNotDeleted` and `EnsureNotDeleted`     | Record soft deleted                  |

The code travels with the notification, whether it is recorded on the entity or carried by the exception.
Messages coming from the value objects — `Field.Invalid;CreatedBy` and the others — are emitted by
`Tooark.ValueObjects` with the rules of `Tooark.Validations` and carry a `T.VLD.*` code, not a `T.ENT.*` one. Note
that a rejected `FileEntity` link reports `ProtocolHttp`, which is the internal value object of `FileStorage`, not
`FileStorage`.

Error/notification table:

| Entity                | Message                         | Description                  | Solution                                                               | Returns      |
| --------------------- | ------------------------------- | ---------------------------- | ---------------------------------------------------------------------- | ------------ |
| `BaseEntity`          | `Field.Empty;Id`                | Empty identifier             | Set a valid identifier for the entity                                  | Exception    |
| `BaseEntity`          | `Field.ChangeBlocked;Id`        | Identifier cannot be changed | Pass the identifier to the base constructor instead of calling `SetId` | Exception    |
| `InitialEntity`       | `Field.ChangeBlocked;CreatedBy` | Creator already recorded     | Creation authorship is set once; do not redefine it                    | Exception    |
| `InitialEntity`       | `Field.Invalid;CreatedBy`       | Invalid Creator field        | Provide a valid creator                                                | Exception    |
| `DetailedEntity`      | `Field.ChangeBlocked;CreatedBy` | Creator already recorded     | Creation authorship is set once; do not redefine it                    | Exception    |
| `DetailedEntity`      | `Field.Invalid;CreatedBy`       | Invalid Creator field        | Provide a valid creator                                                | Exception    |
| `DetailedEntity`      | `Field.Invalid;UpdatedBy`       | Invalid Updater field        | Provide a valid updater                                                | Exception    |
| `VersionedEntity`     | `Field.ChangeBlocked;CreatedBy` | Creator already recorded     | Creation authorship is set once; do not redefine it                    | Exception    |
| `VersionedEntity`     | `Field.Invalid;CreatedBy`       | Invalid Creator field        | Provide a valid creator                                                | Exception    |
| `VersionedEntity`     | `Field.Invalid;UpdatedBy`       | Invalid Updater field        | Provide a valid updater                                                | Exception    |
| `SoftDeletableEntity` | `Field.ChangeBlocked;CreatedBy` | Creator already recorded     | Creation authorship is set once; do not redefine it                    | Exception    |
| `SoftDeletableEntity` | `Field.Invalid;CreatedBy`       | Invalid Creator field        | Provide a valid creator                                                | Exception    |
| `SoftDeletableEntity` | `Field.Invalid;UpdatedBy`       | Invalid Updater field        | Provide a valid updater                                                | Exception    |
| `SoftDeletableEntity` | `Record.Deleted`                | Record deleted               | Consider whether the record must be restored before operating on it    | Notification |
| `SoftDeletableEntity` | `Record.Deleted`                | Record deleted               | Restore the record if needed before operating on it                    | Exception    |
| `AuditableEntity`     | `Field.ChangeBlocked;CreatedBy` | Creator already recorded     | Creation authorship is set once; do not redefine it                    | Exception    |
| `AuditableEntity`     | `Field.Invalid;CreatedBy`       | Invalid Creator field        | Provide a valid creator                                                | Exception    |
| `AuditableEntity`     | `Field.Invalid;UpdatedBy`       | Invalid Updater field        | Provide a valid updater                                                | Exception    |
| `AuditableEntity`     | `Field.Invalid;DeletedBy`       | Invalid Deleter field        | Provide a valid deleter                                                | Exception    |
| `AuditableEntity`     | `Field.Invalid;RestoredBy`      | Invalid Restorer field       | Provide a valid restorer                                               | Exception    |
| `AuditableEntity`     | `Record.Deleted`                | Record deleted               | Consider whether the record must be restored before operating on it    | Notification |
| `AuditableEntity`     | `Record.Deleted`                | Record deleted               | Restore the record if needed before operating on it                    | Exception    |
| `FileEntity`          | `Field.ChangeBlocked;CreatedBy` | Creator already recorded     | Creation authorship is set once; do not redefine it                    | Exception    |
| `FileEntity`          | `Field.Invalid;CreatedBy`       | Invalid Creator field        | Provide a valid creator                                                | Exception    |
| `FileEntity`          | `Field.Invalid;ProtocolHttp`    | Invalid file link            | Provide a valid HTTP or HTTPS link                                     | Exception    |
| `FileEntity`          | `Field.Invalid;Title`           | Invalid file title           | Provide a valid title                                                  | Exception    |
| `FileEntity`          | `Field.Required;FileStorage`    | File not provided            | Provide the file's `FileStorage`                                       | Exception    |
| `FileEntity`          | `Field.Required;Title`          | Title not provided           | Provide the file's `Title`                                             | Exception    |
| `FileEntity`          | `Field.Required;FileFormat`     | File format not provided     | Provide the file format                                                | Exception    |
| `FileEntity`          | `Field.Invalid;Size`            | Negative file size           | Provide a size greater than or equal to zero                           | Exception    |

Applies to every entity: a **null** argument produces `Field.Required;<field>` — `CreatedBy`, `UpdatedBy`,
`DeletedBy` or `RestoredBy`, depending on the operation — as an `Exception`.

---

## 🤝 Contributing

Contributions are welcome! Start with
[CONTRIBUTING.md](https://github.com/Tooark/nuget-tooark/blob/main/CONTRIBUTING.md) — it covers the development
workflow, the coding and commit conventions and the pull request checklist. Bugs and feature requests go through
the [issue templates](https://github.com/Tooark/nuget-tooark/issues/new/choose) of the
[Tooark](https://github.com/Tooark/nuget-tooark) repository.

By participating you agree to the
[Code of Conduct](https://github.com/Tooark/nuget-tooark/blob/main/CODE_OF_CONDUCT.md).

---

## 🆘 Help & Security

- ❓ **Questions, bugs, feature ideas** — see
  [SUPPORT.md](https://github.com/Tooark/nuget-tooark/blob/main/SUPPORT.md) for the right channel
- 🔒 **Security vulnerabilities** — do **not** open a public issue; follow
  [SECURITY.md](https://github.com/Tooark/nuget-tooark/blob/main/SECURITY.md)

---

## 💖 Support

If Tooark helps your projects, consider supporting its development:

- 💙 [GitHub Sponsors](https://github.com/sponsors/paulosfjunior)
- ☕ [Ko-fi](https://ko-fi.com/paulosfjunior)

Every contribution helps keep the project maintained and improving. Thank you! 🙏

---

## 📄 License

This project is licensed under the [BSD 3-Clause License](https://github.com/Tooark/nuget-tooark/blob/main/LICENSE).
