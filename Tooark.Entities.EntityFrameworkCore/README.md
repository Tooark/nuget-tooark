# Tooark.Entities.EntityFrameworkCore

Library that plugs the Tooark entities into Entity Framework Core: an interceptor that stamps the audit fields and the tenant, refuses writes to another tenant and turns `Remove()` into a soft delete, and model conventions for the tenant and soft delete filters and the concurrency token.

📖 **Docs:** [Tooark.Entities.EntityFrameworkCore on the site](https://tooark.com/nuget-tooark/packages/tooark.entities.entityframeworkcore.html) · [All packages](https://tooark.com/nuget-tooark/) · [API reference](https://tooark.com/nuget-tooark/api/index.html)

🌍 **Languages:** 🇺🇸 **English (this file)** · [🇧🇷 Português](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Entities.EntityFrameworkCore/README.pt-BR.md)

---

## 📑 Contents

- [Overview](#-overview)
- [Installation](#-installation)
- [Configuration](#️-configuration)
- [What the Interceptor Does](#-what-the-interceptor-does)
- [Soft Delete](#-soft-delete)
- [Conventions](#-conventions)
- [Tenant Isolation](#-tenant-isolation)
- [Lifetimes and AddDbContextPool](#-lifetimes-and-adddbcontextpool)
- [Background Jobs](#-background-jobs)
- [With Tooark.Mediator.EntityFrameworkCore](#-with-tooarkmediatorentityframeworkcore)
- [Limitations](#-limitations)
- [Usage Examples](#-usage-examples)
- [Dependencies](#-dependencies)
- [Best Practices](#-best-practices)
- [Error Codes and Solutions](#️-error-codes-and-solutions)
- [Contributing](#-contributing)
- [Help & Security](#-help--security)
- [Support](#-support)
- [License](#-license)

---

## 📖 Overview

The entities of [`Tooark.Entities`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Entities/README.md) carry audit fields (`CreatedById`, `UpdatedById`, `Version`, `Deleted`, `DeletedById`, …), but on their own nothing fills those fields when the context saves and nothing hides the deleted rows from queries. This package does both for Entity Framework Core:

- a `SaveChanges` interceptor that fills the creation and update fields with the current user, by calling the entity's own methods (`SetCreatedBy`, `SetUpdatedBy`);
- the same interceptor turns `Remove()` into a soft delete (`SetDeleted`) on the entities that support it;
- `ApplyTooarkConventions()` adds a query filter that hides the soft-deleted rows and marks `Version` as a concurrency token;
- for the entities that implement `ITenantEntity`, the interceptor fills the tenant of the new rows and refuses writes to another tenant, and `ApplyTooarkConventions(this)` adds a filter that keeps only the rows of the current tenant (see [Tenant Isolation](#-tenant-isolation));
- with the `TenantForeignKeys` option, the foreign keys between tenant entities carry the tenant, and the database refuses a reference to a row of another tenant (see [Foreign keys between tenants](#foreign-keys-between-tenants)).

The entity that the application already stamped in the same unit of work is not stamped again, so `Version` goes up once per save.

The package runs on the base runtime, with no reference to ASP.NET Core: it works the same in an API, a worker or a console application.

---

## 🔧 Installation

```bash
dotnet add package Tooark.Entities.EntityFrameworkCore
```

---

## ⚙️ Configuration

### Registration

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
  // ... the application's own configuration ...

  modelBuilder.ApplyTooarkConventions();
}
```

The calls are independent pieces:

| Call                                                      | What it does                                                                                                                |
| --------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------- |
| `AddTooarkEntityFrameworkCore(configure)`                 | Registers the options and the interceptor. Does not register an `ICurrentUser`                                              |
| `AddTooarkEntityFrameworkCore<TUser>(configure)`          | Same, and registers `ICurrentUser` as scoped unless the application already registered one                                  |
| `AddTooarkEntityFrameworkCore<TUser, TTenant>(configure)` | Same, and registers `ITenantProvider` as scoped unless the application already registered one                               |
| `AddTooarkInterceptors(sp)`                               | Adds the interceptor to the context. Use the `AddDbContext` overload that receives `sp`                                     |
| `ApplyTooarkConventions()`                                | Adds the soft delete filter and the concurrency token to the model                                                          |
| `ApplyTooarkConventions(this)`                            | Same, plus the tenant filter, for a context that implements `ITenantDbContext` (see [Tenant Isolation](#-tenant-isolation)) |
| `ApplyTooarkConventions(this, configure)`                 | Same, with the [convention options](#convention-options)                                                                    |

### The current user

`ICurrentUser` tells the interceptor who is making the change. The application implements it, because where the user comes from depends on the host. For an ASP.NET Core API that reads the identifier from the token claims:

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

`Id` returns `null` when nobody is signed in. The JWT bearer handler renames `sub` to `ClaimTypes.NameIdentifier` unless `MapInboundClaims` is `false`, which is why the example looks at both.

### Options

The options are set in code only, through the `Action<EntityAuditOptions>` of `AddTooarkEntityFrameworkCore`: there
is no configuration section. They apply only to the context that receives the interceptor with
`AddTooarkInterceptors`.

| Property       | Type  | Default | What it is for                                                             |
| -------------- | ----- | ------- | -------------------------------------------------------------------------- |
| `SystemUserId` | Guid? | `null`  | Author of the saves when there is no current user (jobs, seeders, workers) |
| `StampAudit`   | bool  | `true`  | Fills the creation and update fields of the audited entities               |
| `SoftDelete`   | bool  | `true`  | Turns `Remove()` into a soft delete on the entities that support it        |

```csharp
builder.Services.AddTooarkEntityFrameworkCore<HttpContextCurrentUser>(options =>
{
  options.SystemUserId = Guid.Parse("00000000-0000-0000-0000-000000000001");
});
```

- **`SystemUserId`**: applies when `ICurrentUser.Id` is null or `Guid.Empty`, or when no `ICurrentUser` is
  registered; the current user wins when it has an identifier. Without both, a save that needs an author throws
  `Entities.Audit.CurrentUserRequired` and nothing is saved (see [Who the author is](#who-the-author-is)).
  `Guid.Empty` here counts as missing.
- **`StampAudit`**: with `true`, the interceptor stamps only what the application has not stamped yet (see
  [No double stamping](#no-double-stamping)). With `false`, the application calls `SetCreatedBy` and `SetUpdatedBy`:
  without the call, the fields stay empty and `Version` does not go up, so the concurrency check stops detecting the
  conflict.
- **`SoftDelete`**: with `true`, `Remove()` on a `SoftDeletableEntity` or an `AuditableEntity` becomes an update with
  `Deleted = true`; a row that was already soft-deleted in the database and the dependents without soft delete are
  deleted for real (see [Soft Delete](#-soft-delete)). With `false`, `Remove()` deletes the row on those entities
  too. The query filter of `ApplyTooarkConventions` does not depend on the option: rows already soft-deleted stay out
  of the queries. With `true`, removing a soft-deletable entity without `Deleted` mapped throws
  `Entities.SoftDelete.PropertyNotMapped`.

The two switches are independent: with `StampAudit = false` and `SoftDelete = true`, `Remove()` still records who
deleted, because the soft delete is what calls `SetDeleted`. With both off, the interceptor stamps nothing and does not
resolve the user. The [tenant rules](#write-rules) do not depend on the options: they apply to the entities that
implement `ITenantEntity` with any combination of the switches.

### Convention options

The options of the conventions are set in code only, in `OnModelCreating`, through the
`Action<EntityConventionOptions>` of `ApplyTooarkConventions(this, configure)`: there is no configuration section.
Entity Framework Core builds the model once per context type, so the value applies to every instance of the context.

| Property            | Type | Default | What it is for                                                                       |
| ------------------- | ---- | ------- | ------------------------------------------------------------------------------------ |
| `TenantForeignKeys` | bool | `false` | Puts the tenant in the foreign keys between tenant entities, checked by the database |

```csharp
protected override void OnModelCreating(ModelBuilder modelBuilder)
{
  modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

  modelBuilder.ApplyTooarkConventions(this, options => options.TenantForeignKeys = true);
}
```

- **`TenantForeignKeys`**: with `true`, a foreign key from a tenant entity to another tenant entity becomes
  `(TenantId, ProjectId) → (TenantId, Id)`, and the database refuses a reference to a row of another tenant, whatever
  the write path. With `false`, the foreign keys stay as the application declared them, and a reference to a row of
  another tenant is accepted. Turning it on changes the schema: generate a migration (see
  [Foreign keys between tenants](#foreign-keys-between-tenants)). **From v6 on, the default becomes `true`.**

---

## 🧾 What the Interceptor Does

The interceptor runs inside `SaveChanges` and `SaveChangesAsync`, before the commands are sent, and looks at the state of each tracked entity:

| Base class                    | Added (when `CreatedById` is empty)                    | Modified (when not stamped yet)          | Removed                                                                                 |
| ----------------------------- | ------------------------------------------------------ | ---------------------------------------- | --------------------------------------------------------------------------------------- |
| `InitialEntity`, `FileEntity` | `CreatedById`, `CreatedAt`                             | nothing                                  | the row is deleted                                                                      |
| `DetailedEntity`              | `CreatedById`, `CreatedAt`, `UpdatedById`, `UpdatedAt` | `UpdatedById`, `UpdatedAt`               | the row is deleted                                                                      |
| `VersionedEntity`             | same as `DetailedEntity`; `Version` stays at 1         | `UpdatedById`, `UpdatedAt`, `Version` +1 | the row is deleted                                                                      |
| `SoftDeletableEntity`         | same as `DetailedEntity`                               | `UpdatedById`, `UpdatedAt`               | update: `Deleted`, `UpdatedById`, `UpdatedAt`                                           |
| `AuditableEntity`             | same as `DetailedEntity`; `Version` stays at 1         | `UpdatedById`, `UpdatedAt`, `Version` +1 | update: `Deleted`, `DeletedById`, `DeletedAt`, `UpdatedById`, `UpdatedAt`, `Version` +1 |

Entities that do not derive from the Tooark base classes pass through untouched, except for the
[tenant rules](#write-rules) when they implement `ITenantEntity`.

### Who the author is

1. `ICurrentUser.Id`, when it has a value.
2. `EntityAuditOptions.SystemUserId`, when the current user is null or `Guid.Empty`, or when no `ICurrentUser` is registered.
3. Neither: the save throws `InternalServerErrorException` with `Entities.Audit.CurrentUserRequired` and nothing is written. Saving a row with an empty author silently would be worse than failing.

The user is resolved once per save and only when some entity needs an author. A save that only touches entities without audit fields does not need a user.

### No double stamping

`SetUpdatedBy` increments `Version` on `VersionedEntity` and `AuditableEntity`, and `SetCreatedBy` throws when the creation is already recorded. Applications often call these methods in the handler, so the interceptor stamps only what is still missing:

- **Added:** `SetCreatedBy` is called only when `CreatedById` is still `Guid.Empty`. An entity created with `new Product(createdById)` keeps its author.
- **Modified:** `SetUpdatedBy` is called only when `UpdatedAt`, `UpdatedById` and `Version` still have the values that were loaded from the database (or saved by the previous `SaveChanges` of the same context). If any of them differs, the application already stamped the entity in this unit of work — with `SetUpdatedBy`, `SetDeleted` or `SetRestored` — and the interceptor leaves it as it is.
- **Unchanged:** an entity that was loaded and not changed is not stamped. Assigning the same value to a property is not a change.

The result is one increment of `Version` per `SaveChanges` that changed the entity, whether the handler stamps it or not. Saving twice in the same context increments once per save.

---

## 🧹 Soft Delete

`Remove()` on a `SoftDeletableEntity` or an `AuditableEntity` becomes an update: the interceptor calls the entity's `SetDeleted` with the author and the row stays in the database with `Deleted = true`. An entity of the application that implements `ISoftDeletable` (from `Tooark.Entities`) without one of these base classes is soft-deleted too, with `Deleted = true` only: it has no `SetDeleted` and no author fields. Any other entity is deleted for real.

```csharp
context.Products.Remove(product);

await context.SaveChangesAsync(cancellationToken); // UPDATE ... SET deleted = TRUE, ...
```

A change made to the entity before `Remove()` in the same unit of work is saved together with the soft delete.

`Deleted` must be mapped as a `bool`, not ignored and not as a shadow property. An explicit implementation of
`ISoftDeletable`, `[NotMapped]`, `Ignore(e => e.Deleted)` or a computed getter leaves it out of the model. Then
`ApplyTooarkConventions()` throws `Entities.Conventions.SoftDeletePropertyNotMapped` when the model is built, and the
interceptor throws `Entities.SoftDelete.PropertyNotMapped` on the `SaveChanges` that removes the entity, before it
changes any entry, instead of deleting the row. With an explicit implementation, a field named `Deleted`, mapped with
`Property<bool>("Deleted")`, works. To delete for real, keep `Deleted` mapped and set `SoftDelete = false`.

### Reading deleted rows

With `ApplyTooarkConventions()`, queries do not return the soft-deleted rows. To read them:

```csharp
var all = await context.Products.IgnoreQueryFilters().ToListAsync(cancellationToken);
```

On an entity that implements `ITenantEntity`, `IgnoreQueryFilters()` also turns off the tenant filter and returns the
deleted rows of **every** tenant. To see the deleted rows of the current tenant only, turn off the soft delete filter
by name, here and in the two examples below:

```csharp
var withDeleted = await context.Projects
  .IgnoreQueryFilters([ModelBuilderExtensions.SoftDeleteFilterName])
  .SingleAsync(p => p.Id == id, cancellationToken);
```

### Restoring

Restoring is a regular update. Load the row without the filters and call the entity's `SetRestored`:

```csharp
var product = await context.Products.IgnoreQueryFilters().SingleAsync(p => p.Id == id, cancellationToken);

product.SetRestored(currentUserId);

await context.SaveChangesAsync(cancellationToken);
```

`SetRestored` already stamps the entity, so the interceptor does not increment `Version` a second time.

### Removing an entity that is already deleted

`Remove()` on a row that is **already soft-deleted in the database** deletes the row for real. It is the way to purge a soft-deleted row without turning the option off:

```csharp
var product = await context.Products.IgnoreQueryFilters().SingleAsync(p => p.Id == id, cancellationToken);

context.Products.Remove(product); // product.Deleted came as true from the database

await context.SaveChangesAsync(cancellationToken); // DELETE
```

The decision uses the value read from the database, not the value in memory: a handler that calls `SetDeleted(...)` and then `Remove(...)` on an active entity still gets a soft delete, with a single increment of `Version`.

Only the `Remove()` of the entity itself is a purge. An already deleted row that Entity Framework Core marks for removal
for another reason stays in the database: when its principal is soft deleted in the same save, and when it only leaves the
collection of the principal. Two limits:

- the `Remove()` of the row in the same save as the `Remove()` of its principal cannot be told apart from the cascade, and
  the row stays. To purge it, save it without the principal;
- if the application calls `DetectChanges()`, `Entries()` or `HasChanges()` between taking the row out of the collection
  and saving, Entity Framework Core marks the row as removed right there, like a `Remove()`, and the row is deleted. With
  `context.ChangeTracker.DeleteOrphansTiming = CascadeTiming.OnSaveChanges`, the row stays in this case too.

### Cascade

The delete behavior of each relationship is chosen by the application, with `OnDelete`, or comes from the defaults of
Entity Framework Core: `Cascade` on a required relationship, `ClientSetNull` on an optional one. The package changes
none of them. The cascade goes from the principal to its dependents only: removing a project reaches its milestones,
never the customer the project belongs to.

When the application removes a principal, Entity Framework Core marks the **loaded** dependents of its required relationships for removal as well. The interceptor decides entity by entity:

| Situation                                                               | Result                                                                                                                                     |
| ----------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------ |
| Soft-deletable principal, loaded soft-deletable dependents              | The principal and the dependents are soft-deleted                                                                                          |
| Soft-deletable principal, loaded dependents without soft delete         | The principal is soft-deleted and those dependents are **deleted for real**                                                                |
| Soft-deletable principal, dependents that were **not loaded**           | Only the principal is soft-deleted. The dependents stay active: the database cascade never fires, because the principal row is not deleted |
| Soft-deletable principal, loaded dependents of an optional relationship | Entity Framework Core sets their foreign key to `null` when the principal is removed, although the principal row stays                     |
| Principal deleted for real, soft-deletable dependents                   | The dependents of required relationships are **deleted for real** too: Entity Framework Core reapplies the cascade when saving             |
| Owned types of a soft-deleted owner                                     | Kept, with their values                                                                                                                    |
| Required dependent taken out of the principal's collection (orphan)     | Soft-deleted when it supports it, keeping its foreign key                                                                                  |
| Required one-to-one dependent unlinked with `null`                      | **Deleted for real**, even when active. Use its `Remove()` (see [One-to-one relationships](#one-to-one-relationships))                     |

A principal is deleted for real when it does not support soft delete, when it is already soft-deleted, or when `SoftDelete` is off. Removing a principal gives the same result when the context defers the cascade (`ChangeTracker.CascadeDeleteTiming`).

To soft-delete a principal together with all its dependents, load them (`Include`) before calling `Remove()`. This
works with `Cascade` and `ClientCascade`; with `Restrict`, `Remove()` fails when the dependents are loaded (see below).

### One-to-one relationships

To soft-delete the dependent of a one-to-one relationship, call its `Remove()` and leave the navigation of the principal
as it is:

```csharp
context.Remove(customer.Profile); // soft delete

await context.SaveChangesAsync(cancellationToken);
```

**Do not set the navigation to `null` (`customer.Profile = null`).** On a required relationship with `Cascade` or
`ClientCascade`, that deletes the row for real, even when it is active, and the database cascade takes its dependents
with it. The result is the same with the `Remove()` or the `SetDeleted(...)` of the dependent in the same save. To have
the save fail with `InvalidOperationException` instead, set `ChangeTracker.DeleteOrphansTiming = CascadeTiming.Never` in
the constructor of the context.

Entity Framework Core creates a unique index on the foreign key of a one-to-one relationship on its own. The
soft-deleted row keeps the key and still holds the place: saving another dependent for the same principal fails with
`DbUpdateException`. To free the place, declare the index with a filter, written in the syntax of the database, and
generate the migration:

```csharp
modelBuilder.Entity<Profile>()
  .HasIndex(profile => profile.CustomerId)
  .IsUnique()
  .HasFilter("deleted = 0"); // SQLite; on PostgreSQL, "deleted = FALSE"
```

With the filtered index, `customer.Profile = newProfile` soft-deletes the old one and inserts the new one in the same
save. With [`TenantForeignKeys`](#foreign-keys-between-tenants) on, the foreign key carries the tenant, and so does the
index: `HasIndex(profile => new { profile.TenantId, profile.CustomerId })`, in that order. Without the tenant, Entity
Framework Core creates another unique index, without the filter.

**Replace in one save, or in another context.** When the old dependent was already soft-deleted by an earlier save of the
same context, `customer.Profile = newProfile` deletes its row for real, with or without the filtered index, and the
database cascade takes its dependents with it.

**To move the dependent to another principal, assign it straight to the new one** (`other.Profile = customer.Profile`) or
change its foreign key. If the old navigation is set to `null` in the same save (`customer.Profile = null`), Entity
Framework Core keeps it marked for removal, and it reaches the new principal already soft-deleted, without an error.

When the new principal already has a dependent, use the filtered index and take two saves: in the first, the `Remove()`
of the one that leaves; in the second, **in another context**, the move of the one that comes in. In a single save, the
two `UPDATE` statements go out in primary key order, and, depending on that order, the save fails with
`DbUpdateException`.

With the filtered index, a principal can have several rows, one active and the others deleted. **Read the deleted ones
with `AsNoTracking()`.** When a context tracks two dependents of the same principal, Entity Framework Core keeps the last
one loaded and unlinks the other, and the next save removes the unlinked one: the active one is soft-deleted, and the one
that was already deleted is deleted for real.

### Avoiding a mass delete by cascade

A soft delete is an `UPDATE`, so the database cascade does not fire. It fires on every real `DELETE` of a principal,
and then reaches **every** dependent of the relationships with `Cascade`, loaded or not, soft-deletable or not, and
the dependents of those dependents. A real `DELETE` happens when:

- the principal does not support soft delete (`DetailedEntity`, `VersionedEntity`, an entity of the application);
- the principal was already soft-deleted, and `Remove()` purges it (see
  [Removing an entity that is already deleted](#removing-an-entity-that-is-already-deleted));
- the entity is unlinked with `null` from its principal, in a [one-to-one relationship](#one-to-one-relationships);
- `SoftDelete` is off;
- `ExecuteDelete` or SQL sent directly deletes the rows.

With the default `Cascade` on `Customer → Project → Milestone`, purging one customer deletes all of its projects and
all of their milestones, including the ones the application never read. Choose the behavior of each relationship on
purpose:

| Relationship                                                   | Behavior                          | Result                                                                                                                                                          |
| -------------------------------------------------------------- | --------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Between records that live on their own (customer → project)    | `Restrict`                        | The real delete of the principal fails while it has dependents. The application deals with the dependents first                                                 |
| Parts that only exist with the principal (project → milestone) | `ClientCascade`                   | The loaded parts follow the principal, as in the table above. A real delete with parts that were not loaded is refused by the database instead of deleting them |
| Parts that the database may delete with the principal          | `Cascade` (default when required) | The database deletes every part on a real delete, loaded or not. Keep it where that is the intent                                                               |

```csharp
modelBuilder.Entity<Project>()
  .HasOne(project => project.Customer)
  .WithMany()
  .OnDelete(DeleteBehavior.Restrict);

modelBuilder.Entity<Milestone>()
  .HasOne(milestone => milestone.Project)
  .WithMany(project => project.Milestones)
  .OnDelete(DeleteBehavior.ClientCascade);
```

To purge a principal with `ClientCascade`, load its parts in the same query, with
`IgnoreQueryFilters([ModelBuilderExtensions.SoftDeleteFilterName])`: without it, the parts that were soft-deleted are
not loaded, and the database refuses the purge.

`Restrict` is checked by Entity Framework Core on the dependents it tracks, and by the database on a real `DELETE`:

| Situation, with `Restrict`                                | Result                                                                                                         |
| --------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------- |
| Required relationship, dependents loaded                  | `Remove()` itself throws `InvalidOperationException`, also on a soft-deletable principal, and nothing is saved |
| Required relationship, dependents not loaded, real delete | The database refuses it: `DbUpdateException`                                                                   |
| Optional relationship, dependents loaded                  | Their foreign key becomes `null` and the principal is removed                                                  |
| Optional relationship, dependents not loaded, real delete | The database refuses it: `DbUpdateException`                                                                   |
| Soft-deletable principal, dependents not loaded           | The principal is soft-deleted and the dependents stay, pointing to it: the database only sees an `UPDATE`      |

The database does not block a soft delete. To refuse soft-deleting a principal that still has active dependents,
check before `Remove()`:

```csharp
if (await context.Projects.AnyAsync(project => project.CustomerId == customer.Id, cancellationToken))
{
  throw new ConflictException("Customer.HasProjects");
}

context.Customers.Remove(customer);
```

With [`TenantForeignKeys`](#foreign-keys-between-tenants) on, every cascade stays inside the tenant: a dependent can
only reference a principal of its own tenant. With the option off, a dependent of tenant Y that references a principal
of tenant X is accepted, and the database deletes it when tenant X deletes the principal for real.

---

## 📐 Conventions

`ApplyTooarkConventions()` goes over the entity types that are already in the model and applies:

| Convention          | Applies to the entities that implement                      | Effect                                                                                                                                    |
| ------------------- | ----------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------- |
| Soft delete filter  | `ISoftDeletable` (`SoftDeletableEntity`, `AuditableEntity`) | Query filter `!Deleted` on the entity (on the root of the hierarchy)                                                                      |
| Concurrency token   | `IVersioned` (`VersionedEntity`, `AuditableEntity`)         | `Version` becomes a concurrency token                                                                                                     |
| Tenant              | `ITenantEntity`                                             | Named filter `Tooark.Tenant`, `TenantId` as concurrency token and an index (with the context; see [Tenant Isolation](#-tenant-isolation)) |
| Tenant foreign keys | `ITenantEntity`, with `TenantForeignKeys`                   | Foreign keys between tenant entities composed with the tenant (see [Foreign keys between tenants](#foreign-keys-between-tenants))         |

### Call it last

Call `ApplyTooarkConventions()` at the end of `OnModelCreating`:

- the method only sees the entity types that are already in the model;
- an entity type has a single unnamed query filter. When the entity **already has** a filter, the method keeps it and combines the two with AND. A `HasQueryFilter` called **after** the method replaces the soft delete filter, and the deleted rows come back in the queries.

```csharp
protected override void OnModelCreating(ModelBuilder modelBuilder)
{
  modelBuilder.Entity<Product>().HasQueryFilter(product => product.Active);

  // Result: product.Active && !product.Deleted
  modelBuilder.ApplyTooarkConventions();
}
```

`IgnoreQueryFilters()` turns off the combined filter as a whole: the application's filter and the soft delete filter.

### Named filters (Entity Framework Core 10)

Entity Framework Core 10 has named query filters and does not accept a named and an unnamed filter on the same entity. By default the soft delete filter is an unnamed filter, combined with the application's, with one exception: when the entity already has **named** filters, the soft delete filter is added as a named filter too, under `ModelBuilderExtensions.SoftDeleteFilterName` (`"Tooark.SoftDelete"`). Every entity that implements `ITenantEntity` is in this case, because the tenant filter is always named. It can then be turned off on its own:

```csharp
var withDeleted = await context.Products
  .IgnoreQueryFilters([ModelBuilderExtensions.SoftDeleteFilterName])
  .ToListAsync(cancellationToken);
```

### Inheritance

Entity Framework Core only accepts a query filter on the root of a hierarchy. When the root is soft-deletable, the filter goes on the root and covers every derived type. A soft-deletable type under a root that is not soft-deletable — which requires mapping a Tooark base class itself, such as `DetailedEntity`, as the root — makes the method throw `Entities.Conventions.SoftDeleteRootNotSupported`, because there is nowhere to put the filter.

### Owned and keyless types

Owned types are skipped: they follow their owner. Keyless types get the filter, but not the concurrency token.

### Required navigations

A dependent that requires a soft-deletable principal is loaded with an inner join when the principal is included, so it disappears from the result once the principal is soft-deleted. Entity Framework Core logs a model validation warning for these relationships. Give the dependent a matching filter or make the navigation optional.

### Concurrency

With `Version` as a concurrency token, each `UPDATE` and `DELETE` carries `WHERE version = <value read>`. When another context changed the row in the meantime, `SaveChanges` throws `DbUpdateConcurrencyException` — also for a soft delete, which is an update.

`Version` is incremented in the application, by `SetUpdatedBy`. The token only detects a conflict if something increments it: the interceptor, or the application when `StampAudit` is off.

---

## 🏢 Tenant Isolation

An entity that implements `ITenantEntity`, from
[`Tooark.Entities`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Entities/README.md#-tenant-interfaces),
belongs to a tenant. With the context passed to `ApplyTooarkConventions(this)`, the package isolates the tenants on
both sides:

- **Queries**: a named query filter, `Tooark.Tenant`, keeps only the rows of the current tenant. Without a current
  tenant, the queries return nothing (fail closed).
- **Writes**: the interceptor fills the tenant of the new rows and refuses any write to another tenant.

The tenant id stored in the entity is the internal `Guid` of the tenant, like the `Id` of the Tooark entities. The
identifier that comes from the identity provider (the `tid` claim of Microsoft Entra ID, the `org_id` of Auth0) is
read as text and mapped to the internal `Guid` when the tenant is resolved — in an API, by
[`Tooark.AspNetCore`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.AspNetCore/README.md#tenant-resolution).
The settings of each tenant (plan, limits, keys, connection) stay in the application: the package only provides the
tenant context and the integration points.

### The pieces

| Piece                                          | Package                               | Role                                                                 |
| ---------------------------------------------- | ------------------------------------- | -------------------------------------------------------------------- |
| `ITenantEntity`                                | `Tooark.Entities`                     | Marks the entity; it exposes `Guid TenantId` with a private setter   |
| `ITenantProvider`                              | `Tooark.Entities`                     | Tells the current tenant (`Guid? TenantId`), or `null`               |
| `ITenantDbContext`                             | `Tooark.Entities.EntityFrameworkCore` | Implemented by the context: `Guid? CurrentTenantId`, read per query  |
| `ApplyTooarkConventions(this)`                 | `Tooark.Entities.EntityFrameworkCore` | Adds the tenant filter, the concurrency token and the index          |
| `EntityConventionOptions.TenantForeignKeys`    | `Tooark.Entities.EntityFrameworkCore` | Puts the tenant in the foreign keys between tenant entities (opt-in) |
| `AddTooarkEntityFrameworkCore<TUser, TTenant>` | `Tooark.Entities.EntityFrameworkCore` | Registers the application's `ITenantProvider` (scoped) with the user |
| `AddTooarkTenant`, `UseTooarkTenant`           | `Tooark.AspNetCore`                   | Resolves the tenant of each request from the signed-in user          |

### Complete example

The entity declares `TenantId` with a private setter:

```csharp
using Tooark.Entities;
using Tooark.Entities.Interfaces;

public sealed class Project : AuditableEntity, ITenantEntity
{
  private Project() { }

  public Project(string name) => Name = name;

  public Guid TenantId { get; private set; }

  public string Name { get; private set; } = string.Empty;

  public void Rename(string name) => Name = name;
}
```

The context implements `ITenantDbContext` by forwarding the `ITenantProvider` it receives, and passes itself to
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

  public DbSet<Project> Projects => Set<Project>();

  // The application's own tenant table: it does not implement ITenantEntity, so it is not filtered
  public DbSet<Tenant> Tenants => Set<Tenant>();

  protected override void OnModelCreating(ModelBuilder modelBuilder)
  {
    modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

    // Last, with the context: the tenant filter reads CurrentTenantId at each query
    modelBuilder.ApplyTooarkConventions(this);
  }
}
```

`Program.cs` of an API with Microsoft Entra ID, whose `tid` claim is already a GUID used as the tenant id:

```csharp
using Tooark.AspNetCore.Injections;
using Tooark.AspNetCore.Middlewares;
using Tooark.Entities.EntityFrameworkCore.Extensions;
using Tooark.Entities.EntityFrameworkCore.Injections;

builder.Services.AddHttpContextAccessor();
builder.Services.AddTooarkTenant();   // claim "tid"; the value is accepted when it is a GUID
builder.Services.AddTooarkEntityFrameworkCore<HttpContextCurrentUser>();

builder.Services.AddDbContext<AppDbContext>((sp, options) => options
  .UseNpgsql(connectionString)
  .AddTooarkInterceptors(sp));

var app = builder.Build();

app.UseAuthentication();
app.UseTooarkTenant();   // after the authentication, before the authorization and the endpoints
app.UseAuthorization();
```

With an identity provider whose identifier is not the internal `Guid` — an Auth0 organization `org_abc123`, or an
Entra `tid` that the application keeps next to its own tenant id — a resolver maps it:

```csharp
using Microsoft.EntityFrameworkCore;
using Tooark.AspNetCore.Tenancy;

public sealed class OrganizationTenantResolver(AppDbContext context) : ITenantResolver
{
  public async ValueTask<Guid?> ResolveAsync(string externalTenantId, CancellationToken cancellationToken = default) =>
    await context.Tenants
      .Where(tenant => tenant.OrganizationId == externalTenantId)   // "org_abc123"
      .Select(tenant => (Guid?)tenant.Id)
      .SingleOrDefaultAsync(cancellationToken);
}
```

```csharp
builder.Services.AddTooarkTenant<OrganizationTenantResolver>(options => options.ClaimType = "org_id");
```

The resolver runs once per authenticated request; keep a cache inside it when the lookup has a cost — with
[`Tooark.Caching`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Caching/README.md#tenant-resolver-with-cache), in the `Shared` scope, because there is
no tenant yet. An unknown organization returns `null`, and the request has no tenant.

A handler then works as if there were a single tenant:

```csharp
var project = new Project("Portal");

context.Projects.Add(project);
await context.SaveChangesAsync(cancellationToken);   // project.TenantId = current tenant

var projects = await context.Projects.ToListAsync(cancellationToken);   // only the current tenant
```

### How the filter reads the tenant

Entity Framework Core builds the model once per context type, so a value captured in `OnModelCreating` would freeze
the first tenant. The filter references the context instead — `entity.TenantId == context.CurrentTenantId` — and
Entity Framework Core replaces that reference, at each query, with the instance that is querying. The tenant goes to
the database as a parameter: the compiled query is shared by every tenant, and each execution reads `CurrentTenantId`
again. `null` and `Guid.Empty` match no row.

The same `CurrentTenantId` is the source of the interceptor, so the queries and the writes always see the same
tenant. In a context that does not implement `ITenantDbContext`, the interceptor reads the `ITenantProvider` of the
provider given to `AddTooarkInterceptors`.

### Write rules

The interceptor checks the tenant rules on every entry of the save before changing anything: a save that breaks one
stamps nothing and writes nothing.

| Situation                         | With a current tenant                                                                             | Without a current tenant      |
| --------------------------------- | ------------------------------------------------------------------------------------------------- | ----------------------------- |
| Added, `TenantId` empty           | Receives the current tenant                                                                       | `Entities.Tenant.NotResolved` |
| Added, `TenantId` set             | Accepted when it is the current tenant, otherwise `Entities.Tenant.Mismatch`                      | Accepted                      |
| Modified or removed               | The value read from the database must be the current tenant, otherwise `Entities.Tenant.Mismatch` | Accepted                      |
| `TenantId` of a saved row changed | `Entities.Tenant.Changed`                                                                         | `Entities.Tenant.Changed`     |

The rules apply whatever the `EntityAuditOptions` are, also with `StampAudit` and `SoftDelete` off. A save that only
touches entities without a tenant does not read the tenant.

The rules look at the `TenantId` of the rows being saved, not at the rows they point to: with the defaults, a foreign
key to a row of another tenant is accepted. [`TenantForeignKeys`](#foreign-keys-between-tenants) closes that gap in
the database. With the option on, changing the `TenantId` of an entity that other entities reference throws
`InvalidOperationException` from Entity Framework Core itself, before `Entities.Tenant.Changed`, because the tenant
became part of a key of that entity.

On tenant entities with a key, `TenantId` is also a concurrency token: every `UPDATE` and `DELETE` carries
`WHERE tenant = <value read>`. A disconnected entity attached with `Update()` or `Remove()` that claims the current
tenant for a row of another tenant changes nothing: the save throws `DbUpdateConcurrencyException`.

### Fail closed

There is no "all tenants" mode by accident. Without a current tenant — a request without a signed-in user, a claim
that maps to no tenant, a job that did not set one — the tenant entities do not show up in the queries, and adding a
tenant entity without `TenantId` throws `Entities.Tenant.NotResolved`. Entities without `ITenantEntity` are not
affected.

### Administrative and background code

The administrative or background code turns the tenant filter off **explicitly**, by name, and keeps the soft delete
filter:

```csharp
// Every tenant, without the deleted rows
var all = await context.Projects
  .IgnoreQueryFilters([ModelBuilderExtensions.TenantFilterName])
  .ToListAsync(cancellationToken);

// Every tenant, with the deleted rows
var everything = await context.Projects.IgnoreQueryFilters().ToListAsync(cancellationToken);
```

Code that runs without a current tenant can write to any tenant, as long as it sets `TenantId` on the new entities:
the interceptor accepts an explicit `TenantId` when there is no current tenant. Code that works for one tenant at a
time sets the tenant of its own scope instead, and gets the same filter and stamping as a request. In an API with
`Tooark.AspNetCore`:

```csharp
await using var scope = scopeFactory.CreateAsyncScope();

scope.ServiceProvider.GetRequiredService<TenantContext>().SetTenantId(job.TenantId);

var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
// queries filtered by job.TenantId; new entities receive it
```

In a worker without ASP.NET Core, implement `ITenantProvider` with a settable property, register it as scoped
(`AddTooarkEntityFrameworkCore<TUser, TTenant>`) and set it at the start of each job.

### Conventions on the tenant roots

On each hierarchy root that implements `ITenantEntity`, `ApplyTooarkConventions(this)` adds:

- the named filter `Tooark.Tenant` (`ModelBuilderExtensions.TenantFilterName`);
- the soft delete filter as the named filter `Tooark.SoftDelete`, because Entity Framework Core 10 does not accept a
  named and an unnamed filter on the same entity;
- `TenantId` as a concurrency token, when the entity has a key;
- an index on `TenantId`, when the entity has a key and the application has not declared an index that starts with
  `TenantId`. Every query on the entity filters by tenant, and without the index each one would scan the table; an
  index of the application such as `HasIndex(p => new { p.TenantId, p.Name })` already serves the filter, and no
  other is added.

The filter goes on the root and covers the derived types. The model build fails with a clear key when the isolation
cannot be guaranteed:

| Case                                                                 | Key                                            |
| -------------------------------------------------------------------- | ---------------------------------------------- |
| `ApplyTooarkConventions()` without the context, with tenant entities | `Entities.Conventions.TenantContextRequired`   |
| The application declared an unnamed filter on a tenant entity        | `Entities.Conventions.TenantAnonymousFilter`   |
| A tenant type under a hierarchy root without a tenant                | `Entities.Conventions.TenantRootNotSupported`  |
| `TenantId` ignored, mapped as a shadow property or not a `Guid`      | `Entities.Conventions.TenantPropertyNotMapped` |

Name the application's own filters on tenant entities, and turn them off by name:

```csharp
modelBuilder.Entity<Project>().HasQueryFilter("Active", project => project.Active);

modelBuilder.ApplyTooarkConventions(this);

// Three filters: "Active", "Tooark.SoftDelete" and "Tooark.Tenant"
var inactiveToo = await context.Projects.IgnoreQueryFilters(["Active"]).ToListAsync(cancellationToken);
```

A model without tenant entities gets exactly what the overload without the context gives.

### Foreign keys between tenants

The filter keeps another tenant's rows out of the queries, and the interceptor keeps a save from writing them. Neither
checks what a foreign key points to: a milestone of tenant Y saved with the `ProjectId` of a project of tenant X is
accepted. The filter hides that project from tenant Y, but the reference is in the database, and a cascade from tenant
X reaches the milestone of tenant Y.

The `TenantForeignKeys` option, off by default in 5.x, makes the database refuse the reference:

```csharp
modelBuilder.ApplyTooarkConventions(this, options => options.TenantForeignKeys = true);
```

Each foreign key from a tenant entity to another tenant entity gets the tenant in front of its columns, and the
principal gets a unique key on the pair. In SQL, with the names of the application's mapping:

```sql
ALTER TABLE projects ADD CONSTRAINT "AK_projects_TenantId_id" UNIQUE ("TenantId", id);

ALTER TABLE milestones ADD CONSTRAINT "FK_milestones_projects_TenantId_ProjectId"
  FOREIGN KEY ("TenantId", "ProjectId") REFERENCES projects ("TenantId", id) ON DELETE CASCADE;
```

What changes and what does not:

- The database refuses a reference to a row of another tenant on every write path: `SaveChanges`, `ExecuteUpdate`
  and SQL sent directly.
- Every cascade stays inside the tenant.
- The relationship keeps its navigations, whether it is required and its delete behavior; only the columns change.
  The application code stays the same: `milestone.Project = project` or `milestone.ProjectId = id`, and the
  interceptor fills the `TenantId` before the insert.
- An optional foreign key with `null` points to nothing and is not checked.
- Reads are still the filter's job, and SQL sent directly still reads and changes any tenant (see
  [Limitations](#-limitations)).

How each relationship is handled:

| Relationship                                                                   | Result                                                                                                                                                          |
| ------------------------------------------------------------------------------ | --------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| From a tenant entity to another tenant entity                                  | `(TenantId, ForeignKey)` pointing to `(TenantId, Key)`                                                                                                          |
| From a tenant entity to an entity without a tenant (country, plan)             | Kept as declared                                                                                                                                                |
| Declared by the application with `TenantId` in the same position on both sides | Kept as declared                                                                                                                                                |
| To an alternate key, `HasPrincipalKey(customer => customer.Code)`              | `(TenantId, CustomerCode)` pointing to `(TenantId, Code)`. The key on `Code` that the application declared stays, and keeps the code unique across every tenant |
| Many-to-many with a join entity that implements `ITenantEntity`                | Each side of the join gets the tenant                                                                                                                           |
| Owned types and keyless entities                                               | Skipped: an owned type follows its owner, and a keyless entity does not write                                                                                   |

For a code that is unique per tenant, declare the pair yourself — `HasPrincipalKey(customer => new { customer.TenantId,
customer.Code })` with `HasForeignKey(purchase => new { purchase.TenantId, purchase.CustomerCode })` — and the package
keeps it.

The model build fails, with the relationship in the message, when the tenant cannot be added:

| Case                                                                                                                                                                                                                 | Key                                                  |
| -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------- |
| An entity without a tenant references a tenant entity: the join table that Entity Framework Core creates on its own in a many-to-many, a foreign key declared in an owned type, a child left without `ITenantEntity` | `Entities.Conventions.TenantForeignKeyWithoutTenant` |
| `DeleteBehavior.SetNull`: the database would set the `TenantId` to `null` too. Use `ClientSetNull` (the default of an optional relationship), `Restrict` or `Cascade`                                                | `Entities.Conventions.TenantForeignKeySetNull`       |
| The foreign key already uses `TenantId`, but in another position, or the tenant is on one side only                                                                                                                  | `Entities.Conventions.TenantForeignKeyNotSupported`  |

Side effects of the option:

- The `TenantId` of a principal becomes part of a key. Changing it on a tracked entity throws
  `InvalidOperationException` from Entity Framework Core ("part of a key"), before the interceptor's
  `Entities.Tenant.Changed`.
- The index on `TenantId` that the convention adds is left out where a key or another index already starts with
  `TenantId`: on the principal, the unique key; on the dependent, the index of the composite foreign key.
- Moving a row to another tenant is refused by the database while it references or is referenced by other rows (see
  [Limitations](#-limitations)).

Turning it on in an existing database:

1. Look for references between tenants before generating the migration: the migration fails on the first one. For
   each relationship between tenant entities:

   ```sql
   SELECT m.id, m."TenantId", p."TenantId" AS project_tenant
   FROM milestones m
   JOIN projects p ON p.id = m."ProjectId"
   WHERE m."TenantId" <> p."TenantId";
   ```

2. Fix or remove the rows found: they are the leak that the option closes.
3. Turn the option on, generate the migration (`dotnet ef migrations add TenantForeignKeys`) and review it: a unique
   key on each principal, the foreign keys recreated with the tenant, the indexes replaced.
4. Apply it in a maintenance window when the tables are large: the database checks every row against the new keys.

**From v6 on, `TenantForeignKeys` is on by default.** Turning it on in 5.x takes the migration on the application's own
schedule; an application that wants to keep the current schema in v6 sets `options.TenantForeignKeys = false`.

### Sharing data between tenants

Customer A, in tenant X, wants to share project J with customer B, in tenant Y. Copying J to tenant Y duplicates the
data, and pointing rows of tenant Y to J is a reference between tenants, the one `TenantForeignKeys` refuses. The
recommended way is the **guest**: the data stays in tenant X, and B works inside tenant X, limited to J.

- The application records the invitation in tenant X, for example a `ProjectMember` with the project, the user of B
  and the role (read or edit). It is a tenant entity like the others.
- When B opens J, the request runs with tenant X: the queries see the rows of X, the new rows (a milestone, a
  comment) receive X, and every reference stays inside X, as the composite foreign keys require.
- The authorization of the application limits B to the projects of the invitation, in every handler or in a policy:
  inside tenant X, the tenant filter does not tell J from the other projects.
- The request gets tenant X from the claim that `UseTooarkTenant` reads (see
  [Tenant resolution](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.AspNetCore/README.md#tenant-resolution)).
  The identity providers that have organizations issue it per tenant: a guest of Microsoft Entra ID (B2B) signs in to
  tenant X and gets its `tid`; a member of several Auth0 organizations signs in to X and gets its `org_id`. When the
  application has its own tenant switch, it issues the claim only after checking that the user is a member of the
  chosen tenant — for example in an `IClaimsTransformation` that replaces the claim — and never takes the tenant from
  a header or a parameter as it comes. A user with two different values of the claim has no tenant.

Revoking the access is removing the invitation: the data never left tenant X. The same pattern serves read-only
sharing, with a read role.

### Tables without a tenant

An entity that does not implement `ITenantEntity` has no tenant filter and no tenant rule: every tenant reads and
writes all of its rows.

- Implement `ITenantEntity` on every entity that holds data of a customer, including the children whose parent
  already has a tenant (the milestones of a project, the lines of an order). The filter applies to the entity being
  queried: a child without a tenant is read by any tenant that queries it directly, even when its parent is hidden.
- Leave without a tenant only the data that is the same for every tenant: reference tables (countries, currencies),
  the plans, and the tenant table itself.
- Pin that list in a test, so that a new entity without a tenant is a decision and not an oversight:

  ```csharp
  var global = context.Model.GetEntityTypes()
    .Where(type => !type.IsOwned() && !typeof(ITenantEntity).IsAssignableFrom(type.ClrType))
    .Select(type => type.DisplayName())
    .Order();

  Assert.Equal(["Country", "Plan", "Tenant"], global);
  ```

- With `TenantForeignKeys` on, an entity without a tenant that references a tenant entity fails the model build
  (`Entities.Conventions.TenantForeignKeyWithoutTenant`), which points out the children left without a tenant.

---

## 🔄 Lifetimes and AddDbContextPool

The interceptor is registered as transient and holds no state between saves. It is created by the service provider passed to `AddTooarkInterceptors(sp)` and resolves `ICurrentUser` from that same provider at each save. Which provider that is depends on how the context is registered:

| Registration                                                                     | Provider received | `ICurrentUser` lifetime that works |
| -------------------------------------------------------------------------------- | ----------------- | ---------------------------------- |
| `AddDbContext((sp, options) => ...)`                                             | The request scope | Scoped, singleton or transient     |
| `AddDbContextPool`, `AddDbContextFactory`, `AddDbContext` with singleton options | The root provider | Singleton only                     |

With options built from the root provider, register the current user as a singleton **before** `AddTooarkEntityFrameworkCore`, so that the scoped registration of the package does not take place:

```csharp
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<ICurrentUser, HttpContextCurrentUser>();
builder.Services.AddTooarkEntityFrameworkCore();

builder.Services.AddDbContextPool<AppDbContext>((sp, options) => options
  .UseNpgsql(connectionString)
  .AddTooarkInterceptors(sp));
```

An implementation over `IHttpContextAccessor` is safe as a singleton: the accessor is a singleton and reads the request of the current call.

A scoped `ICurrentUser` with options built from the root provider is a configuration error:

- with scope validation on (the default of the ASP.NET Core host in Development), the save throws `Entities.Audit.CurrentUserNotResolved`;
- with scope validation off, the container resolves the scoped service from the root provider as a single instance for the whole application, which does not see the state of the request. The package cannot detect this case: keep scope validation on in development and register the user as a singleton.

The tenant takes another path. With `AddDbContext`, the context receives the scoped `ITenantProvider` in its
constructor. A pooled context only receives the options, so the tenant is handed over on each lease: a scoped factory
takes the context from the pool and gives it the `ITenantProvider` of the request, and the context lets go of it when
it goes back to the pool. The interceptor reads the tenant from the context (`ITenantDbContext`), so it needs nothing
scoped from the container:

```csharp
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), ITenantDbContext
{
  public ITenantProvider? TenantProvider { get; set; }

  // Read at each query, like the context outside the pool
  public Guid? CurrentTenantId => TenantProvider?.TenantId;

  public DbSet<Project> Projects => Set<Project>();

  protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.ApplyTooarkConventions(this);

  // The instance goes back to the pool when disposed: the provider goes with it, so the next lease does not inherit it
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

The context reads the tenant at each query, so a context leased before the tenant is resolved — by a resolver that
injects it, for instance — still sees the tenant of the request. The recipe depends on the `Dispose` and
`DisposeAsync` overrides. Lease the context only through the factory: a context taken straight from
`IDbContextFactory` has no tenant and sees no tenant row. In a context that does not implement `ITenantDbContext`, the interceptor resolves
`ITenantProvider` from the provider it received, and a scoped one behind a pool throws
`Entities.Tenant.ProviderNotResolved`.

---

## 🤖 Background Jobs

A worker, a seeder or a scheduled job has no signed-in user. Set `SystemUserId` and the interceptor uses it as the author. `ICurrentUser` does not need to be registered:

```csharp
builder.Services.AddTooarkEntityFrameworkCore(options =>
{
  options.SystemUserId = Guid.Parse("00000000-0000-0000-0000-000000000001");
});

builder.Services.AddDbContext<AppDbContext>((sp, options) => options
  .UseNpgsql(connectionString)
  .AddTooarkInterceptors(sp));
```

In an application that has both — an API with hosted services — the current user wins when it has an identifier, and `SystemUserId` covers the work done outside a request.

Outside a request there is no current tenant either: the tenant entities do not show up in the queries until the job
turns off the tenant filter or sets the tenant of its scope (see
[Administrative and background code](#administrative-and-background-code)).

---

## 🧩 With Tooark.Mediator.EntityFrameworkCore

[`Tooark.Mediator.EntityFrameworkCore`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Mediator.EntityFrameworkCore/README.md) moves `SaveChanges` to the end of the command pipeline. The interceptor runs inside that `SaveChanges`, so the two packages combine without extra configuration:

```csharp
builder.Services.AddTooarkEntityFrameworkCore<HttpContextCurrentUser>();
builder.Services.AddDbContext<AppDbContext>((sp, options) => options
  .UseNpgsql(connectionString)
  .AddTooarkInterceptors(sp));

builder.Services.AddTooarkMediator(typeof(Program).Assembly);
builder.Services.AddTooarkMediatorUnitOfWork<AppDbContext>();
```

The handler changes the entity and returns, with no `SaveChanges` and no `SetUpdatedBy`:

```csharp
public sealed class RenameProductHandler(AppDbContext context) : ICommandHandler<RenameProduct, Guid>
{
  public async Task<Guid> HandleAsync(RenameProduct request, CancellationToken cancellationToken = default)
  {
    var product = await context.Products.SingleAsync(p => p.Id == request.Id, cancellationToken);

    product.Rename(request.Name);

    // No SetUpdatedBy and no SaveChanges: the pipeline saves and the interceptor stamps
    return product.Id;
  }
}
```

A handler that already calls `SetUpdatedBy` keeps working: the interceptor recognizes the stamp and `Version` goes up once. In the `Transaction` strategy, a handler that saves more than once gets one stamp per save that changed the entity.

---

## 🚧 Limitations

- **Bulk operations.** `ExecuteUpdate` and `ExecuteDelete` do not go through `SaveChanges`: no stamping, no soft delete (`ExecuteDelete` deletes the rows), no change of `Version` and no tenant rule. They do follow the query filters: on a tenant entity they only reach the rows of the current tenant, and nothing without a tenant.
- **Raw SQL is not blocked.** The tenant and soft delete filters are part of the LINQ queries that Entity Framework Core builds, and the tenant rules are part of `SaveChanges`. SQL sent directly goes through neither, so nothing stops it: `Database.ExecuteSql`, `Database.SqlQuery`, Dapper or ADO.NET on the same connection read and change the rows of every tenant, the soft-deleted ones included. Filter `deleted` and `TenantId` in the SQL itself, with the tenant of `ITenantDbContext.CurrentTenantId` as a parameter. `FromSql` on a `DbSet` is the exception: Entity Framework Core builds the query around the SQL and applies the filters (a SQL that cannot be composed, such as a stored procedure call, cannot take them). With `TenantForeignKeys` on, the database still refuses a reference to another tenant written by SQL, but not reading or changing the rows of another tenant: that takes a policy in the database, such as the row-level security of PostgreSQL, which the package does not configure.
- **References between tenants.** With `TenantForeignKeys` off, the default in 5.x, a foreign key to a row of another tenant is accepted: the interceptor checks the tenant of the row being saved, not of the row it points to. Turn the option on (see [Foreign keys between tenants](#foreign-keys-between-tenants)), or assign the reference from an entity read through the filter — `milestone.Project = await context.Projects.SingleAsync(p => p.Id == request.ProjectId, cancellationToken)` — instead of copying an id from the request.
- **Owned types and children.** A change made only in an owned type or in a child entity does not mark the owner as modified, so the owner is not stamped. Call `SetUpdatedBy` on the owner when the change must count as a change of the owner.
- **Disconnected entities.** The detection compares current and original values. An entity attached with `Update()` takes its current values as the original ones, so the interceptor stamps it. Do not call `SetUpdatedBy` before attaching: on a `DetailedEntity` the author is replaced by the current user, and on an entity with `Version` the save fails with `DbUpdateConcurrencyException`, because the version taken as original is no longer the one in the database.
- **Dependents that were not loaded.** A soft delete does not reach the dependents that are not tracked (see [Cascade](#cascade)).
- **Unique indexes.** A soft-deleted row still occupies its values in a unique index. Use a filtered index when the value must be reusable. A one-to-one relationship has a unique index that Entity Framework Core creates on its own (see [One-to-one relationships](#one-to-one-relationships)).
- **`FileEntity.Type`.** `EFileType` is a class, and Entity Framework Core does not map it by convention. The package does not configure it: `modelBuilder.Entity<Attachment>().Property(a => a.Type).HasConversion(type => type.ToInt(), id => (EFileType)id)`.
- **Unique indexes and tenants.** A unique index on a tenant entity is unique across every tenant. Put `TenantId` in it (`HasIndex(p => new { p.TenantId, p.Code }).IsUnique()`) when the value is unique per tenant; that index also replaces the one the package would add.
- **The tenant conventions change the model.** The index and the concurrency token on `TenantId` show up in the next migration, and so do the unique keys and the composite foreign keys of `TenantForeignKeys`.
- **Moving a row to another tenant.** `TenantId` of a saved row cannot change through `SaveChanges`. A backfill or a move between tenants goes through `ExecuteUpdate` with `IgnoreQueryFilters([ModelBuilderExtensions.TenantFilterName])`, or through SQL. With `TenantForeignKeys` on, the database also refuses moving a row that references or is referenced by other rows, whichever moves first: the move becomes a data migration in SQL that deals with the constraints, for example by dropping and recreating them in the same transaction.
- **Contexts without the tenant filter.** The filter only exists in the context that calls `ApplyTooarkConventions(this)`. A context that maps tenant entities without calling the conventions has no filter; the interceptor still applies the write rules there.

---

## 📝 Usage Examples

### Entities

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

### Context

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

### Create, update and remove

```csharp
// Created without an author: the interceptor fills CreatedById, CreatedAt, UpdatedById and UpdatedAt
var product = new Product("Pen");

context.Products.Add(product);
await context.SaveChangesAsync(cancellationToken); // Version = 1

// Changed without SetUpdatedBy: the interceptor fills UpdatedById and UpdatedAt
product.Rename("Blue pen");
await context.SaveChangesAsync(cancellationToken); // Version = 2

// Removed: the row stays, with Deleted, DeletedById and DeletedAt
context.Products.Remove(product);
await context.SaveChangesAsync(cancellationToken); // Version = 3
```

### Concurrency conflict

```csharp
try
{
  await context.SaveChangesAsync(cancellationToken);
}
catch (DbUpdateConcurrencyException)
{
  // Another request changed the row after it was read: reload and apply the change again, or return 409
}
```

---

## 📋 Dependencies

| Package                                                                                                                                         | Version | Usage                                          |
| ----------------------------------------------------------------------------------------------------------------------------------------------- | ------- | ---------------------------------------------- |
| [`Tooark.Entities`](https://www.nuget.org/packages/Tooark.Entities)                                                                             | 5.x     | Base entities, audit methods, tenant contracts |
| [`Tooark.Exceptions`](https://www.nuget.org/packages/Tooark.Exceptions)                                                                         | 5.x     | Configuration and missing author errors        |
| [`Microsoft.EntityFrameworkCore`](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore)                                                 | 10.x    | Interceptor, change tracking and the model     |
| [`Microsoft.Extensions.DependencyInjection.Abstractions`](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection.Abstractions) | 10.x    | Container registration                         |

The package is part of the `Tooark` aggregator, so whoever installs `Tooark` already gets it.

---

## 🎯 Best Practices

- Call `ApplyTooarkConventions()` last in `OnModelCreating`.
- Use the `AddDbContext((sp, options) => ...)` overload, so that the interceptor receives the request scope.
- Keep scope validation on in development: it is what reports a scoped `ICurrentUser` behind a pooled context.
- Set `SystemUserId` in every application that writes outside a request, and use an identifier that exists in the users table when there is a foreign key.
- Load the dependents before removing a principal, when they must be soft-deleted with it (with `Cascade` or `ClientCascade`).
- Choose the delete behavior of each relationship: `Restrict` between records that live on their own, `ClientCascade` for the parts of a principal, and `Cascade` only where the database may delete every dependent (see [Avoiding a mass delete by cascade](#avoiding-a-mass-delete-by-cascade)).
- Implement `ITenantEntity` on every entity that holds data of a customer, children included, and pin the list of entities without a tenant in a test (see [Tables without a tenant](#tables-without-a-tenant)).
- Turn `TenantForeignKeys` on in new applications, and plan the migration of the existing ones before v6, when it becomes the default.
- Share data between tenants with guests in the owner's tenant, never with references between tenants (see [Sharing data between tenants](#sharing-data-between-tenants)).
- Handle `DbUpdateConcurrencyException` where entities with `Version` are updated.
- Do not mix bulk operations with entities that depend on the audit fields; when a bulk update is needed, set the audit columns in the same statement.
- On tenant entities, turn off the filters by name: `IgnoreQueryFilters([ModelBuilderExtensions.TenantFilterName])` in administrative code, `IgnoreQueryFilters([ModelBuilderExtensions.SoftDeleteFilterName])` to read the deleted rows of the current tenant. `IgnoreQueryFilters()` turns off both.
- Keep the settings of each tenant in the application, keyed by the internal tenant id.

---

## ⚠️ Error Codes and Solutions

| Message                                                                      | Exception                      | Description                                                                                                                        | Solution                                                                                                                          |
| ---------------------------------------------------------------------------- | ------------------------------ | ---------------------------------------------------------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------- |
| `Entities.Audit.CurrentUserRequired`                                         | `InternalServerErrorException` | The save needs an author and there is no current user and no `SystemUserId`                                                        | Sign the user in, or set `SystemUserId` for the work done outside a request                                                       |
| `Entities.Audit.CurrentUserNotResolved`                                      | `InternalServerErrorException` | `ICurrentUser` could not be resolved from the provider given to `AddTooarkInterceptors`                                            | With a pooled context or singleton options, register `ICurrentUser` as a singleton. See the `InnerException`                      |
| `Entities.Audit.InterceptorNotRegistered`                                    | `InternalServerErrorException` | `AddTooarkInterceptors` was called without the registration                                                                        | Call `AddTooarkEntityFrameworkCore` on the service collection                                                                     |
| `Entities.Conventions.SoftDeletePropertyNotMapped;{type}`                    | `InternalServerErrorException` | A soft-deletable entity has `Deleted` ignored, as a shadow property or not a `bool`                                                | Map `Deleted` (a property, or a field named `Deleted`); to delete for real, keep it mapped and set `SoftDelete = false`           |
| `Entities.Conventions.SoftDeleteRootNotSupported;{type};{root}`              | `InternalServerErrorException` | A soft-deletable type is under a hierarchy root that does not support soft delete                                                  | Do not map the Tooark base class as the root, or make the hierarchy start at a soft-deletable type                                |
| `Entities.Conventions.TenantContextRequired;{type}`                          | `InternalServerErrorException` | `ApplyTooarkConventions()` was called without the context, and the model has tenant entities                                       | Implement `ITenantDbContext` in the context and call `ApplyTooarkConventions(this)`                                               |
| `Entities.Conventions.TenantAnonymousFilter;{type}`                          | `InternalServerErrorException` | The application declared an unnamed query filter on a tenant entity                                                                | Give the filter a name: `HasQueryFilter("Name", ...)`                                                                             |
| `Entities.Conventions.TenantRootNotSupported;{type};{root}`                  | `InternalServerErrorException` | A tenant type is under a hierarchy root without a tenant                                                                           | Implement `ITenantEntity` on the root of the hierarchy                                                                            |
| `Entities.Conventions.TenantForeignKeyWithoutTenant;{dependent};{principal}` | `InternalServerErrorException` | With `TenantForeignKeys`, an entity without a tenant references a tenant entity                                                    | Implement `ITenantEntity` on the dependent; in a many-to-many, declare the join entity with a tenant (`UsingEntity<TJoin>`)       |
| `Entities.Conventions.TenantForeignKeySetNull;{dependent};{principal}`       | `InternalServerErrorException` | With `TenantForeignKeys`, the relationship uses `DeleteBehavior.SetNull`, which would set the `TenantId` to `null` in the database | Use `ClientSetNull`, `Restrict` or `Cascade`                                                                                      |
| `Entities.Conventions.TenantForeignKeyNotSupported;{dependent};{principal}`  | `InternalServerErrorException` | With `TenantForeignKeys`, the foreign key already uses `TenantId`, but not in the same position on both sides                      | Declare `(TenantId, ...)` pointing to `(TenantId, ...)` of the principal, or leave the tenant out of the foreign key              |
| `Entities.Conventions.TenantPropertyNotMapped;{type}`                        | `InternalServerErrorException` | `TenantId` is ignored, a shadow property or not a `Guid`                                                                           | Map `public Guid TenantId { get; private set; }`                                                                                  |
| `Entities.SoftDelete.PropertyNotMapped;{type}`                               | `InternalServerErrorException` | A soft-deletable entity without `Deleted` mapped was removed, with `SoftDelete` on                                                 | Map `Deleted`, or set `SoftDelete = false` to delete for real                                                                     |
| `Entities.Tenant.NotResolved;{type}`                                         | `InternalServerErrorException` | A tenant entity was added without `TenantId`, and there is no current tenant                                                       | Resolve the tenant (signed-in user, `UseTooarkTenant`), set it in the job scope, or set `TenantId`                                |
| `Entities.Tenant.Mismatch;{type}`                                            | `InternalServerErrorException` | The entity belongs to another tenant than the current one                                                                          | Write only the rows of the current tenant; administrative code runs without a current tenant                                      |
| `Entities.Tenant.Changed;{type}`                                             | `InternalServerErrorException` | The `TenantId` of a saved row was changed                                                                                          | Do not move rows between tenants through `SaveChanges`; see [Limitations](#-limitations)                                          |
| `Entities.Tenant.ProviderNotResolved`                                        | `InternalServerErrorException` | `ITenantProvider` could not be resolved from the provider given to `AddTooarkInterceptors`                                         | Implement `ITenantDbContext` in the context, or register `ITenantProvider` as a singleton behind a pool. See the `InnerException` |

`DbUpdateConcurrencyException` comes from Entity Framework Core, when the row was changed or deleted by someone else after it was read.

With `TenantForeignKeys` on, a reference to a row of another tenant that reaches the database fails with the
`DbUpdateException` of the provider (a foreign key violation), and changing the `TenantId` of a referenced entity
fails with the `InvalidOperationException` of Entity Framework Core ("part of a key").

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
