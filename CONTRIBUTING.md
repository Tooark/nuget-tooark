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

| Path                               | Purpose                                                                                     |
| ---------------------------------- | ------------------------------------------------------------------------------------------- |
| `Tooark.<Package>/`                | One project per package (`Tooark.Validations`, `Tooark.Securities`, …)                      |
| `Tooark.<Package>/README.md`       | Package docs in English, packed into the NuGet package                                      |
| `Tooark.<Package>/README.pt-BR.md` | Package docs in Portuguese, linked from the English one                                     |
| `Tooark/`                          | Aggregator of every other package except the storage and secrets providers, cache and media |
| `Tooark.Tests/`                    | Single test project covering every package, one folder each                                 |
| `Notes/vX.Y.Z.md`                  | Release notes, one file per version (used as the GitHub Release body)                       |
| `docs/`                            | Documentation site: `build.py` renders the READMEs with DocFX; landing pages and theme      |
| `Media/`                           | Package icon and logo                                                                       |
| `Shared/`                          | Source files compiled into several packages as internal types (`StrictConfiguration.cs`)    |
| `scripts/`                         | `check-release-packages.sh` (run by CI), local SonarQube examples                           |
| `.vscode/`                         | Editor task that renders the coverage report                                                |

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
> integration tests. The `build-and-test` check is required by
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
- **Fail fast, never silently.** A security-sensitive option with an invalid
  value throws at startup; it never falls back to another algorithm, key or
  default. Look at `JwtOptions.Algorithm` or `OpenIdOptions.Validate` for the
  pattern.
- **Messages are keys, not text.** Packages throw and notify with keys such as
  `Options.Jwt.SecretTooShort;32`; the text lives in the resource files of
  `Tooark.Extensions`.
- **Dependency injection** follows the `TooarkDependencyInjection` partial
  class pattern: `AddTooark<Thing>(IConfiguration, Action<Options>?)`,
  options bound from a named section with an `Options.Section` constant.
  Read the section with `StrictConfiguration.Bind` (linked from `Shared/`
  in the `.csproj`, as in `Tooark.Sanitizers`), never with `section.Bind`
  directly, so `Tooark:StrictConfiguration` covers the package, and add the
  registration to `Tooark.Tests/Configuration/StrictConfigurationTests.cs`.
- **ASP.NET Core stays in the packages that need it.** Anything that requires
  the `Microsoft.AspNetCore.App` shared framework goes into a package that
  declares it (`Tooark.AspNetCore`, `Tooark.Dtos`, `Tooark.Observability`,
  `Tooark.Securities.OpenId`, and `Tooark.Securities`, which gets it from
  `Microsoft.AspNetCore.Authentication.JwtBearer`); the others must keep running on the base
  runtime. There is no exception: up to 4.x `Tooark.Utils` took `IFormFile`
  from the out-of-band `Microsoft.AspNetCore.Http` 2.x package, and v5
  removed it. Code that needs `IFormFile` goes into `Tooark.AspNetCore` (see
  `Tooark.AspNetCore.Files`), built on the `Stream` and file-name members of
  `Tooark.Utils`.
- **Tests** use xUnit v3 with the Arrange/Act/Assert layout and a
  Portuguese comment above each test saying what it verifies.

---

## Versioning and dependencies

- All packages share the version in `Directory.Build.props` and are released
  together. **SemVer**: breaking changes bump the major, new features the
  minor, fixes the patch. A new public constant is a minor; a change of
  behavior that consumers may rely on is a major, even when it looks like a
  fix — document it in the release notes under "Mudanças Incompatíveis".
- Package versions are managed **centrally** in `Directory.Packages.props`.
  Runtime-bound packages (`Microsoft.AspNetCore.Authentication.*`,
  `Microsoft.AspNetCore.DataProtection*`, `Microsoft.Extensions.*`,
  `Microsoft.EntityFrameworkCore*`) stay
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
  existing layout (summary, breaking changes, added, changed, fixed, impact,
  additional information). The file becomes the body of the GitHub Release.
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
- [ ] Package `README.md` and `README.pt-BR.md` updated **and in sync** when the public surface, options or behavior changed
- [ ] Root `README.md` and `README.pt-BR.md` updated **and in sync** when the root docs changed
- [ ] Links between Markdown files are absolute GitHub URLs
- [ ] Release notes updated in `Notes/` (and `Directory.Build.props` bumped when this PR closes the release)
- [ ] Runtime-bound pins stay on the 10.0.x line and move together
- [ ] A new package is in the `PACKAGES` list of `.github/workflows/tooark.yml` (`bash scripts/check-release-packages.sh` passes)
- [ ] A new package is in `GROUPS` of `docs/build.py` (`python docs/build.py --check` passes)
- [ ] Breaking changes are called out in the release notes with a migration note
- [ ] Linked to at least one issue (`Closes #123`) when applicable

---

## Community

- 🐛 [Issues](https://github.com/Tooark/nuget-tooark/issues)
- 📦 [Packages on NuGet](https://www.nuget.org/profiles/Tooark)
- 🌐 [Tooark](https://tooark.com)

Thank you for making Tooark better! 💙
