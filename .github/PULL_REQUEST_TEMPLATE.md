# Summary

<!--
Explain what this PR does and why. Reference the issue(s) it closes.
Example: "Closes #46 — adds Tooark.Securities.OpenId with the Entra and Google SSO presets."
-->

## Affected package(s) / area(s)

- [ ] `Tooark` (aggregator)
- [ ] `Tooark.AspNetCore`
- [ ] `Tooark.Attributes`
- [ ] `Tooark.Caching` / `Tooark.Caching.Distributed`
- [ ] `Tooark.Dtos`
- [ ] `Tooark.Entities` / `Tooark.Entities.EntityFrameworkCore`
- [ ] `Tooark.Enums`
- [ ] `Tooark.Exceptions`
- [ ] `Tooark.Extensions` (incl. translations in `Resources/`)
- [ ] `Tooark.Http`
- [ ] `Tooark.Media.Image` / `Tooark.Media.Video`
- [ ] `Tooark.Mediator` / `Tooark.Mediator.Abstractions` / `Tooark.Mediator.EntityFrameworkCore` / `Tooark.Mediator.Caching`
- [ ] `Tooark.Notifications`
- [ ] `Tooark.Observability`
- [ ] `Tooark.Sanitizers`
- [ ] `Tooark.Secrets` / `Tooark.Secrets.Aws` / `Tooark.Secrets.Gcp` / `Tooark.Secrets.Vault`
- [ ] `Tooark.Securities`
- [ ] `Tooark.Securities.OpenId`
- [ ] `Tooark.Storage` / `Tooark.Storage.Aws` / `Tooark.Storage.Gcp`
- [ ] `Tooark.Utils`
- [ ] `Tooark.Validations`
- [ ] `Tooark.ValueObjects`
- [ ] `Tooark.Tests`
- [ ] Versioning / dependencies (`Directory.Build.props`, `Directory.Packages.props`, `global.json`)
- [ ] CI/CD (`.github/`)
- [ ] Docs / release notes (`README*.md`, package READMEs, `Notes/`)

## Type of change

- [ ] `feat` — new feature or new package
- [ ] `fix` — bug fix
- [ ] `docs` — documentation only
- [ ] `test` — tests only
- [ ] `refactor` — no functional change
- [ ] `build` / `ci` — build, dependency or workflow change
- [ ] `chore` — version bump, release notes, housekeeping
- [ ] Breaking change (describe the migration in "Notes for reviewers" and in the release notes)

## Checklist

- [ ] Commits follow [Conventional Commits](https://www.conventionalcommits.org/) and are signed off (`git commit -s`)
- [ ] `dotnet format --verify-no-changes` passes (`.editorconfig`)
- [ ] `dotnet build --configuration Release` passes with no warnings
- [ ] `dotnet test --project Tooark.Tests/Tooark.Tests.csproj` passes
- [ ] New behavior is covered by tests, and the coverage floor passes (`python scripts/check-coverage.py`)
- [ ] New message keys are translated in `en-US`, `pt-BR` and `es-ES`
- [ ] Package `README.md` and `README.pt-BR.md` updated **and in sync** (if the public surface, options or behavior changed)
- [ ] Root `README.md` and `README.pt-BR.md` updated **and in sync** (if the root docs changed)
- [ ] Links between Markdown files are absolute GitHub URLs (package READMEs are rendered on NuGet)
- [ ] Release notes updated in `Notes/` (and `Directory.Build.props` bumped when this PR closes the release)
- [ ] Runtime-bound dependency pins in `Directory.Packages.props` stay on the 10.0.x line and move together
- [ ] A new package is in the `PACKAGES` list of `.github/workflows/tooark.yml` (`bash scripts/check-release-packages.sh` passes)
- [ ] A new package is in `GROUPS` of `docs/build.py` (`python docs/build.py --check` passes)

## Security notes

<!--
Does this PR touch cryptography, tokens, authentication, validation of untrusted
input, or how sensitive data is logged/traced? Describe the threat you considered
and why the default is safe. New third-party dependencies: name, why, and license.
-->

## Notes for reviewers

<!-- Anything specific to focus on, alternatives considered, follow-up work, etc. -->
