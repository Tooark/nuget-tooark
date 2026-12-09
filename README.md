# Tooark

<p align="center">
  <img src="https://raw.githubusercontent.com/Tooark/nuget-tooark/main/Media/tooark.png" alt="Tooark" width="220">
</p>

[![NuGet](https://img.shields.io/nuget/v/Tooark.svg?label=NuGet)](https://www.nuget.org/packages/Tooark)
[![Downloads](https://img.shields.io/nuget/dt/Tooark.svg)](https://www.nuget.org/packages/Tooark)
[![Build and deploy](https://github.com/Tooark/nuget-tooark/actions/workflows/tooark.yml/badge.svg)](https://github.com/Tooark/nuget-tooark/actions/workflows/tooark.yml)
[![License: BSD-3-Clause](https://img.shields.io/badge/license-BSD--3--Clause-blue.svg)](https://github.com/Tooark/nuget-tooark/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-10.0-512BD4)](https://github.com/Tooark/nuget-tooark/blob/main/global.json)

Modular building blocks for .NET applications: validations, value objects, notifications, security,
observability, mediator and more — each one a package, all released together.

📖 **Docs:** [tooark.com/nuget-tooark](https://tooark.com/nuget-tooark/) · [API reference](https://tooark.com/nuget-tooark/api/index.html) · [Release notes](https://github.com/Tooark/nuget-tooark/tree/main/Notes)

🌍 **Languages:** ![USA Flag](https://flagcdn.com/w20/us.png) **English (this file)** · [![Brazil Flag](https://flagcdn.com/w20/br.png) Português](https://github.com/Tooark/nuget-tooark/blob/main/README.pt-BR.md)

---

## 📑 Table of contents

- [About](#-about)
- [Installation](#-installation)
- [Strict configuration](#️-strict-configuration)
- [Packages](#-packages)
- [Documentation](#-documentation)
- [Local development](#-local-development)
- [Contributing](#-contributing)
- [Help & Security](#-help--security)
- [Support](#-support)
- [License](#-license)

---

## 📖 About

Tooark is a library for .NET projects, offering a collection of modular packages that make it easier to build
robust and scalable applications. Each package targets a specific need — validations, notifications, value
objects, JWT and cryptography, OpenID Connect SSO, OpenTelemetry observability, a mediator pipeline, HTML and
URL sanitization, outbound HTTP with an SSRF guard, tenant isolation, cloud object storage with direct upload from
the browser, secrets from vaults, an application cache, image and video variants — and can be installed on its
own or through the `Tooark` aggregator, which references all of them except the storage and secrets providers, the
cache packages and the media packages.

All packages target **.NET 10.0**, share a single version number and are published together to the
[Tooark profile on NuGet](https://www.nuget.org/profiles/Tooark).

> **.NET 8:** v5 dropped the `net8.0` target, because .NET 8 reached end of support by Microsoft in November 2026.
> Applications still on .NET 8 stay on the 4.x line, which targets both.

---

## 🔧 Installation

The `Tooark` aggregator brings every package except the storage and secrets providers, the cache packages and the
media packages:

```bash
dotnet add package Tooark
```

Those providers are installed apart, only the one for the cloud you use:

```bash
dotnet add package Tooark.Storage.Aws   # or Tooark.Storage.Gcp
dotnet add package Tooark.Secrets.Aws   # or Tooark.Secrets.Gcp, Tooark.Secrets.Vault
```

The cache packages (`Tooark.Caching`, `Tooark.Caching.Distributed` and `Tooark.Mediator.Caching`) are installed
apart too, like those providers: they bring a third-party cache engine (FusionCache) and, in the distributed level,
the Redis client, which an application without a cache does not need.

The media packages (`Tooark.Media.Image` and `Tooark.Media.Video`) are installed apart as well: the image package
brings Magick.NET with the native ImageMagick binaries (about 20 to 40 MB per platform), and the video package calls
the FFmpeg the application installs. An application that does not process uploads needs neither.

Or install only what you need — every package can be installed individually (see the table below). The source
code of each package lives in its own folder of this repository, together with its README.

Installing through the aggregator does not register everything: `AddTooarkService` leaves out what depends on
your application — the unit of work, entity auditing, the ASP.NET Core responses, the tenant resolution, JWT Bearer
authentication, OpenID Connect SSO, the HTTP client, storage and secrets — which are set up on their own. See the
[aggregator's configuration](https://github.com/Tooark/nuget-tooark/blob/main/Tooark/README.md#️-configuration).

---

## ⚙️ Strict configuration

On its own, .NET silently ignores a mistyped key in a configuration section: the option keeps its default value
and nothing warns you.

```json
"Observability": {
  "Tracing": { "SampligRatio": 0.1 }
}
```

In the example, `SampligRatio` is misspelled, and sampling would stay at `1.0`. That is why every section read
by a Tooark package fails at startup when it has a key the package does not know: the application does not
start, with `Options.Configuration.UnknownKey;Observability;SampligRatio` (`InternalServerErrorException`),
which names the section and the key.

The check is on by default (on the 4.x line it was opt-in). To turn it off:

```json
"Tooark": { "StrictConfiguration": false }
```

- **Sections checked:** `Cache`, `Cache:Distributed`, `Cryptography`, `DataProtection`, `HttpClient`,
  `HttpClients:{name}`, `Jwt`, `Media:Image`, `Media:Video`, `Observability`, `OpenId:{provider}`, `PasswordHash`,
  `ProblemDetails` (when read by the `AddTooarkProblemDetails` overload with `IConfiguration`), `Sanitizers`,
  `Secrets` and `Storage`.
- **Only what the registered packages read.** The check runs at registration (`AddTooark...`): a package the
  application does not register checks nothing, and the application's other sections (`Logging`, your own) are
  left alone.
- **Missing keys stay optional.** The option only refuses what is extra, never what is absent.
- **Every configuration source counts.** An environment variable such as `Jwt__Anything`, or a secret loaded
  from a store into the section, is also a key of the section and is refused.
- **Two providers of the same family:** `Tooark.Storage.Aws` and `Tooark.Storage.Gcp` read the `Storage` section,
  and the `Tooark.Secrets` providers read the `Secrets` section, each with its own keys. With two of them
  registered in the same application, one refuses the other's keys: turn the option off in that case.
- **Invalid value:** anything other than `true` or `false` fails at startup
  (`Options.Configuration.StrictInvalid`), instead of being ignored.
- **Reload after the start:** the options of the packages keep the value checked at start until the application
  restarts. An unknown key that arrives through a configuration reload (an `appsettings.json` with
  `reloadOnChange`) does not bring down the running application: it fails on the next start. The exception is
  `TooarkProblemDetailsOptions` in `Tooark.AspNetCore`, which follows the reload with the same check: an unknown
  key discards the new value, with a warning in the log, and the previous one stays in use.
- **Without a host:** an unknown key fails at registration, with or without a host. The checks of the application
  start (missing or invalid values, and options decided at registration that changed after it) run, in a console
  application that builds the `ServiceProvider` itself, on the first use of each service. To get the failure right
  after building the container, as the host does, call `provider.GetService<IStartupValidator>()?.Validate()`.

> ⚠️ **Changed in v5:** on the 4.x line the option was off. It has existed since v4.9.0: turn it on in staging
> on 4.x to find the wrong keys before the upgrade.

---

## 📦 Packages

| Package                               | Version                                                                                                                                            | Downloads                                                                                                                                           | Individual Install                                       |
| ------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------- |
| `Tooark`                              | [![NuGet](https://img.shields.io/nuget/v/Tooark.svg)](https://nuget.org/packages/Tooark)                                                           | [![Nuget](https://img.shields.io/nuget/dt/Tooark.svg)](https://nuget.org/packages/Tooark)                                                           | `dotnet add package Tooark`                              |
| `Tooark.AspNetCore`                   | [![NuGet](https://img.shields.io/nuget/v/Tooark.AspNetCore.svg)](https://nuget.org/packages/Tooark.AspNetCore)                                     | [![Nuget](https://img.shields.io/nuget/dt/Tooark.AspNetCore.svg)](https://nuget.org/packages/Tooark.AspNetCore)                                     | `dotnet add package Tooark.AspNetCore`                   |
| `Tooark.Attributes`                   | [![NuGet](https://img.shields.io/nuget/v/Tooark.Attributes.svg)](https://nuget.org/packages/Tooark.Attributes)                                     | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Attributes.svg)](https://nuget.org/packages/Tooark.Attributes)                                     | `dotnet add package Tooark.Attributes`                   |
| `Tooark.Caching`                      | [![NuGet](https://img.shields.io/nuget/v/Tooark.Caching.svg)](https://nuget.org/packages/Tooark.Caching)                                           | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Caching.svg)](https://nuget.org/packages/Tooark.Caching)                                           | `dotnet add package Tooark.Caching`                      |
| `Tooark.Caching.Distributed`          | [![NuGet](https://img.shields.io/nuget/v/Tooark.Caching.Distributed.svg)](https://nuget.org/packages/Tooark.Caching.Distributed)                   | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Caching.Distributed.svg)](https://nuget.org/packages/Tooark.Caching.Distributed)                   | `dotnet add package Tooark.Caching.Distributed`          |
| `Tooark.Dtos`                         | [![NuGet](https://img.shields.io/nuget/v/Tooark.Dtos.svg)](https://nuget.org/packages/Tooark.Dtos)                                                 | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Dtos.svg)](https://nuget.org/packages/Tooark.Dtos)                                                 | `dotnet add package Tooark.Dtos`                         |
| `Tooark.Entities`                     | [![NuGet](https://img.shields.io/nuget/v/Tooark.Entities.svg)](https://nuget.org/packages/Tooark.Entities)                                         | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Entities.svg)](https://nuget.org/packages/Tooark.Entities)                                         | `dotnet add package Tooark.Entities`                     |
| `Tooark.Entities.EntityFrameworkCore` | [![NuGet](https://img.shields.io/nuget/v/Tooark.Entities.EntityFrameworkCore.svg)](https://nuget.org/packages/Tooark.Entities.EntityFrameworkCore) | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Entities.EntityFrameworkCore.svg)](https://nuget.org/packages/Tooark.Entities.EntityFrameworkCore) | `dotnet add package Tooark.Entities.EntityFrameworkCore` |
| `Tooark.Enums`                        | [![NuGet](https://img.shields.io/nuget/v/Tooark.Enums.svg)](https://nuget.org/packages/Tooark.Enums)                                               | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Enums.svg)](https://nuget.org/packages/Tooark.Enums)                                               | `dotnet add package Tooark.Enums`                        |
| `Tooark.Exceptions`                   | [![NuGet](https://img.shields.io/nuget/v/Tooark.Exceptions.svg)](https://nuget.org/packages/Tooark.Exceptions)                                     | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Exceptions.svg)](https://nuget.org/packages/Tooark.Exceptions)                                     | `dotnet add package Tooark.Exceptions`                   |
| `Tooark.Extensions`                   | [![NuGet](https://img.shields.io/nuget/v/Tooark.Extensions.svg)](https://nuget.org/packages/Tooark.Extensions)                                     | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Extensions.svg)](https://nuget.org/packages/Tooark.Extensions)                                     | `dotnet add package Tooark.Extensions`                   |
| `Tooark.Http`                         | [![NuGet](https://img.shields.io/nuget/v/Tooark.Http.svg)](https://nuget.org/packages/Tooark.Http)                                                 | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Http.svg)](https://nuget.org/packages/Tooark.Http)                                                 | `dotnet add package Tooark.Http`                         |
| `Tooark.Media.Image`                  | [![NuGet](https://img.shields.io/nuget/v/Tooark.Media.Image.svg)](https://nuget.org/packages/Tooark.Media.Image)                                   | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Media.Image.svg)](https://nuget.org/packages/Tooark.Media.Image)                                   | `dotnet add package Tooark.Media.Image`                  |
| `Tooark.Media.Video`                  | [![NuGet](https://img.shields.io/nuget/v/Tooark.Media.Video.svg)](https://nuget.org/packages/Tooark.Media.Video)                                   | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Media.Video.svg)](https://nuget.org/packages/Tooark.Media.Video)                                   | `dotnet add package Tooark.Media.Video`                  |
| `Tooark.Mediator`                     | [![NuGet](https://img.shields.io/nuget/v/Tooark.Mediator.svg)](https://nuget.org/packages/Tooark.Mediator)                                         | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Mediator.svg)](https://nuget.org/packages/Tooark.Mediator)                                         | `dotnet add package Tooark.Mediator`                     |
| `Tooark.Mediator.Abstractions`        | [![NuGet](https://img.shields.io/nuget/v/Tooark.Mediator.Abstractions.svg)](https://nuget.org/packages/Tooark.Mediator.Abstractions)               | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Mediator.Abstractions.svg)](https://nuget.org/packages/Tooark.Mediator.Abstractions)               | `dotnet add package Tooark.Mediator.Abstractions`        |
| `Tooark.Mediator.Caching`             | [![NuGet](https://img.shields.io/nuget/v/Tooark.Mediator.Caching.svg)](https://nuget.org/packages/Tooark.Mediator.Caching)                         | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Mediator.Caching.svg)](https://nuget.org/packages/Tooark.Mediator.Caching)                         | `dotnet add package Tooark.Mediator.Caching`             |
| `Tooark.Mediator.EntityFrameworkCore` | [![NuGet](https://img.shields.io/nuget/v/Tooark.Mediator.EntityFrameworkCore.svg)](https://nuget.org/packages/Tooark.Mediator.EntityFrameworkCore) | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Mediator.EntityFrameworkCore.svg)](https://nuget.org/packages/Tooark.Mediator.EntityFrameworkCore) | `dotnet add package Tooark.Mediator.EntityFrameworkCore` |
| `Tooark.Notifications`                | [![NuGet](https://img.shields.io/nuget/v/Tooark.Notifications.svg)](https://nuget.org/packages/Tooark.Notifications)                               | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Notifications.svg)](https://nuget.org/packages/Tooark.Notifications)                               | `dotnet add package Tooark.Notifications`                |
| `Tooark.Observability`                | [![NuGet](https://img.shields.io/nuget/v/Tooark.Observability.svg)](https://nuget.org/packages/Tooark.Observability)                               | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Observability.svg)](https://nuget.org/packages/Tooark.Observability)                               | `dotnet add package Tooark.Observability`                |
| `Tooark.Sanitizers`                   | [![NuGet](https://img.shields.io/nuget/v/Tooark.Sanitizers.svg)](https://nuget.org/packages/Tooark.Sanitizers)                                     | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Sanitizers.svg)](https://nuget.org/packages/Tooark.Sanitizers)                                     | `dotnet add package Tooark.Sanitizers`                   |
| `Tooark.Secrets`                      | [![NuGet](https://img.shields.io/nuget/v/Tooark.Secrets.svg)](https://nuget.org/packages/Tooark.Secrets)                                           | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Secrets.svg)](https://nuget.org/packages/Tooark.Secrets)                                           | `dotnet add package Tooark.Secrets`                      |
| `Tooark.Secrets.Aws`                  | [![NuGet](https://img.shields.io/nuget/v/Tooark.Secrets.Aws.svg)](https://nuget.org/packages/Tooark.Secrets.Aws)                                   | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Secrets.Aws.svg)](https://nuget.org/packages/Tooark.Secrets.Aws)                                   | `dotnet add package Tooark.Secrets.Aws`                  |
| `Tooark.Secrets.Gcp`                  | [![NuGet](https://img.shields.io/nuget/v/Tooark.Secrets.Gcp.svg)](https://nuget.org/packages/Tooark.Secrets.Gcp)                                   | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Secrets.Gcp.svg)](https://nuget.org/packages/Tooark.Secrets.Gcp)                                   | `dotnet add package Tooark.Secrets.Gcp`                  |
| `Tooark.Secrets.Vault`                | [![NuGet](https://img.shields.io/nuget/v/Tooark.Secrets.Vault.svg)](https://nuget.org/packages/Tooark.Secrets.Vault)                               | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Secrets.Vault.svg)](https://nuget.org/packages/Tooark.Secrets.Vault)                               | `dotnet add package Tooark.Secrets.Vault`                |
| `Tooark.Securities`                   | [![NuGet](https://img.shields.io/nuget/v/Tooark.Securities.svg)](https://nuget.org/packages/Tooark.Securities)                                     | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Securities.svg)](https://nuget.org/packages/Tooark.Securities)                                     | `dotnet add package Tooark.Securities`                   |
| `Tooark.Securities.OpenId`            | [![NuGet](https://img.shields.io/nuget/v/Tooark.Securities.OpenId.svg)](https://nuget.org/packages/Tooark.Securities.OpenId)                       | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Securities.OpenId.svg)](https://nuget.org/packages/Tooark.Securities.OpenId)                       | `dotnet add package Tooark.Securities.OpenId`            |
| `Tooark.Storage`                      | [![NuGet](https://img.shields.io/nuget/v/Tooark.Storage.svg)](https://nuget.org/packages/Tooark.Storage)                                           | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Storage.svg)](https://nuget.org/packages/Tooark.Storage)                                           | `dotnet add package Tooark.Storage`                      |
| `Tooark.Storage.Aws`                  | [![NuGet](https://img.shields.io/nuget/v/Tooark.Storage.Aws.svg)](https://nuget.org/packages/Tooark.Storage.Aws)                                   | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Storage.Aws.svg)](https://nuget.org/packages/Tooark.Storage.Aws)                                   | `dotnet add package Tooark.Storage.Aws`                  |
| `Tooark.Storage.Gcp`                  | [![NuGet](https://img.shields.io/nuget/v/Tooark.Storage.Gcp.svg)](https://nuget.org/packages/Tooark.Storage.Gcp)                                   | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Storage.Gcp.svg)](https://nuget.org/packages/Tooark.Storage.Gcp)                                   | `dotnet add package Tooark.Storage.Gcp`                  |
| `Tooark.Utils`                        | [![NuGet](https://img.shields.io/nuget/v/Tooark.Utils.svg)](https://nuget.org/packages/Tooark.Utils)                                               | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Utils.svg)](https://nuget.org/packages/Tooark.Utils)                                               | `dotnet add package Tooark.Utils`                        |
| `Tooark.Validations`                  | [![NuGet](https://img.shields.io/nuget/v/Tooark.Validations.svg)](https://nuget.org/packages/Tooark.Validations)                                   | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Validations.svg)](https://nuget.org/packages/Tooark.Validations)                                   | `dotnet add package Tooark.Validations`                  |
| `Tooark.ValueObjects`                 | [![NuGet](https://img.shields.io/nuget/v/Tooark.ValueObjects.svg)](https://nuget.org/packages/Tooark.ValueObjects)                                 | [![Nuget](https://img.shields.io/nuget/dt/Tooark.ValueObjects.svg)](https://nuget.org/packages/Tooark.ValueObjects)                                 | `dotnet add package Tooark.ValueObjects`                 |

---

## 📚 Documentation

- **Site** — [tooark.com/nuget-tooark](https://tooark.com/nuget-tooark/) brings every package guide together, with
  search and the API reference, in English and
  [Portuguese](https://tooark.com/nuget-tooark/pt-BR/). It is generated from the READMEs below.
- **Per package** — every package folder has a `README.md` in English (the same file shown on the NuGet page)
  and a `README.pt-BR.md` in Portuguese, e.g.
  [`Tooark.Securities`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Securities/README.md),
  [`Tooark.Securities.OpenId`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Securities.OpenId/README.md),
  [`Tooark.Observability`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Observability/README.md).
- **Release notes** — one file per version in
  [`Notes/`](https://github.com/Tooark/nuget-tooark/tree/main/Notes); the latest is the body of the
  [GitHub Release](https://github.com/Tooark/nuget-tooark/releases).
- **Tests** — [`Tooark.Tests/README.md`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Tests/README.md)
  describes how the suite is organized and the test conventions.

---

## 💻 Local development

### Prerequisites

- **.NET SDK 10.0.100 or later 10.x** — the version is pinned in
  [`global.json`](https://github.com/Tooark/nuget-tooark/blob/main/global.json) with `rollForward: latestMinor`.
  The solution builds and tests `net10.0` only (`dotnet --list-runtimes` shows what you have).
- **Git**.
- Optional: Docker, to run the same security scanner as the release pipeline locally (see
  [Tooark/base-images](https://github.com/Tooark/base-images) → `samples/security-scanner-local.sh`).

### Clone and restore

```bash
git clone https://github.com/Tooark/nuget-tooark.git
cd nuget-tooark
dotnet restore
```

Package versions are managed centrally in
[`Directory.Packages.props`](https://github.com/Tooark/nuget-tooark/blob/main/Directory.Packages.props);
the shared version number and build settings live in
[`Directory.Build.props`](https://github.com/Tooark/nuget-tooark/blob/main/Directory.Build.props).

### Build

Warnings are treated as errors, so build in `Release` before opening a pull request — it is what CI runs:

```bash
# Whole solution
dotnet build --configuration Release

# A single package
dotnet build Tooark.Securities/Tooark.Securities.csproj --configuration Release

# Pack a package locally (output in <package>/bin/Release/*.nupkg and *.snupkg with the symbols);
# the pack also validates the public API against the last published version
dotnet pack Tooark.Securities/Tooark.Securities.csproj --configuration Release
```

### Tests

A single project, [`Tooark.Tests`](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.Tests), covers
every package, with one folder per package.

The suite runs on the [Microsoft.Testing.Platform](https://learn.microsoft.com/dotnet/core/testing/microsoft-testing-platform-intro),
the native runner of xunit.v3 4.x; `dotnet test` enters that mode through the `test.runner` setting in
`global.json`. The project is passed with `--project`, and the arguments for the test runner (filters, reports,
coverage) come after `--`:

```bash
# Everything
dotnet test --project Tooark.Tests/Tooark.Tests.csproj

# One package (namespace)
dotnet test --project Tooark.Tests/Tooark.Tests.csproj -- --filter-namespace Tooark.Tests.ValueObjects

# One class, one test (the wildcard stands for the namespace prefix)
dotnet test --project Tooark.Tests/Tooark.Tests.csproj -- --filter-class "*CpfTests"
dotnet test --project Tooark.Tests/Tooark.Tests.csproj -- --filter-method "*Equals_ShouldBeFalse_WhenTypesDiffer"
```

### Test coverage

Coverage is collected by [coverlet](https://github.com/coverlet-coverage/coverlet) through its
Microsoft.Testing.Platform extension (`coverlet.MTP`), already referenced by the test project. Add `--coverlet`
to the run; the Cobertura file lands in `TestResults/` under the current directory (or wherever
`--results-directory` points), and its name may carry a timestamp (`coverage.cobertura.<timestamp>.xml`),
because a run never overwrites an existing report:

```bash
dotnet test --project Tooark.Tests/Tooark.Tests.csproj -- \
  --coverlet --coverlet-output-format cobertura
```

**Summary and HTML report** — coverlet.MTP prints no summary in the console; render the file with
[ReportGenerator](https://github.com/danielpalme/ReportGenerator) instead. The `reportgenerator` command comes
from the global tool (`dotnet tool install -g dotnet-reportgenerator-globaltool`):

```bash
reportgenerator \
  -reports:"TestResults/coverage.cobertura*.xml" \
  -targetdir:TestResults/coveragereport \
  -reporttypes:"Html;TextSummary"
```

`TestResults/coveragereport/Summary.txt` has the totals per assembly; `index.html` gives every type a page
with the source marked as covered, uncovered or partially covered branch. Running the suite twice into the
same directory leaves two files, and ReportGenerator merges them. The `TestResults/` folder is
git-ignored. CI collects the same coverage on every pull request and publishes the report as an artifact,
with a summary on the job page.

**Goal:** 100% of lines, branches and methods on the packages already reviewed; where that was not possible,
the reason is recorded in the release notes under `Notes/`.

### Before opening a pull request

[`CONTRIBUTING.md`](https://github.com/Tooark/nuget-tooark/blob/main/CONTRIBUTING.md) has the full
checklist — in short: `dotnet format` clean, `Release` build with no warnings, tests green, new behavior
covered by tests, new message keys translated in the three resource files of
`Tooark.Extensions`, package READMEs (English and Portuguese) and release notes updated.

---

## 🤝 Contributing

Contributions are welcome! Start with
[CONTRIBUTING.md](https://github.com/Tooark/nuget-tooark/blob/main/CONTRIBUTING.md) — it covers the repository
layout, the development workflow, the coding and commit conventions, the DCO sign-off and the release process.

Quick notes:

- Read the package's README before opening a PR — each one documents its options, behavior and error codes
- Follow the code style in [`.editorconfig`](https://github.com/Tooark/nuget-tooark/blob/main/.editorconfig):
  `dotnet format --verify-no-changes` must pass
- Run the `Release` build and the tests locally before submitting changes
- Sign off every commit (`git commit -s`) — a CI check enforces it

By participating you agree to the
[Code of Conduct](https://github.com/Tooark/nuget-tooark/blob/main/CODE_OF_CONDUCT.md) (Contributor Covenant 2.1).

---

## 🆘 Help & Security

- ❓ **Questions, bugs, feature ideas** — see
  [SUPPORT.md](https://github.com/Tooark/nuget-tooark/blob/main/SUPPORT.md) for the right channel and the
  response targets
- 🔒 **Security vulnerabilities** — do **not** open a public issue; follow
  [SECURITY.md](https://github.com/Tooark/nuget-tooark/blob/main/SECURITY.md)

Shortcuts to each channel:

| I want to…                          | Go to                                                                                                                                                                                                     |
| ----------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Report a **bug**                    | [Open a bug report](https://github.com/Tooark/nuget-tooark/issues/new?template=bug_report.yml) — package, version, target framework, minimal reproduction                                                 |
| Suggest a **feature**               | [Open a feature request](https://github.com/Tooark/nuget-tooark/issues/new?template=feature_request.yml) — the problem first, then the solution                                                           |
| Ask a **question**                  | [Start a discussion in Q&A](https://github.com/Tooark/nuget-tooark/discussions/new?category=q-a) after searching the [existing ones](https://github.com/Tooark/nuget-tooark/discussions)                  |
| Report a **security vulnerability** | **Not** an issue — use the [private security advisory](https://github.com/Tooark/nuget-tooark/security/advisories/new), see [`SECURITY.md`](https://github.com/Tooark/nuget-tooark/blob/main/SECURITY.md) |

---

## 💖 Support

If Tooark helps your projects, consider supporting its development:

- 💙 [GitHub Sponsors](https://github.com/sponsors/paulosfjunior)
- ☕ [Ko-fi](https://ko-fi.com/paulosfjunior)

Every contribution helps keep the project maintained and improving. Thank you! 🙏

---

## 📄 License

This project is licensed under the
[BSD 3-Clause License](https://github.com/Tooark/nuget-tooark/blob/main/LICENSE). See the `LICENSE` file for
details.
