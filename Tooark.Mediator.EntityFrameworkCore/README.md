# Tooark.Mediator.EntityFrameworkCore

Library that moves Entity Framework Core persistence into the `Tooark.Mediator` pipeline, keeping handlers free of `SaveChanges`.

📖 **Docs:** [Tooark.Mediator.EntityFrameworkCore on the site](https://tooark.com/nuget-tooark/packages/tooark.mediator.entityframeworkcore.html) · [All packages](https://tooark.com/nuget-tooark/) · [API reference](https://tooark.com/nuget-tooark/api/index.html)

🌍 **Languages:** 🇺🇸 **English (this file)** · [🇧🇷 Português](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Mediator.EntityFrameworkCore/README.pt-BR.md)

---

## 📑 Contents

- [Overview](#-overview)
- [Installation](#-installation)
- [Configuration](#️-configuration)
- [Components](#-components)
- [Usage Examples](#-usage-examples)
- [Dependencies](#-dependencies)
- [Contributing](#-contributing)
- [Help & Security](#-help--security)
- [Support](#-support)
- [License](#-license)

---

## 📖 Overview

Every command handler ends with `await context.SaveChangesAsync(...)`. Repeated across dozens of handlers, the line becomes noise — and forgetting it produces a command that "works" without writing anything.

The package registers a behavior in the `Tooark.Mediator` pipeline that persists the changes once, at the end of the command:

- handlers only describe the changes on the `DbContext`;
- persistence happens only when the pipeline completes without an exception (see
  [After a command that throws](#after-a-command-that-throws));
- queries do not go through persistence;
- nested commands take part in the same unit of work.

---

## 🔧 Installation

```bash
dotnet add package Tooark.Mediator.EntityFrameworkCore
```

---

## ⚙️ Configuration

```csharp
using Tooark.Mediator.EntityFrameworkCore.Injections;
using Tooark.Mediator.Injections;

builder.Services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));

builder.Services.AddTooarkMediator(typeof(Program).Assembly);
builder.Services.AddTooarkMediatorUnitOfWork<AppDbContext>();
```

With an explicit transaction, for when the handler persists more than once or combines the `DbContext` with another transactional resource:

```csharp
using Tooark.Mediator.EntityFrameworkCore.Enums;

builder.Services.AddTooarkMediatorUnitOfWork<AppDbContext>(EUnitOfWorkStrategy.Transaction);
```

> **Registration order**: the behavior takes the position where `AddTooarkMediatorUnitOfWork` is called, and
> the pipeline behaviors run in registration order. Register validation **before** the unit of work — it
> makes no sense to prepare persistence and then reject the request.

---

## 📦 Components

### Persistence strategies

| Strategy      | Behavior                                                                              |
| ------------- | ------------------------------------------------------------------------------------- |
| `SaveChanges` | Persists at the end of the command, with Entity Framework Core's implicit transaction |
| `Transaction` | Runs the command inside an explicit transaction, persisting before committing         |

`SaveChanges` is the default and covers the common case: a single call to `SaveChangesAsync` is already atomic, since Entity Framework Core wraps the batch in a transaction. The explicit transaction is only needed when there is more than one persistence in the same command, or when the `DbContext` is combined with another transactional resource.

In the `Transaction` strategy, the transaction is opened inside the provider's resiliency strategy. That avoids the error that occurs when opening an explicit transaction with retries configured (`EnableRetryOnFailure`), but it means the operation may run more than once on a transient failure — the handler must be idempotent.

Each time the handler runs again, it starts with an empty `DbContext`, so that it reads from the database the state the
rollback left. A failure to open the connection happens before the handler, and keeps the context as it was. So, when the
handler runs again:

- an entity the application loaded before the command is no longer tracked, and a change it had pending before the command
  is not saved. Do both inside the handler;
- the connection can drop after the database commits. A handler that cannot run twice checks in the database whether the
  command was already saved, for example with an idempotency key.

### Dependency injection

- `TooarkDependencyInjection.AddTooarkMediatorUnitOfWork<TContext>(IServiceCollection, EUnitOfWorkStrategy)`

### Abstraction

- `IUnitOfWork` (`Tooark.Mediator.EntityFrameworkCore.Interfaces`): exposes `SaveChangesAsync` and `ExecuteInTransactionAsync`, with no Entity Framework types, allowing the implementation to be replaced in tests.

### Behavior with nested commands

A command dispatched from within another command takes part in the unit of work already started: only the outermost command persists. Without that control, the inner command would write in the middle of the outer one's operation, and a later failure would leave the database in a partial state.

### After a command that throws

The exception keeps the command from being saved, but it does not undo what the handler already put in the `DbContext`:
the changes stay pending, and the next command that succeeds in the same scope saves them along with its own. When it was
the database that refused the save, the next commands of the scope fail with the same error.

**Discard the scope after the exception.** In a web request with one command, that already happens. Where one scope
serves several commands (a batch with a `try/catch` per item, a queue consumer, a Blazor Server circuit), create one
scope per command:

```csharp
foreach (var item in items)
{
  await using var scope = scopeFactory.CreateAsyncScope();
  var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();

  try
  {
    await mediator.SendAsync(new ImportItem(item), cancellationToken);
  }
  catch (TooarkException exception)
  {
    // The scope goes away with what the command left pending
    logger.LogWarning(exception, "The item was refused");
  }
}
```

### Behavior with notifications

Notifications do not go through the pipeline: their handlers run inside the command handler, therefore **before** persistence. Whatever they write to the `DbContext` is saved together, in the same unit of work.

---

## 📝 Usage Examples

### Handler without persistence

```csharp
using Tooark.Mediator.Abstractions;
using Tooark.Mediator.Handlers;

public sealed record CreateProduct(string Name) : ICommand<Guid>;

public sealed class CreateProductHandler(AppDbContext context) : ICommandHandler<CreateProduct, Guid>
{
  public Task<Guid> HandleAsync(CreateProduct request, CancellationToken cancellationToken = default)
  {
    var product = new Product(request.Name);

    context.Products.Add(product);

    // No SaveChanges: persistence is the pipeline's responsibility
    return Task.FromResult(product.Id);
  }
}
```

### Query, which does not go through persistence

```csharp
public sealed record CountProducts : IQuery<int>;

public sealed class CountProductsHandler(AppDbContext context) : IQueryHandler<CountProducts, int>
{
  public Task<int> HandleAsync(CountProducts request, CancellationToken cancellationToken = default)
  {
    return context.Products.CountAsync(cancellationToken);
  }
}
```

The behavior is constrained to `ICommand<TResponse>`, so the container skips it when dispatching the query — with no runtime type check.

### Full pipeline

```csharp
builder.Services.AddTooarkMediator(typeof(Program).Assembly);
builder.Services.AddTooarkMediatorBehavior(typeof(LoggingBehavior<,>));
builder.Services.AddTooarkMediatorBehavior(typeof(ValidationBehavior<,>));
builder.Services.AddTooarkMediatorUnitOfWork<AppDbContext>();
```

From outermost to innermost: logging, validation, unit of work and, last, the handler.

---

## 📋 Dependencies

| Package                                                                                                                                         | Version  | Usage                                 |
| ----------------------------------------------------------------------------------------------------------------------------------------------- | -------- | ------------------------------------- |
| [`Tooark.Mediator`](https://www.nuget.org/packages/Tooark.Mediator)                                                                             | 4.x      | Behavior pipeline and registration    |
| [`Tooark.Mediator.Abstractions`](https://www.nuget.org/packages/Tooark.Mediator.Abstractions)                                                   | 4.x      | Message contracts (`ICommand`)        |
| [`Tooark.Exceptions`](https://www.nuget.org/packages/Tooark.Exceptions)                                                                         | 4.x      | Configuration errors                  |
| [`Microsoft.EntityFrameworkCore`](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore)                                                 | 8.x/10.x | Context, persistence and transactions |
| [`Microsoft.Extensions.DependencyInjection.Abstractions`](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection.Abstractions) | 8.x/10.x | Container registration                |

The package is part of the `Tooark` aggregator, so whoever installs `Tooark` already gets it.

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
