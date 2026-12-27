# Contributing to Tooark

First off, thank you for considering contributing to **Tooark**! 🎉

This repository holds the Tooark family of NuGet packages for .NET — modular
building blocks for validations, value objects, notifications, security,
observability, mediator and more. This document explains how to propose
changes, report bugs, and submit code.

## Table of contents

- [Ways to contribute](#ways-to-contribute)
- [Repository layout](#repository-layout)
- [Development workflow](#development-workflow)
- [Coding conventions](#coding-conventions)
- [Versioning and dependencies](#versioning-and-dependencies)
- [Commit convention](#commit-convention)
- [Documentation standards](#documentation-standards)
- [Releasing](#releasing)
- [Pull Request checklist](#pull-request-checklist)
- [Community](#community)

---

## Ways to contribute

- 🐛 **Report bugs** — open an issue with the `bug` template.
- ✨ **Suggest improvements or new packages** — open an issue with the
  `feature` template. Explain the problem before the solution.
- 📖 **Improve documentation** — every package and the repository root ship a
  `README.md` in English and a `README.pt-BR.md` in Portuguese.
- 🔒 **Review security** — question a default, a validation that can be
  bypassed, a message that leaks data. Vulnerabilities go through the private
  channel in [`SECURITY.md`](SECURITY.md), never a public issue.
- 💻 **Write code** — new features, fixes, tests, translations.

---

## Repository layout

Each package lives in its own folder and follows the same structure:

| Path                               | Purpose                                                                                         |
| ---------------------------------- | ----------------------------------------------------------------------------------------------- |
| `Tooark.<Package>/`                | One project per package (`Tooark.Validations`, `Tooark.Securities`, …)                          |
| `Tooark.<Package>/README.md`       | Package docs in English, packed into the NuGet package                                          |
| `Tooark.<Package>/README.pt-BR.md` | Package docs in Portuguese, linked from the English one                                         |
| `Tooark/`                          | Aggregator of every other package except the storage and secrets providers, cache and media     |
| `Tooark.Tests/`                    | Single test project covering every package, one folder each                                     |
| `Notes/vX.Y.Z.md`                  | Release notes, one file per version (used as the GitHub Release body)                           |
| `docs/`                            | Documentation site: `build.py` renders the READMEs with DocFX; landing pages and theme          |
| `Media/`                           | Package icon and logo                                                                           |
| `Shared/`                          | Source files compiled into several packages as internal types (see [Shared code](#shared-code)) |
| `scripts/`                         | `check-release-packages.sh` and `check-coverage.py` (run by CI), local SonarQube examples       |
| `.vscode/`                         | Editor task that renders the coverage report                                                    |

Shared, repo-wide files:

- [`Directory.Build.props`](Directory.Build.props) — the **single version
  number** of all packages, plus build settings (`TreatWarningsAsErrors`,
  nullable, XML docs, SourceLink)
- [`Directory.Packages.props`](Directory.Packages.props) — central package
  management; runtime-bound packages follow the line of the target framework
- [`Tooark.slnx`](Tooark.slnx) — the solution
- [`global.json`](global.json) — the .NET SDK version and the `dotnet test`
  runner (Microsoft.Testing.Platform)
- [`.editorconfig`](.editorconfig) — formatting rules, verified by CI with
  `dotnet format` and, for the style rules, by the build itself
- [`.github/workflows/`](.github/workflows/) — CI on pull requests
  (`ci.yml`), the sign-off check (`dco.yml`) and the release pipeline on
  `main` (`tooark.yml`)

### Inside a package

```text
Tooark.<Package>/
  Tooark.<Package>.csproj
  README.md, README.pt-BR.md
  <Type>.cs                 main public types (services, result types)
  Injections/               TooarkDependencyInjection.cs (one file per feature when it grows)
  Options/                  options classes
  Interfaces/               public contracts
  Enums/                    public enums
  Internal/                 everything internal
```

- The namespace follows the folder. One public type per file.
- Role folders are fine when a package has several public types of the same
  role: `Behaviors/`, `Handlers/`, `Extensions/`, `Interceptors/`, `Dtos/`,
  `Exceptions/`, `Messages/`, `Configuration/`.
- A package that gathers independent features may group its public types by
  feature (`Tooark.AspNetCore`: `ExceptionHandling/`, `Tenancy/`, …). That is
  the exception, not the rule.
- An `internal` type goes into `Internal/`, never at the root or inside a file
  of `Injections/` or `Options/`.
- Moving or renaming the folder of a public type changes its namespace: that
  is a breaking change and only happens in a major.

---

## Development workflow

**Prerequisites:** the .NET SDK pinned in [`global.json`](global.json) (10.x;
it builds and tests `net10.0`), Git, and optionally Docker
to run the security scanner locally.

1. **Fork** the repository and clone your fork.
2. Create a branch named after the issue: `git checkout -b 46-feat/short-description`
   (issue number, type, short slug — see the history for examples).
3. Make your changes.
4. **Format, build and test locally** before pushing — warnings are errors and
   CI rejects a file outside the `.editorconfig`:

   ```bash
   dotnet format                      # fixes whitespace, BOM and final newline
   dotnet build --configuration Release
   dotnet pack --configuration Release --no-build  # package validation against the baseline
   dotnet test --project Tooark.Tests/Tooark.Tests.csproj

   # One package, during development
   dotnet test --project Tooark.Tests/Tooark.Tests.csproj -- --filter-namespace Tooark.Tests.ValueObjects

   # Coverage (Cobertura file under TestResults/)
   dotnet test --project Tooark.Tests/Tooark.Tests.csproj -- --coverlet --coverlet-output-format cobertura
   ```

   The suite runs on the Microsoft.Testing.Platform (`dotnet test` enters that
   mode through `global.json`), so the project is passed with `--project` and
   the test-runner arguments come after `--`.
   [`Tooark.Tests/README.md`](Tooark.Tests/README.md) explains the test
   organization, filters, coverage reports and the state-sensitive tests.

   Two groups of tests need something from outside the repository and are
   reported as skipped without it: the `Tooark.Media.Video` tests need
   `ffmpeg` and `ffprobe` 6.1 or later on the `PATH`, with the encoders and
   filters listed in the tests README, and the distributed
   cache integration tests need a Redis-compatible server whose connection
   string is in the `TOOARK_TEST_REDIS` environment variable. See
   [Tests with external dependencies](Tooark.Tests/README.md#tests-with-external-dependencies).

5. Every new behavior comes with tests, in the package's folder under
   `Tooark.Tests/`. Every new message key emitted by a package gets a
   translation in the three resource files of `Tooark.Extensions`
   (`en-US`, `pt-BR`, `es-ES`) — a test enforces that the keys match.
6. Update the package `README.md` **and** `README.pt-BR.md` if the public
   surface, options or behavior changed, and add a line to the release notes
   in `Notes/` (see [Releasing](#releasing)).
7. Push and open a Pull Request against `main`.

> Note: for every pull request, CI checks the formatting, builds in `Release`,
> validates the packages against the baseline and runs the full test suite, with
> FFmpeg installed and a Valkey service container for the distributed cache
> integration tests. It also runs the suite without ICU, the mode of the Alpine
> and chiseled images. The `build-and-test` check is required by
> the `main` branch ruleset, so a red pull request cannot be merged. The
> release pipeline additionally runs the security scanner before publishing.

---

## Coding conventions

- **Language.** Code comments and XML documentation are written in
  **Brazilian Portuguese**, the project's working language. Identifiers are in
  English. READMEs are bilingual (see [Documentation standards](#documentation-standards)).
  The [`.editorconfig`](.editorconfig) carries the formatting rules (2-space
  indentation, LF, file-scoped namespaces).
- **Every public member has XML docs** (`GenerateDocumentationFile` is on and
  warnings are errors, so a missing comment fails the build; `CS1591` is only
  suppressed in `Tooark.Tests`, where the test name and the intent comment play
  that role).
- **Nullable is enabled** across the solution — no `!` to silence a real
  possibility of null.
- **Fail fast, never silently.** Every option with an invalid value stops the
  application from starting: an unknown key fails at registration, and the
  values are checked on the final options when the host starts. An invalid
  value is never corrected silently, and a security-sensitive option never
  falls back to another algorithm, key or default. An unknown enum value
  always fails. See [Options](#options).
- **Messages are keys, not text.** Packages throw and notify with keys such as
  `Options.Jwt.SecretTooShort;32`; the text lives in the resource files of
  `Tooark.Extensions`. See [Errors](#errors) for when the .NET argument
  exceptions, which carry text, are the right choice.
- **Dependency injection and options** follow the rules in
  [Dependency injection](#dependency-injection) and [Options](#options).
- **ASP.NET Core stays in the packages that need it.** Anything that requires
  the `Microsoft.AspNetCore.App` shared framework goes into a package that
  declares it (`Tooark.AspNetCore`, `Tooark.Dtos`, `Tooark.Observability`,
  `Tooark.Securities` and `Tooark.Securities.OpenId`); the others must keep
  running on the base runtime. A package that references
  `Microsoft.AspNetCore.Authentication.*` already brings the shared framework
  to every consumer, so it declares the `FrameworkReference` too, to make that
  visible. There is no exception: up to 4.x `Tooark.Utils` took `IFormFile`
  from the out-of-band `Microsoft.AspNetCore.Http` 2.x package, and v5
  removed it. Code that needs `IFormFile` goes into `Tooark.AspNetCore` (see
  `Tooark.AspNetCore.Files`), built on the `Stream` and file-name members of
  `Tooark.Utils`.
- **Tests** use xUnit v3 with the Arrange/Act/Assert layout and a
  Portuguese comment above each test saying what it verifies.

### Project file

- The `.csproj` of a package declares only what is its own: `Description`,
  `PackageTags` (separated by `;`, starting with `tooark;toolkit`), the
  references and, when needed, the link to a `Shared/` file and the
  `InternalsVisibleTo`.
- `TargetFramework`, `Authors`, version, license, icon and README come from
  `Directory.Build.props`. Do not declare `PackageId`, `Title`, `Summary` or
  `PackageDescription`.
- Every Tooark project and every third-party package whose type appears in the
  code of the package is declared in the `.csproj`, even when it would arrive
  transitively. For the `Microsoft.Extensions` abstractions, declare the
  package of each entry point the code uses:
  `Microsoft.Extensions.DependencyInjection.Abstractions` for the registration,
  `Microsoft.Extensions.Options.ConfigurationExtensions` for reading a section,
  `Microsoft.Extensions.Http` for `IHttpClientFactory`. What those bring along
  (`Options`, `Primitives`, `Configuration.Abstractions`,
  `Logging.Abstractions`) does not need its own line, and a package that
  declares the `Microsoft.AspNetCore.App` shared framework gets all of them
  from it. A reference that only shows up in an `<exception cref>` is not
  declared: use `<c>` there instead.
- A runtime-bound package used directly gets a `PackageVersion` on the line of
  the target framework. A runtime-bound package that only arrives through a
  dependency and resolves below that line also gets one, without a
  `PackageReference` (transitive pinning); it then becomes a dependency of every
  package that receives it, so pin only what would otherwise fall behind.
- `InternalsVisibleTo` goes into the `.csproj`
  (`<InternalsVisibleTo Include="Tooark.Tests" />`), with a comment saying
  what the tests exercise. Do not create an `AssemblyInfo.cs`.

### Names

- Public enums start with `E` (`EFileType`), interfaces with `I`; options
  classes end with `Options`, without the `Tooark` prefix.
- The main registration method is `AddTooark<Package>` (the package name
  without dots); a feature of the package is `AddTooark<Feature>`. Extensions
  of `IApplicationBuilder` are `UseTooark<Feature>`. Extensions of
  `IConfigurationBuilder` live in `Injections/TooarkConfiguration.cs`.
- Known exceptions, kept for compatibility until they go through
  `[Obsolete]` in a minor: `AddTooarkService` (aggregator), `AddTooarkCache`
  (`Tooark.Caching`) and `AddJsonStringLocalizer` (`Tooark.Extensions`).

### Dependency injection

- The class is `public static partial class TooarkDependencyInjection`, in
  `Tooark.<Package>.Injections`.
- A package whose options are read from the configuration offers both
  overloads:

  ```csharp
  public static IServiceCollection AddTooarkX(this IServiceCollection services, IConfiguration configuration, Action<XOptions>? configure = null)
  public static IServiceCollection AddTooarkX(this IServiceCollection services, Action<XOptions> configure)
  ```

- A package whose options are set in code only offers just the second, and
  the XML doc of the options class says why (`EntityAuditOptions`,
  `TooarkTenantOptions`).
- The `Action` is always for the Tooark options. The options of a framework
  handler get a separate, named parameter (`configureBearer`).
- First lines: `ArgumentNullException.ThrowIfNull(services)` and, when there
  is one, `ArgumentNullException.ThrowIfNull(configuration)`.
- Services are added with `TryAdd*`: a registration the application made
  before wins.
- A second call keeps the first registration, and the XML doc of the method
  says so. The guard checks a type that only the method registers, such as an
  internal type (`RedisConnection`), with no marker class. When every type it
  registers can also come from the application (a client, or a service
  registered before so that `TryAdd*` keeps it), the guard is a private marker
  class nested in the injection class (`ObservabilityRegistration`, and the
  five cloud providers of secrets and storage).
- A method that only forwards to another package's method does not exist.
  The existing ones (`AddTooarkDtos`, `AddTooarkValueObjects`) are kept for
  compatibility.

### Options

- The class lives in `Options/`, is `sealed` unless it is the base of
  another, and has a `public const string Section`.
- Limits and defaults are `public const`, so the consumer can reference them.
- `public void Validate()` throws
  `InternalServerErrorException("Options.<Package>.<Rule>;parameter")`. An
  invalid value is never corrected silently, and an unknown enum value always
  fails.
- The final options add up the section, the `Action` of the registration and
  any `services.Configure<T>` or `PostConfigure<T>` of the application, which
  may bring a value read from a vault. The registration only sees the first
  two, so it checks only the keys there; the values are checked on the final
  options, when the application starts. The registration follows this shape
  (see `Tooark.Sanitizers`):

  ```csharp
  void Apply(XOptions options)
  {
    if (configuration is not null)
    {
      StrictConfiguration.Bind(configuration, XOptions.Section, options);
    }

    configure?.Invoke(options);
  }

  // An unknown key in the section fails here, at registration
  Apply(new XOptions());

  // The guard of a second call, when there is one, comes here

  services.AddOptions<XOptions>().Configure(Apply);

  // The values are checked on the final options, when the host starts
  OptionsOnStart.Validate<XOptions>(services, options => options.Validate());
  ```

- `OptionsOnStart` (linked from `Shared/`: `OptionsOnStart.cs` and
  `OptionsOnStart.Freeze.cs`) registers an `IValidateOptions<T>` that throws
  the exception of the package, and `ValidateOnStart`. The host does not
  start; without a host, as in a console application that builds the
  `ServiceProvider` itself, the failure comes on the first read of the
  options, or earlier, when the application calls
  `IStartupValidator.Validate()` right after building it. A second call for
  the same type and name adds nothing, and named options (a named HTTP client)
  pass their name. It also freezes the options (`OptionsOnStart.Freeze<T>`):
  the first value built and checked in each container is the one that
  `IOptions<T>`, `IOptionsSnapshot<T>` and `IOptionsMonitor<T>` return until
  the end. A configuration reload rebuilds nothing, so the strict bind and the
  checks never run inside the change notification of the configuration, where
  an exception would bring down the running application, and no unchecked
  value reaches a service created later. A validator of your own calls
  `OptionsOnStart.Freeze<T>` for the same reason, and its package links only
  `OptionsOnStart.Freeze.cs`. Options the application tunes while it runs,
  such as the log levels of `TooarkProblemDetailsOptions`, call
  `OptionsOnStart.FollowReload<T>` before `Validate` instead, from
  `OptionsOnStart.Reload.cs`, linked only by the package that uses it: each
  reload is rebuilt and checked, a value that fails is discarded and reported,
  and the last checked value stays in use. Register a
  `ConfigurationChangeTokenSource<T>` for the section the registration reads,
  so the reload reaches them.
- Do not call `Validate()` on the instance of the registration: a value
  required there fails an application that sets it in a separate `Configure`,
  and a value broken in a separate `Configure` passes unchecked.
- The service reads the options from `IOptions<T>` or
  `IOptionsMonitor<T>.Get(name)`, never the local instance of the
  registration, so a separate `Configure` reaches it.
- **Options decided at registration.** An option that decides at registration
  which services or handlers exist (`Resilience` and `OutboundGuard.Enabled`
  in `Tooark.Http`, `Backplane` and `DistributedLock` in
  `Tooark.Caching.Distributed`, `Keys` in `Tooark.Securities`) is read from
  the instance of the registration. Changed in a separate `Configure`, or in a
  configuration source added after the registration, it would be ignored: the
  start check compares it with the final options and throws
  `Options.<Package>.RegistrationOnly;<option>`. The options class and the
  README list these options and say where to set them.
- **Order.** A `Configure` registered before the registration runs before the
  section is read: a key that is also in the section keeps the value of the
  section. A `Configure` registered after it and a `PostConfigure` apply on
  top. The container reads the section lazily, so a configuration source
  added after the registration also reaches the final options.
- **Exception: options read while the `ILoggerFactory` is built.** Reading the
  final options there deadlocks when a separate `Configure` of those options
  depends on `ILogger`. `Tooark.Observability` builds the logs from the
  instance of the registration and treats what they use as decided at
  registration; traces and metrics read the final options when OpenTelemetry
  builds the providers.
- **Exception: options that only parameterize a registration.** Options that
  build a framework builder or handler at registration and are never read
  afterwards (`KeyRingOptions` in `Tooark.Securities`, the provider options of
  `Tooark.Securities.OpenId`) stay out of the options system.
  `RegistrationOnlyOptions` (linked from `Shared/`) keeps the values of the
  section the registration read and, at start, rejects a separate `Configure`
  or `PostConfigure` of the type (`Options.<Package>.ConfigureNotRead;<type>`)
  and a change made by a configuration source added after the registration
  (`Options.<Package>.RegistrationOnly;<key>`). Without a host,
  `CheckOnFirstUse` runs the same check when the options of what the
  registration built are first built (`KeyManagementOptions` of Data
  Protection, the options of the authentication handler). A value that the
  framework reads from its own options, such as the client secret of the
  OpenID Connect handler, is checked at start on those options, so a
  `PostConfigure` of them reaches it.
- Never `services.Configure<T>(section)`, `section.Bind` or a direct
  `GetSection(...).Exists()`: `StrictConfiguration` (linked from `Shared/`)
  is what makes `Tooark:StrictConfiguration` cover the package.
- The package goes into `Tooark.Tests/Configuration/StrictConfigurationTests.cs`.
- Tests cover a value set only in a separate `Configure` (accepted and used by
  the service), an invalid value set there (the host does not start) and, for
  each option decided at registration, a change there (the `RegistrationOnly`
  error).
- The options documentation (XML doc and README) states the Tooark default,
  what the option is for and its effect — never the default of an upstream
  library. The README says that the values are checked at start with the final
  options, shows where they come from (the section, the `Action` and a
  separate `Configure`) and lists the options decided at registration.

### Errors

| Situation                                              | Exception                                                                                                                                  |
| ------------------------------------------------------ | ------------------------------------------------------------------------------------------------------------------------------------------ |
| Null or out-of-range argument passed by the programmer | `ArgumentNullException.ThrowIfNull`, `ArgumentOutOfRangeException.ThrowIf*`, `ArgumentException.ThrowIfNullOrWhiteSpace` (.NET text)       |
| Invalid configuration or misuse of the package         | `InternalServerErrorException` with a key                                                                                                  |
| Invalid input from the end user                        | `BadRequestException`, `UnprocessableEntityException`, `UnsupportedMediaTypeException`, `PayloadTooLargeException`, with a key             |
| An external resource failed                            | `BadGatewayException`, `GatewayTimeoutException`, `ServiceUnavailableException`, with a key and the original exception as `InnerException` |
| Cancellation                                           | `OperationCanceledException` always propagates; it never becomes a 500                                                                     |

- A key has the form `Area.Rule;parameter1;parameter2`. A parameter that
  comes from outside must not contain `;`.
- Every new key has a translation in the three files of
  `Tooark.Extensions/Resources`.
- A public constant for a key only when the key is a contract for the
  consumer (it compares or reuses the key).
- An exception of the package inherits from an exception of
  `Tooark.Exceptions` and lives in `Exceptions/`. An internal exception never
  reaches the consumer, except as `InnerException`.
- Accepted and documented exceptions, until v6: ValueObjects and Enums
  (`Invalid.Parameter;null` when converting null), Entities
  (`BadRequestException` in the `Set*` methods), Mediator (`Mediator.Null.*`,
  `Request.Null`).

### Logging

- A package does not log what it throws: the exception carries the
  information.
- A package logs when it absorbs a failure that the caller does not see (an
  error response built by a handler, a fail-safe, a retry).
- The logger is an optional `ILogger<T>? logger = null` in the constructor,
  with `NullLogger<T>.Instance` as default.
- The exception goes into the `exception` parameter, never into the message
  template. The template is constant. Nothing sensitive (token, key, secret,
  request body) goes into a log.
- An error caused by the caller's input is `Warning` or lower; `Error` is for
  failures of the application itself.
- The README lists the log categories of the package.

### Async

- Every public asynchronous API takes `CancellationToken cancellationToken =
  default` as its last parameter and passes it on.
- Every `await` in a package uses `ConfigureAwait(false)`, including
  `await foreach` and `await using`. Rule CA2007 enforces an explicit
  `ConfigureAwait` in the build; the test project is left out. The rule does
  not flag an `await using` over a struct, such as a
  `CancellationTokenRegistration`: write it as
  `var registration = ...; await using (registration.ConfigureAwait(false))`.
- Exception: an `await` followed, in the same method, by a call into
  application code (a handler, the next step of a pipeline, a factory, or a
  method the application may override, such as the `SaveChangesAsync` of its
  `DbContext`) uses `ConfigureAwait(true)`, with a comment saying why. The
  application code then runs on the caller's synchronization context (Blazor
  Server, WPF, WinForms, MAUI), as it would without the library in between.
  CA2007 accepts it. A test with a single-thread synchronization context
  covers it, with the awaited task finishing on a thread-pool thread (see
  `Tooark.Tests/Mediator/SingleThreadSynchronizationContext.cs`). Code that
  only runs where there is no synchronization context, such as an ASP.NET Core
  middleware calling `next`, keeps `false`.
- No synchronous wait (`.Result`, `.Wait()`, a timed `WaitForExit`) inside an
  asynchronous flow.

### Shared code

- `Shared/<File>.cs`, linked in the `.csproj` and compiled as an internal
  type: for an internal detail used by more than one package that must not
  become public API (`StrictConfiguration`, `OptionsOnStart`,
  `RegistrationOnlyOptions`, `AwsSdkSupport`, `OptionsGuard`, `Transliteration`,
  `ContainerEnvironment`).
  The same internal type ends up in each package that links the file, so when
  two of them grant `InternalsVisibleTo` to the tests, the name is ambiguous
  there (CS0433): the tests reach the type by reflection over each assembly
  (see `StrictConfigurationSharedTests`, `OptionsGuardSharedTests` and
  `ContainerEnvironmentTests`).
- A public member in `Tooark.Utils` or `Tooark.Validations`: when the
  consumer also benefits from it.
- Before writing a helper, look in both: regex with timeout (`Validation`),
  file signature and MIME type (`FileSignature`), text normalization
  (`Normalize`).

### The aggregator

- The `Tooark` package references every package that works without external
  infrastructure and without a native binary. Cloud providers, clients of an
  external server and packages with a native binary or an installed program
  stay out, and so do the cache packages (`Tooark.Caching`,
  `Tooark.Mediator.Caching`), which bring a third-party cache engine.
  Adding a package to the aggregator is a minor; removing one later is a
  breaking change.
- `AddTooarkService` registers what has a safe default without configuration
  and what has its own section present. What needs a type of the application
  stays out and is listed, with the method to call, in the aggregator's
  README and in the `<remarks>` of the method.

### Adding a package

A new package is registered in all of these places, in the pull request that
creates it:

1. `Tooark.slnx`.
2. The `PACKAGES` list of `.github/workflows/tooark.yml`.
3. `GROUPS` in `docs/build.py`.
4. `Tooark.Tests/<Package>/` and, if it reads configuration,
   `Tooark.Tests/Configuration/StrictConfigurationTests.cs`.
5. `Tooark/Tooark.csproj` and `AddTooarkService`, or the list of exclusions in
   the aggregator's README and in `Tooark.Tests.csproj`.
6. The root README (both languages) and `Notes/`.
7. A group of its own in `.github/dependabot.yml`, when its main dependency
   moves as a set.
8. `<PackageValidationBaselineVersion></PackageValidationBaselineVersion>` in
   the `.csproj` until the first release, removed in the following version.

---

## Versioning and dependencies

- All packages share the version in `Directory.Build.props` and are released
  together. **SemVer**: breaking changes bump the major, new features the
  minor, fixes the patch. A new public member or constant is a minor.
- **Changes of behavior.** The test is whether code that uses the package
  correctly, as documented, keeps working with the same result.
  - **Major:** a correct use changes its result or starts to fail. Examples:
    another default value; another output for a valid input (a token, a
    file, a stored value, a message key); a configuration that was accepted
    and is now refused; an exception type the documentation promises; a
    public member removed or renamed. Document it under "Mudanças
    Incompatíveis", with the migration.
  - **Minor, with a note:** only code that was already broken, or that
    relied on something outside the documented contract, notices the change:
    - a silent failure or a wrong result is fixed or becomes an explicit
      error (a lost write, an ignored option, a conflicting second
      registration);
    - an error that already happened moves earlier, with the same message
      (from the first use to the registration or the startup);
    - the package starts to follow a convention of this file that it did
      not follow (`TryAdd*`, `ConfigureAwait(false)`, options validated in
      the public constructor), or the documented behavior of its sibling
      packages;
    - a service that was missing is registered, without replacing one the
      application registered;
    - an input that was refused is accepted, or a serialized result gains a
      property.

    Document each one under "⚠️ Mudança de comportamento (Package)", with
    what happened, what happens now, who is affected and how to adjust. A
    change that only shows in an edge case (a log level, whitespace trimmed
    from a value) goes under "Mudanças menores de comportamento". These
    changes need at least a minor, never a patch, except for the fixes in
    the next item.
  - **Patch:** a fix whose old behavior contradicted the documentation, with
    no new public member and nothing a correct use depended on. The fix of a
    security flaw, of a data loss or of a result that contradicts the
    documentation goes into a patch even when it changes a result, because
    whoever only takes patch updates needs it most. The change is documented
    under "⚠️ Mudança de comportamento (Package)", as in a minor.
  - When in doubt, it is a major. A change that would break correct uses can
    still come earlier behind an option that is off by default, with the new
    default recorded for the next major (`TenantForeignKeys` in 5.1.0,
    planned to be on by default in v6).
- Package versions are managed **centrally** in `Directory.Packages.props`.
  Runtime-bound packages (`Microsoft.AspNetCore.Authentication.*`,
  `Microsoft.Extensions.*`, `Microsoft.EntityFrameworkCore*`) stay
  on the line of the target framework (10.0.x; `Microsoft.Extensions.Http.Resilience`
  has its own 10.x numbering) and move **together** after
  each .NET servicing release. Dependabot proposes their patches and is told
  to ignore major bumps, which only come with a new target framework, in a
  Tooark major. Do not put a `Version` on
  a `PackageReference`.
- **Package validation** runs on `dotnet pack` against the last published
  version (`PackageValidationBaselineVersion`): removing or changing a public
  member fails the pack. A major release keeps the baseline on the last
  version of the previous line and records each intentional break, also
  listed in the release notes, in the `CompatibilitySuppressions.xml` of the
  package, generated with
  `dotnet pack -c Release -p:GenerateCompatibilitySuppressionFile=true`.
  Review the generated entries before committing: an entry the notes do not
  list is an accidental break. After the major ships, the baseline moves to
  it and the suppression files are deleted.
- Prefer the official Tooark packages and the .NET framework over new
  third-party dependencies. Adding one needs a justification in the PR; a
  dependency that drags the ASP.NET Core shared framework into a base
  package will be rejected.

---

## Commit convention

We use [**Conventional Commits**](https://www.conventionalcommits.org/).

Format:

```text
<type>(<scope>): <short summary>
```

Common types: `feat`, `fix`, `docs`, `test`, `refactor`, `build`, `ci`, `chore`.
The scope is the package or area when it applies; the summary is written in
Portuguese, matching the history:

```text
feat(securities): adiciona o preset de SSO com Google
fix(validations): corrige a mensagem padrão de IsLinkVideo
docs: documenta as novas constantes públicas nos READMEs dos pacotes
chore(release): define a data de lançamento da v4.1.0
```

Every commit is **signed off** ([DCO](https://developercertificate.org/)): the
`-s` flag adds the `Signed-off-by` trailer with the name and e-mail of your Git
configuration, certifying that you have the right to submit the change under
the project's license:

```bash
git commit -s -m "fix(validations): corrige a mensagem padrão de IsLinkVideo"
```

The [`DCO`](.github/workflows/dco.yml) workflow checks every commit of a pull
request for the trailer (merge commits are skipped) and fails with the list of
unsigned commits. A commit already made without it is fixed with
`git commit --amend -s --no-edit` (the last one) or
`git rebase --signoff <base> && git push --force-with-lease` (a whole branch).

---

## Documentation standards

- **Every README is bilingual.** `README.md` is the English default — it is
  the file NuGet renders on the package page — and `README.pt-BR.md` is the
  Portuguese variant, at the repository root and in every package folder.
  **Keep both in sync** — a change in one requires the same change in the
  other.
- **Language selector at the top**, right after the intro paragraph. Package
  READMEs use emoji flags (`🇺🇸`/`🇧🇷`) because NuGet does not render images
  from arbitrary domains; the root README follows the family style with flag
  images.
- **Docs line just above it** (`📖 **Docs:**` / `📖 **Documentação:**`),
  pointing to the package page on the site, to all packages and to the API
  reference, in the README's language. `docs/build.py` drops both lines from
  the site pages.
- **Links between Markdown files are absolute GitHub URLs**
  (`https://github.com/Tooark/nuget-tooark/blob/main/...`), never relative:
  a package README is published on NuGet, where a relative link has nothing to
  point to. Switching the language from the NuGet page opens the file on
  GitHub. Anchors within the same file (`#section`) stay relative.
- Each package README has the same sections, in this order, every `##`
  heading with its icon and a `---` between sections: 📑 contents, 📖
  overview, 🔧 installation, ⚙️ configuration (options table), the package's
  own sections, 📝 examples, 📋 dependencies, 🎯 best practices, ⚠️ error
  codes, and the fixed closing block — 🤝 contributing, 🆘 help & security,
  💖 support and 📄 license. Copy the structure of a recent package
  (`Tooark.Securities.OpenId`, `Tooark.Storage`) when creating a new one, and
  keep the contents list in step with the headings (anchors of headings with
  ⚙️ or ⚠️ start with `#️-`, because of the emoji's variation selector).
- Release notes live in `Notes/vX.Y.Z.md`, in Portuguese, and follow the
  existing layout (summary, breaking changes, changes of behavior, added,
  changed, fixed, impact, additional information; see
  [Versioning and dependencies](#versioning-and-dependencies) for which
  section a change goes to). The file becomes the body of the GitHub Release.
- **The documentation site** ([tooark.com/nuget-tooark](https://tooark.com/nuget-tooark/))
  is generated from the READMEs by [`docs/build.py`](docs/build.py) with
  DocFX, and published by [`.github/workflows/pages.yml`](.github/workflows/pages.yml)
  on every push to `main` that touches the docs or the code. Only the landing
  pages and the API introduction are written by hand, in `docs/en/` and
  `docs/pt-BR/`; everything else comes from the READMEs and the XML docs, so
  fix the README, not the site. A new package goes into `GROUPS` in
  `docs/build.py` (`python docs/build.py --check`, also run by CI). The
  version, the target frameworks and the counts on the landing page are
  filled in by the build from the repository (the `tooark:*` markers), never
  typed by hand. The theme (`docs/template/public/main.css`) follows the
  design tokens of tooark.com, with a light variant. To preview locally:
  `dotnet tool restore`, then `python docs/build.py` (add `--no-api` for a
  quick text review) and serve the output with
  `python -m http.server --directory docs/_site`. The site runs under the
  Content Security Policy that Cloudflare applies to tooark.com: no inline
  script or event handler and no image from another domain (a README badge,
  for instance). `docs/build.py` moves the template's inline script to a file
  and fails the build when anything else breaks the policy; the icon font
  needs `font-src 'self'`, set for `/nuget-tooark/*` on Cloudflare.

---

## Releasing

Releases are fully automated by
[`.github/workflows/tooark.yml`](.github/workflows/tooark.yml):

1. Bump `<Version>` in `Directory.Build.props` and write `Notes/v<version>.md`
   in the same PR as the last change of the release.
2. Merge to `main`. If the tag `v<version>` does not exist yet, the workflow
   builds, runs the tests, runs the security scanner, packs every package
   (`.nupkg` and `.snupkg`), publishes them to NuGet through Trusted
   Publishing and only then creates the tag and the GitHub Release (with the
   notes file as body). If the tag already exists, the workflow stops with a
   warning and publishes nothing.

The order matters: because the tag is created last, a run that fails while
publishing leaves no tag behind, and the next push to `main` simply retries
(`--skip-duplicate` skips the packages that already went through).

Each stage is a separate job with the least permission it needs: `build`
(restore, build, tests, security scan, pack), `publish` (push to NuGet) and
`release` (tag and GitHub Release). A failed `publish` can be retried with
**Re-run failed jobs**, which reuses the packages already built in that run.

Publishing uses [NuGet Trusted Publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing):
there is no NuGet API key stored in the repository. The `publish` job exchanges
a GitHub OIDC token for a short-lived nuget.org key through `NuGet/login`. Two
things must stay in place for it to work:

- A trusted publishing policy on nuget.org, owned by the account that owns the
  packages, with repository owner `Tooark`, repository `nuget-tooark` and
  workflow file `tooark.yml`. Renaming the workflow file breaks publishing
  until the policy is updated.
- The repository secret `NUGET_USER`, holding the nuget.org profile name (not
  the email address) of the user who created the policy.

The workflow packs only the projects in its `PACKAGES` list. A new package goes
into that list in the same PR that creates it — otherwise it is not published,
and whoever depends on it (the aggregator, a provider) ships with a dependency
missing from nuget.org. `bash scripts/check-release-packages.sh` (also run by
CI) fails when a packable project is missing from the list.

Do **not** hand-create tags or releases — the workflow derives them from
`Directory.Build.props`.

---

## Pull Request checklist

Before opening a PR, confirm:

- [ ] Commits follow Conventional Commits and are signed off (`git commit -s`)
- [ ] `dotnet format --verify-no-changes` passes
- [ ] `dotnet build --configuration Release` passes with no warnings
- [ ] `dotnet test --project Tooark.Tests/Tooark.Tests.csproj` passes
- [ ] `dotnet pack --configuration Release` passes (package validation); an intentional break is in the release notes and in the `CompatibilitySuppressions.xml` of the package
- [ ] New behavior is covered by tests, and the coverage floor passes (`python scripts/check-coverage.py`)
- [ ] New message keys are translated in `en-US`, `pt-BR` and `es-ES`
- [ ] New options: unknown keys fail at registration, values are checked at start with the final options (`OptionsOnStart`), and an option decided at registration fails with `RegistrationOnly` when changed after it
- [ ] Package `README.md` and `README.pt-BR.md` updated **and in sync** when the public surface, options or behavior changed
- [ ] Root `README.md` and `README.pt-BR.md` updated **and in sync** when the root docs changed
- [ ] Links between Markdown files are absolute GitHub URLs
- [ ] Release notes updated in `Notes/` (and `Directory.Build.props` bumped when this PR closes the release)
- [ ] Runtime-bound pins stay on the 10.0.x line and move together
- [ ] A new package is in the `PACKAGES` list of `.github/workflows/tooark.yml` (`bash scripts/check-release-packages.sh` passes)
- [ ] A new package is in `GROUPS` of `docs/build.py` (`python docs/build.py --check` passes)
- [ ] A new package is registered in every place listed in [Adding a package](#adding-a-package)
- [ ] New code follows the [coding conventions](#coding-conventions): options validated at registration (cryptographic keys on start), `TryAdd*`, `ConfigureAwait(false)` (`true` before application code), keys translated
- [ ] Breaking changes are called out in the release notes with a migration note, and changes of behavior in a minor, or in a patch that fixes a security flaw, a data loss or a result that contradicts the documentation, under "⚠️ Mudança de comportamento" (see [Versioning and dependencies](#versioning-and-dependencies))
- [ ] Linked to at least one issue (`Closes #123`) when applicable

---

## Community

- 🐛 [Issues](https://github.com/Tooark/nuget-tooark/issues)
- 📦 [Packages on NuGet](https://www.nuget.org/profiles/Tooark)
- 🌐 [Tooark](https://tooark.com)

Thank you for making Tooark better! 💙
