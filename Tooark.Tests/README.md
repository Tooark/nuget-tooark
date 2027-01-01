# Tooark.Tests

Test suite of every Tooark package. It is not published to nuget.org (`IsPackable=false`).

🌍 **Languages:** 🇺🇸 **English (this file)** · [🇧🇷 Português](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Tests/README.pt-BR.md)

---

## 📑 Contents

- [Overview](#-overview)
- [Running](#️-running)
- [Coverage](#-coverage)
- [Organization](#-organization)
- [Conventions](#️-conventions)
- [Shared Resources](#-shared-resources)
- [Tests Sensitive to Global State](#️-tests-sensitive-to-global-state)

---

## 📖 Overview

A single project covers every package, with one folder per package. It references the `Tooark`
aggregator, `Tooark.AspNetCore` (which the aggregator also brings), and the storage and secrets providers, the cache
packages and the media packages, which the aggregator does not bring, so it reaches the whole public surface
without one reference per package.

The tests run on the repository's single target, `net10.0`.

---

## ▶️ Running

The suite runs on the [Microsoft.Testing.Platform](https://learn.microsoft.com/dotnet/core/testing/microsoft-testing-platform-intro)
(MTP), the native runner of xunit.v3 4.x: `UseMicrosoftTestingPlatformRunner` is on in the project and
`global.json` sets `test.runner` to `Microsoft.Testing.Platform`, which puts `dotnet test` in MTP mode. In
that mode the project is passed with `--project`, and everything after `--` goes to the test runner — the
old VSTest `--filter "FullyQualifiedName~..."` syntax no longer applies.

```bash
# Everything
dotnet test --project Tooark.Tests/Tooark.Tests.csproj

# A single package (namespace)
dotnet test --project Tooark.Tests/Tooark.Tests.csproj -- --filter-namespace Tooark.Tests.ValueObjects

# A single class (the wildcard stands for the namespace prefix)
dotnet test --project Tooark.Tests/Tooark.Tests.csproj -- --filter-class "*CpfTests"

# A single test
dotnet test --project Tooark.Tests/Tooark.Tests.csproj -- --filter-method "*Equals_ShouldBeFalse_WhenTypesDiffer"

# TRX report (written to the results directory)
dotnet test --project Tooark.Tests/Tooark.Tests.csproj -- --report-xunit-trx
```

Several values of the same filter can be given in one switch (`--filter-class "*CpfTests" "*CnpjTests"`),
and each filter has a `--filter-not-*` counterpart. The full list is in `dotnet test --project Tooark.Tests/Tooark.Tests.csproj -- --help`.

### Tests with external dependencies

Two groups of tests depend on something outside the repository. Without it they are reported as skipped, with
the reason, and the rest of the suite runs normally:

- **`Tooark.Media.Video`** (trait `Category=FFmpeg`): they call `ffmpeg` and `ffprobe` from the `PATH`, version
  6.1 or later, with the `libx264`, `libx265`, `aac` and `libwebp` encoders and the `zscale` and `tonemap`
  filters (the HDR to SDR conversion). CI installs them with `apt` (`sudo apt-get install ffmpeg`). The argument
  building, the rendition plan and the `ffprobe` parsing have their own tests, which run without the binaries.
  The group runs in the `FFmpeg` collection, without parallelism, because encoding takes the CPU.
- **`Tooark.Caching.Distributed`** (trait `Category=Integration`): they run against a real RESP server (Redis,
  Valkey or Garnet) only when the `TOOARK_TEST_REDIS` environment variable holds its connection string. Each test
  uses its own instance name, and the entries expire by themselves. In CI, `ci.yml` starts a Valkey service
  container and sets the variable, so they run on every pull request; the release workflow (`tooark.yml`) does not,
  and there they stay skipped.

```bash
# Distributed cache integration tests, against a local Valkey
docker run -d --name valkey -p 6379:6379 valkey/valkey:8
TOOARK_TEST_REDIS=localhost:6379 dotnet test --project Tooark.Tests/Tooark.Tests.csproj -- --filter-trait "Category=Integration"

# Only the FFmpeg tests
dotnet test --project Tooark.Tests/Tooark.Tests.csproj -- --filter-trait "Category=FFmpeg"
```

### Without ICU

The Alpine and chiseled images of .NET ship without ICU, in invariant globalization mode: the only culture is the
invariant one, and .NET does not split a letter from its accent. The mode applies to the whole process, so CI runs the
suite once more with it on, except for the FFmpeg tests:

```bash
DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 dotnet test --project Tooark.Tests/Tooark.Tests.csproj -- --filter-not-trait "Category=Icu" "Category=FFmpeg"
```

A test that needs a specific culture, or compares a translated message, gets the `[Trait("Category", "Icu")]` trait and
stays out of this run. Any other test has to pass in both modes.

---

## 📊 Coverage

### Collecting

Coverage is collected by [coverlet](https://github.com/coverlet-coverage/coverlet) through its MTP
extension, `coverlet.MTP` (the classic `coverlet.msbuild` only works under VSTest). Add `--coverlet` to
any run:

```bash
dotnet test --project Tooark.Tests/Tooark.Tests.csproj -- \
  --coverlet --coverlet-output-format cobertura
```

`--coverlet-output-format` accepts `json`, `lcov`, `opencover`, `cobertura` and `teamcity`, and can be
repeated. The JSON carries the detail needed to find out **which** path is missing — writing a test from
the measured gap pays more than writing it from a guess.

Two coverlet.MTP details that tend to confuse:

- the report goes to the **results directory**: `TestResults/` under the directory the command runs in,
  or wherever `--results-directory` points. Use an absolute path when the destination matters;
- a run never overwrites an existing report: when one is already there, the new file gets a timestamp
  in its name (`coverage.cobertura.<timestamp>.xml`). Running the suite twice into the same directory
  therefore leaves two files — glob them (`coverage.cobertura*.xml`) and let ReportGenerator merge them.

### Summary and HTML report

coverlet.MTP prints no summary in the console. `ReportGenerator` is already a dependency of the project;
point it at the Cobertura files and ask for the text summary and the HTML at once:

```bash
reportgenerator \
  -reports:"TestResults/coverage.cobertura*.xml" \
  -targetdir:TestResults/coveragereport \
  -reporttypes:"Html;TextSummary"
```

`TestResults/coveragereport/Summary.txt` has the totals and one block per assembly — enough for
day-to-day work. `index.html` gives every type a page with the source code marking covered lines,
uncovered lines and partially covered branches — it is the fastest way to see the missing path.

The `reportgenerator` command comes from the global tool:

```bash
dotnet tool install -g dotnet-reportgenerator-globaltool
```

Without installing it, call the executable that already came with the package, at
`~/.nuget/packages/reportgenerator/<version>/tools/net10.0/ReportGenerator.exe`. In VS Code, the
`generate coverage report` task (`.vscode/tasks.json`) runs the collection and the report in sequence.

CI runs the same collection on every pull request, uploads the Cobertura files and the report as the
`coverage` artifact and writes the summary on the job page.

### Coverage floor

The target is always 100%. A floor per package keeps the coverage from dropping unnoticed, and CI fails
the pull request below it:

- **General:** 85% of lines and 85% of branches in every package.
- **Business rules:** 95% of lines and 90% of branches in the packages of validations, value objects,
  entities, DTOs, security and the mediator pipeline (the `HIGHER` table in
  [`scripts/check-coverage.py`](https://github.com/Tooark/nuget-tooark/blob/main/scripts/check-coverage.py)).

Check it locally with the same script CI runs:

```bash
dotnet test --project Tooark.Tests/Tooark.Tests.csproj -- \
  --coverlet --coverlet-output-format cobertura --results-directory TestResults
python scripts/check-coverage.py "TestResults/coverage.cobertura*.xml"
```

Lines are counted per file and line number. A shared source file compiled into several packages
(`Shared/StrictConfiguration.cs`, for instance) counts in each of them, so its tests exercise every
compiled copy.

### Goal

100% of lines, branches and methods on the reviewed packages. Where that was not possible, the reason
is recorded in the release notes, under `Notes/`.

---

## 📁 Organization

One folder per package, mirroring the structure of the package under test:

| Folder           | Package under test                                                                             |
| ---------------- | ---------------------------------------------------------------------------------------------- |
| `AspNetCore/`    | `Tooark.AspNetCore`                                                                            |
| `Attributes/`    | `Tooark.Attributes`                                                                            |
| `Caching/`       | `Tooark.Caching` and `Tooark.Caching.Distributed` (`Distributed/`)                             |
| `Configuration/` | Strict configuration (`Tooark:StrictConfiguration`), across every package that reads a section |
| `Dtos/`          | `Tooark.Dtos`                                                                                  |
| `Entities/`      | `Tooark.Entities` and `Tooark.Entities.EntityFrameworkCore` (`EntityFrameworkCore/`)           |
| `Enums/`         | `Tooark.Enums`                                                                                 |
| `Exceptions/`    | `Tooark.Exceptions`                                                                            |
| `Extensions/`    | `Tooark.Extensions`                                                                            |
| `Http/`          | `Tooark.Http`                                                                                  |
| `Injections/`    | `Tooark` (the aggregator)                                                                      |
| `Media/`         | `Tooark.Media.Image` (`Image/`) and `Tooark.Media.Video` (`Video/`)                            |
| `Mediator/`      | `Tooark.Mediator`, `.Abstractions`, `.EntityFrameworkCore` and `.Caching` (`Caching/`)         |
| `Notifications/` | `Tooark.Notifications`                                                                         |
| `Observability/` | `Tooark.Observability`                                                                         |
| `Sanitizers/`    | `Tooark.Sanitizers`                                                                            |
| `Secrets/`       | `Tooark.Secrets`, `.Aws` (`Aws/`), `.Gcp` (`Gcp/`) and `.Vault` (`Vault/`)                     |
| `Securities/`    | `Tooark.Securities` and `Tooark.Securities.OpenId` (`OpenId/`)                                 |
| `Storage/`       | `Tooark.Storage`, `Tooark.Storage.Aws` (`Aws/`) and `Tooark.Storage.Gcp` (`Gcp/`)              |
| `Utils/`         | `Tooark.Utils`                                                                                 |
| `Validations/`   | `Tooark.Validations`                                                                           |
| `ValueObjects/`  | `Tooark.ValueObjects`                                                                          |

Two folders hold no tests:

- **`Moq/`** — shared test doubles: sample entities, DTOs and utilities used by more than one test
  file. A double used in two places lives here, not duplicated in each one.
- **`Resources/`** — `{language}.json` files that exercise the **consumer override** over the
  translations embedded in `Tooark.Extensions`. Not to be confused with the package's
  `{language}.default.json`, which are embedded in the assembly and read from the manifest.

---

## ✏️ Conventions

### Test name

`Method_Should_When`, in English, with the "when" only where there is a condition to distinguish:

```csharp
SetUpdatedBy_ShouldIncrementVersion_WhenCalledThroughBaseReference
Equals_ShouldBeFalse_WhenTypesDiffer
Value_ShouldReturnUnit
```

### Intent comment

**Every test has a comment right above the attribute**, saying what is verified and, when the test was
born from a defect, why it exists. The name says what; the comment says why:

```csharp
// Testa se SetUpdatedBy incrementa a versão quando chamado por referência de DetailedEntity.
// Com 'new' no lugar de 'override', esta chamada executava o método da base e não incrementava.
[Fact]
public void SetUpdatedBy_ShouldIncrementVersion_WhenCalledThroughBaseReference()
```

A comment that merely repeats the test name adds nothing. What is worth recording is the defect the test
keeps from coming back, or the non-obvious reason for the assertion being what it is. Comments are
written in Portuguese, the project's working language.

### Arrange / Act / Assert

The three sections are marked by comment, and steps that merge appear together
(`// Arrange & Act & Assert`):

```csharp
[Fact]
public void SetDeleted_ShouldRecordWhoChanged()
{
  // Arrange
  var entity = new Auditable(Guid.NewGuid());
  var author = Guid.NewGuid();

  // Act
  entity.SetDeleted(new DeletedBy(author));

  // Assert
  Assert.Equal(author, entity.UpdatedById);
}
```

### Cancellation token

Asynchronous calls use `TestContext.Current.CancellationToken`, so that cancelling the run reaches the
test (rule `xUnit1051`, treated as an error).

### Review tests

Each package review of v4.0.0 left a `{Package}ReviewTests.cs` file with the tests of the fixed
defects. They are kept apart from the original tests on purpose: they group what must not regress,
with the defect's context in the comment.

---

## 🔁 Shared Resources

Before declaring a double inside the test file, check whether it already exists in `Moq/`. The
`TestException` once existed in fifteen identical copies, one per exception test file, until it was
consolidated in `Moq/Notifications/`.

A double used by a single file can stay in it, as a private nested class — sharing only pays off from
the second use on.

---

## ⚠️ Tests Sensitive to Global State

The current culture is process state. Tests that change it need the `CultureSensitive` collection,
defined in `CultureSensitiveCollection.cs`:

```csharp
[Collection("CultureSensitive")]
public class MyTest
```

The collection has `DisableParallelization`, and runs in an isolated phase. Without it, a test that
switches the culture runs in parallel with another that reads it, and the failure shows up
intermittently — which gets worse when the machine is under load.

The same care applies to any other shared process state that comes to be exercised.
