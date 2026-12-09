# Tooark

Library with every Tooark resource and feature aimed at .NET projects.

📖 **Docs:** [Tooark on the site](https://tooark.com/nuget-tooark/packages/tooark.html) · [All packages](https://tooark.com/nuget-tooark/) · [API reference](https://tooark.com/nuget-tooark/api/index.html)

🌍 **Languages:** 🇺🇸 **English (this file)** · [🇧🇷 Português](https://github.com/Tooark/nuget-tooark/blob/main/Tooark/README.pt-BR.md)

---

## 📑 Contents

- [Installation](#-installation)
- [Configuration](#️-configuration)
- [Available features](#-available-features)
- [Contributing](#-contributing)
- [Help & Security](#-help--security)
- [Support](#-support)
- [License](#-license)

---

## 🔧 Installation

```bash
dotnet add package Tooark
```

The aggregator brings every Tooark package at once. Install the packages individually when you only want
some of them — the surface is the same.

The exception is the storage and secrets providers (`Tooark.Storage.Aws`, `Tooark.Storage.Gcp`,
`Tooark.Secrets.Aws`, `Tooark.Secrets.Gcp` and `Tooark.Secrets.Vault`): the aggregator brings only the
`Tooark.Storage` and `Tooark.Secrets` abstractions, and the application installs the provider it uses.

> ⚠️ **Requires the ASP.NET Core runtime.** The aggregator brings `Tooark.AspNetCore`, `Tooark.Dtos`,
> `Tooark.Observability`, `Tooark.Securities` and `Tooark.Securities.OpenId`, which declare the
> `Microsoft.AspNetCore.App` shared framework: a worker or a console application that installs the aggregator needs
> the ASP.NET Core runtime on the machine or in the image (`mcr.microsoft.com/dotnet/aspnet`, not
> `mcr.microsoft.com/dotnet/runtime`). To run on the base runtime, install only the packages you use.

The cache packages (`Tooark.Caching`, `Tooark.Caching.Distributed` and `Tooark.Mediator.Caching`) are not in the
aggregator either: they bring a third-party cache engine (FusionCache) and, in the distributed level, the Redis
client, which an application without a cache does not need. Install the ones you use.

The media packages (`Tooark.Media.Image` and `Tooark.Media.Video`) are not in the aggregator either: the image package
brings Magick.NET with the native ImageMagick binaries, from 20 to 40 MB per platform, and the video package calls the
FFmpeg the application installs. An application that does not process uploads needs neither.

---

## ⚙️ Configuration

The translations ship with the assembly, so there is nothing to configure for them to work.

Add the following line to your `Program.cs`:

```csharp
// Importing the required namespaces
using Tooark.Injections;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();

IConfiguration configuration = new ConfigurationBuilder()
  .Build();

// In your service configuration
services.AddTooarkService(configuration);
```

That single call registers the message localizer (`Tooark.Extensions`, which also serves `Tooark.Dtos` and
`Tooark.ValueObjects`), `Tooark.Mediator`, `Tooark.Sanitizers` and the password hashing of `Tooark.Securities`, which
have safe defaults without configuration (the `PasswordHash` section is read when it exists). The rest depends on the
configuration:

- with the `Jwt` or `Cryptography` section, it registers the rest of `Tooark.Securities`: the JWT token service and
  the cryptography service (each one when its own section exists) and, when the `DataProtection` section exists,
  Data Protection;
- with the `Observability` section, it registers `Tooark.Observability`.

The JWT and cryptography keys are checked when the application starts, with the final options. `AddTooarkService`
takes no action: to set a key in code, such as one read from a secret store, use a separate `PostConfigure`. The
section still has to exist for the service to be registered (see
[where the keys come from](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Securities/README.md#where-the-keys-come-from)):

```csharp
using Tooark.Securities.Options;

// appsettings.json: "Jwt": { "Algorithm": "HS256", "Issuer": "my-api" }, "Cryptography": { "Algorithm": "GCM" }
services.AddTooarkService(configuration);
services.PostConfigure<JwtOptions>(jwt => jwt.Secret = secretStore.Get("jwt-secret"));
services.PostConfigure<CryptographyOptions>(crypto => crypto.SecretBase64 = secretStore.Get("aes-key"));
```

A mistyped key in one of those sections stops the application from starting: that is
[strict configuration](https://github.com/Tooark/nuget-tooark/blob/main/README.md#️-strict-configuration),
on by default (`"Tooark": { "StrictConfiguration": false }` turns it off).

What depends on your application stays out and is registered on its own: the unit of work, entity auditing on
Entity Framework Core, the ASP.NET Core responses, the tenant resolution, JWT Bearer authentication, OpenID Connect
SSO, the HTTP client, storage and secrets. The sections below show each one.

| Library                               | Registered by the application with                                                                                                            |
| ------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------- |
| `Tooark.Mediator.EntityFrameworkCore` | `AddTooarkMediatorUnitOfWork<TContext>()`                                                                                                     |
| `Tooark.Entities.EntityFrameworkCore` | `AddTooarkEntityFrameworkCore<TUser>()` and `AddTooarkInterceptors(provider)` on the context                                                  |
| `Tooark.AspNetCore`                   | `AddTooarkModelStateEnvelope()`, `AddTooarkProblemDetails()`, `AddTooarkValidationAttributes()`, `AddTooarkTenant()` with `UseTooarkTenant()` |
| `Tooark.Securities`                   | `AddTooarkJwtBearer(configuration)`; `AddTooarkDataProtection(configuration)` when there is no `Jwt` or `Cryptography` section                |
| `Tooark.Securities.OpenId`            | `AddTooarkOpenIdSso`, `AddTooarkOpenIdBearer`, `AddTooarkEntraSso`, `AddTooarkEntraBearer`, `AddTooarkGoogleSso`, `AddTooarkGoogleBearer`     |
| `Tooark.Http`                         | `AddTooarkHttpClient(configuration)`, `AddTooarkNamedHttpClient(...)`                                                                         |
| Storage and secrets providers         | The registration of the provider package, installed apart (`AddTooarkStorageAws`, `AddTooarkSecretsAws`, …)                                   |

### Where the mediator handlers are looked up

Without an argument, in the **assembly that called `AddTooarkService`**. In a single-project application
that is what you want, and there is nothing to do.

In a layered application the handlers usually live in another project. Pass the assemblies:

```csharp
services.AddTooarkService(configuration, typeof(MyHandler).Assembly);
```

Calling `AddTooarkMediator` afterwards also works, to add assemblies or configure the options — the
handler registration does not duplicate:

```csharp
using Tooark.Mediator.Injections;

services.AddTooarkService(configuration);
services.AddTooarkMediator(typeof(MyHandler).Assembly);
```

> **Careful when calling `AddTooarkService` from inside a library of yours.** The assembly looked up is the
> caller's, so it would be your library's, not the application's. Pass the right assembly along.

### Unit of work

Stays out of `AddTooarkService`, because it depends on the type of your Entity Framework context:

```csharp
using Tooark.Mediator.EntityFrameworkCore.Injections;

services.AddTooarkMediatorUnitOfWork<MyDbContext>();
```

### Entity auditing and soft delete

They also stay out of `AddTooarkService`, because they depend on your context and on who the current user is in
your application. The interceptor stamps the audit fields and turns `Remove()` into a soft delete:

```csharp
using Tooark.Entities.EntityFrameworkCore.Extensions;
using Tooark.Entities.EntityFrameworkCore.Injections;

services.AddTooarkEntityFrameworkCore<MyCurrentUser>(); // MyCurrentUser implements ICurrentUser
services.AddDbContext<MyDbContext>((provider, options) => options
  .UseNpgsql(connectionString)
  .AddTooarkInterceptors(provider));
```

In `OnModelCreating`, call `modelBuilder.ApplyTooarkConventions()` last. The details are in
[Tooark.Entities.EntityFrameworkCore](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Entities.EntityFrameworkCore/README.md).

### ASP.NET Core responses

They also stay out of `AddTooarkService`, because they change the body of your API's HTTP responses. Register
what the application uses:

```csharp
using Tooark.AspNetCore.Injections;

services.AddTooarkModelStateEnvelope(); // [ApiController] validation failures in the Tooark envelope
services.AddTooarkProblemDetails();     // Tooark exceptions as application/problem+json (RFC 9457)

app.UseExceptionHandler();              // required by AddTooarkProblemDetails
```

The [tenant resolution](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.AspNetCore/README.md#tenant-resolution)
stays out as well, because the claim that carries the tenant depends on your identity provider: register it with
`services.AddTooarkTenant()` and `app.UseTooarkTenant()`, after `UseAuthentication`.

The details are in
[Tooark.AspNetCore](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.AspNetCore/README.md).

### JWT Bearer authentication

`AddTooarkService` registers the service that issues and validates tokens, but not the authentication scheme.
An application that protects endpoints with `[Authorize]` registers the `Bearer` scheme, which reads the same
`Jwt` section:

```csharp
using Tooark.Securities.Injections;

services.AddTooarkJwtBearer(configuration);

app.UseAuthentication();
app.UseAuthorization();
```

### OpenID Connect SSO

Also stays out of `AddTooarkService`: the same provider can back an interactive login (`OpenIdConnect`
handler) or an API (`JwtBearer` handler), and that choice is yours. Register it explicitly:

```csharp
using Tooark.Securities.OpenId.Injections;

services.AddTooarkEntraSso(configuration);   // reads OpenId:Entra
services.AddTooarkGoogleSso(configuration);  // reads OpenId:Google
```

### HTTP client

It also stays out of `AddTooarkService`: not every application calls other services, and the registration
creates a client with resilience. Register it when the application needs it:

```csharp
using Tooark.Http.Injections;

services.AddTooarkHttpClient(configuration); // reads HttpClient
```

The details, including the outbound guard against SSRF, are in
[Tooark.Http](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Http/README.md).

### Storage

Also stays out of `AddTooarkService`, and the provider does not come with the aggregator: install the package
of the cloud you use and register it:

```csharp
using Tooark.Storage.Aws.Injections;

services.AddTooarkStorageAws(configuration); // reads Storage
```

### Secrets

The store is a configuration source, added before the configuration reaches `AddTooarkService`, and the
provider does not come with the aggregator:

```csharp
using Tooark.Secrets.Aws.Injections;

IConfiguration configuration = new ConfigurationBuilder()
  .AddJsonFile("appsettings.json")
  .AddTooarkSecretsAws() // reads Secrets from appsettings.json
  .Build();

services.AddTooarkService(configuration);
```

---

## ✨ Available features

### [Tooark.Attributes](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Attributes/README.md)

Description: This package provides custom attributes for use in .NET projects.

### [Tooark.AspNetCore](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.AspNetCore/README.md)

Description: This package gathers the features that depend on ASP.NET Core: reading `ModelState` errors, the validation failure envelope, Problem Details (RFC 9457) responses for the Tooark exceptions, the `IFormFile` extensions and the tenant of each request.

### [Tooark.Dtos](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Dtos/README.md)

Description: This package contains data transfer objects (DTOs) that ease the communication between application layers.

### [Tooark.Entities](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Entities/README.md)

Description: This package defines the domain entities used by the application.

### [Tooark.Entities.EntityFrameworkCore](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Entities.EntityFrameworkCore/README.md)

Description: This package plugs the entities into Entity Framework Core: it stamps the audit fields, turns `Remove()` into a soft delete and applies the soft delete filter, the concurrency token and the tenant isolation.

### [Tooark.Enums](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Enums/README.md)

Description: This package contains the enum definitions used across the application.

### [Tooark.Exceptions](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Exceptions/README.md)

Description: This package provides custom exceptions for use in .NET projects.

### [Tooark.Extensions](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Extensions/README.md)

Description: This package provides extension methods for common .NET types and classes.

### [Tooark.Http](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Http/README.md)

Description: This package makes the outbound HTTP calls: a thin JSON service over `IHttpClientFactory`, with resilience, errors in the Tooark standard and an outbound guard against SSRF.

### [Tooark.Notifications](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Notifications/README.md)

Description: This package offers features to manage notifications and messages in the application.

### [Tooark.Mediator.Abstractions](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Mediator.Abstractions/README.md)

Description: This package provides the base contracts of the Mediator pattern for use in .NET projects.

### [Tooark.Mediator](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Mediator/README.md)

Description: This package offers a concrete implementation of the Mediator pattern, easing the communication between application components.

### [Tooark.Mediator.EntityFrameworkCore](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Mediator.EntityFrameworkCore/README.md)

Description: This package moves Entity Framework Core persistence into the Mediator pipeline, keeping handlers free of SaveChanges.

### [Tooark.Observability](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Observability/README.md)

Description: This package integrates OpenTelemetry (traces, metrics and logs) through configuration, with the service identity resolved and the instrumentation ready for injection.

### [Tooark.Sanitizers](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Sanitizers/README.md)

Description: This package sanitizes HTML with an allowlist, URLs with a scheme allowlist and the `@tooark/wysiwyg` editor content, with the same rules the component applies in the browser.

### [Tooark.Secrets](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Secrets/README.md)

Description: This package loads secrets and parameters from vaults (AWS, Google Cloud, Vault and OpenBao) into the configuration and reads secrets at runtime. The providers, `Tooark.Secrets.Aws`, `Tooark.Secrets.Gcp` and `Tooark.Secrets.Vault`, are installed separately.

### [Tooark.Securities](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Securities/README.md)

Description: This package offers JWT (issuing, validation and Bearer authentication), AES cryptography with key rotation, password hashing, secure tokens, TOTP with recovery codes and the Data Protection configuration.

### [Tooark.Securities.OpenId](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Securities.OpenId/README.md)

Description: This package configures the native ASP.NET Core OpenID Connect handlers, with SSO presets for Microsoft Entra ID and Google.

### [Tooark.Storage](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage/README.md)

Description: This package defines the cloud object storage contracts (upload, download, delete, metadata, signed URLs and direct upload from the browser). The providers, `Tooark.Storage.Aws` and `Tooark.Storage.Gcp`, are installed separately.

### [Tooark.Utils](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Utils/README.md)

Description: This package contains utilities and helper functions for assorted operations.

### [Tooark.Validations](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Validations/README.md)

Description: This package provides validation features for data and entities.

### [Tooark.ValueObjects](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.ValueObjects/README.md)

Description: This package defines the value objects used by the application.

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
