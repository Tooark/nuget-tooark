# Tooark.Secrets

Library with the Tooark family's **secrets and parameters** abstractions. The store feeds `IConfiguration`, so the
packages that already read their options from configuration (Storage, Securities, OpenId, Observability) receive the
store's values **without any change**. For what is only known at runtime, there is the `ISecretService`, with cache.

The package has **no cloud SDK**: each store lives in its own package.

| Package                                                                                         | Secrets                | Parameters               | Store credential                |
| ----------------------------------------------------------------------------------------------- | ---------------------- | ------------------------ | ------------------------------- |
| [`Tooark.Secrets.Aws`](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.Secrets.Aws)     | AWS Secrets Manager    | AWS Parameter Store      | AWS chain (role) or `Profile`   |
| [`Tooark.Secrets.Gcp`](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.Secrets.Gcp)     | Google Secret Manager  | Google Parameter Manager | Application Default Credentials |
| [`Tooark.Secrets.Vault`](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.Secrets.Vault) | Vault or OpenBao KV v2 | the same KV              | Token, AppRole or Kubernetes    |

📖 **Docs:** [Tooark.Secrets on the site](https://tooark.com/nuget-tooark/packages/tooark.secrets.html) · [All packages](https://tooark.com/nuget-tooark/) · [API reference](https://tooark.com/nuget-tooark/api/index.html)

🌍 **Languages:** 🇺🇸 **English (this file)** · [🇧🇷 Português](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Secrets/README.pt-BR.md)

---

## 📑 Contents

- [Overview](#-overview)
- [Installation](#-installation)
- [Configuration](#️-configuration)
- [From store names to keys](#-from-store-names-to-keys)
- [Runtime reads](#-runtime-reads)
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

- **Configuration source** — the store enters `IConfiguration` like any other source, and wins over the earlier
  ones (`appsettings.json`, environment variables). `Storage:SecretKey`, `Jwt:Secret` or `OpenId:Entra:ClientSecret`
  come from the store, and the `AddTooark*` calls keep reading and validating the options as always.
- **`ISecretService`** — reads a secret by name at runtime, such as a tenant's API key, with cache. It reads secrets
  only: parameters are configuration and come through the source.
- **Read at startup** — the source reads the store once, when the configuration is built. Tooark packages validate
  and keep their options at startup, so rotating a secret they use takes a restart or a new deploy. The
  `ISecretService` reads again when the cache expires.
- **The store credential comes from the environment** — AWS role, Google Application Default Credentials, or
  Kubernetes/AppRole auth in Vault. A store access key kept in `appsettings.json` would only move the secret around.
- **Fails at startup** — an unreachable store, a missing permission or a timeout keeps the application from starting,
  unless `Optional`.
- **One provider per application** — AWS, Google Cloud and Vault read the same `Secrets` section, so two of them do
  not live together. With Tooark's strict configuration, on by default, the keys that belong to one (such as Google
  Cloud's `ProjectId`) stop the other from starting; without it, the first registered `ISecretService` wins, and the
  second registration is ignored without warning.

---

## 🔧 Installation

Install the store package, which brings this one:

```bash
dotnet add package Tooark.Secrets.Aws
# or
dotnet add package Tooark.Secrets.Gcp
# or
dotnet add package Tooark.Secrets.Vault
```

The `Tooark` aggregator brings only this package, with the abstractions, and no provider.

---

## ⚙️ Configuration

### appsettings.json

The options live in the `Secrets` section, together with the store's own
([AWS](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Secrets.Aws/README.md#️-configuration),
[Google Cloud](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Secrets.Gcp/README.md#️-configuration),
[Vault](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Secrets.Vault/README.md#️-configuration)):

```json
{
  "Secrets": {
    "SecretsPrefix": "arkuest/prod",
    "TimeoutSeconds": 30,
    "CacheMinutes": 5
  }
}
```

### Program.cs

The source goes on the `IConfigurationBuilder`, **after** the other sources and before the `AddTooark*` calls that
read the options:

```csharp
using Tooark.Secrets.Aws.Injections;
using Tooark.Storage.Aws.Injections;

var builder = WebApplication.CreateBuilder(args);

// The store goes on top of appsettings.json and environment variables
builder.Configuration.AddTooarkSecretsAws();

// Storage, Securities and the others already receive the store's values
builder.Services.AddTooarkStorageAws(builder.Configuration);

// Optional: runtime reads, with cache
builder.Services.AddTooarkSecretsAws(builder.Configuration);
```

The source's options come from the `Secrets` section of the sources already added, and the code adjustment applies on
top: `AddTooarkSecretsAws(options => options.SecretsPrefix = "arkuest/prod")`.

### `SecretsOptions` properties

| Property         | Type | Default | What it is for                                                                       |
| ---------------- | ---- | ------- | ------------------------------------------------------------------------------------ |
| `ExpandJson`     | bool | `false` | Source values that are JSON objects become child keys. See [ExpandJson](#expandjson) |
| `Optional`       | bool | `false` | Lets the application start, without the store's keys, when loading the source fails  |
| `TimeoutSeconds` | int  | `30`    | Maximum time to load the source at startup                                           |
| `CacheMinutes`   | int  | `5`     | How long a value read by `ISecretService` stays cached; zero turns the cache off     |

- **`ExpandJson`**: with `true`, one JSON document holds several keys; with `false`, the value stays as text and the
  secret named exactly like the prefix is ignored. Details in [ExpandJson](#expandjson). It does not affect
  `ISecretService`.
- **`Optional`**: with `false`, any failure while loading (store down, access denied, missing credential or the end of
  `TimeoutSeconds`) stops the application from starting, with `Secrets.LoadFailed;{store}` and the original error in
  `InnerException`. With `true`, the failure is ignored without warning, and the options that would come from the
  store keep the value from the other sources or the default. It does not cover errors in the options themselves
  (invalid address, missing project, source without a prefix), which still stop the application from starting, nor
  `ISecretService` reads.
- **`TimeoutSeconds`**: covers the whole load, with every listing and read from the store and the login, when there is
  one. Startup waits until the load finishes or the time runs out; after that, the load is cancelled and counts as a
  failure (see `Optional`). It does not apply to `ISecretService`, which follows the caller's `CancellationToken` and
  the time limit of each provider call (in Vault, `RequestTimeoutSeconds`; in AWS and Google, the client default). It
  accepts 1 to 300 seconds; outside that, the application does not start, with `Options.Secrets.TimeoutInvalid;1;300`,
  even with `Optional`.
- **`CacheMinutes`**: during that time, reading the same name again returns the stored value without calling the
  store; a rotated secret only shows up after the stored value expires. The cache lives in the process memory, per
  name, with the exact casing, and also serves `GetFieldAsync`. An expired value leaves memory on the next read of the
  same name, before the store is called, even when that call fails or does not find the secret; a name that is not
  read again stays stored. A negative value stops the application from starting, with
  `Options.Secrets.CacheMinutesInvalid`.

The configuration source checks its options when it is added, because it reads the store while the configuration is
built. The `ISecretService` registration checks the section there and the values when the application starts, with the
final options: the section, the `Action` and any `services.Configure<...>` or `PostConfigure` of the application;
without a host, the failure comes on the first injection of the service. To get the failure right after building the
container, call `provider.GetService<IStartupValidator>()?.Validate()`. With Tooark's strict configuration, on by
default, a key in the `Secrets` section that the provider in use does not know fails both registrations.

---

## 🔑 From store names to keys

Each secret or parameter under the configured prefix becomes a key. The name loses the prefix, and `/` and `__`
become `:`:

| Store                 | Prefix          | Name in the store                                  | Key                         |
| --------------------- | --------------- | -------------------------------------------------- | --------------------------- |
| AWS Secrets Manager   | `arkuest/prod`  | `arkuest/prod/Jwt/Secret`                          | `Jwt:Secret`                |
| AWS Parameter Store   | `/arkuest/prod` | `/arkuest/prod/Storage/Bucket`                     | `Storage:Bucket`            |
| Google Secret Manager | `arkuest-prod`  | `arkuest-prod__OpenId__Entra__ClientSecret`        | `OpenId:Entra:ClientSecret` |
| Vault/OpenBao (KV v2) | `arkuest/prod`  | field `SecretKey` of secret `arkuest/prod/Storage` | `Storage:SecretKey`         |

- The prefix respects the level boundary: `arkuest/prod` does not take `arkuest/production`.
- Google does not accept `/` or `:` in names, so levels there use `__`, as in environment variables.
- In Vault, each field of a secret is a key, and the fields of the secret at the path itself sit at the root.
- With the same name in a secret and a parameter, the secret wins.

### ExpandJson

Off, the default, the value stays as text, even when it is JSON. That fits **one secret per key**, including a Google
service account key in `Storage:CredentialsJson`.

On, a value that is a JSON object becomes child keys. That fits **one document with many keys**, such as the Secrets
Manager "key/value" secret:

```json
{
  "Jwt": { "Secret": "..." },
  "Storage__SecretKey": "...",
  "OpenId": { "Entra": { "ClientSecret": "..." } }
}
```

Kept in the secret `arkuest/prod`, the prefix itself, it becomes `Jwt:Secret`, `Storage:SecretKey` and
`OpenId:Entra:ClientSecret`. Text inside the document is never parsed as JSON again, so a service account key kept
there as text stays whole. The expansion applies to **every** value of the source: with one secret per key, leave it
off.

### What the Tooark packages read from the store

Any configuration key can come from the store. The family's sensitive ones:

| Package                      | Keys                                                                                                                   |
| ---------------------------- | ---------------------------------------------------------------------------------------------------------------------- |
| `Tooark.Storage.Aws`         | `Storage:AccessKey`, `Storage:SecretKey`, `Storage:SessionToken`                                                       |
| `Tooark.Storage.Gcp`         | `Storage:CredentialsJson`                                                                                              |
| `Tooark.Securities`          | `Jwt:Secret`, `Jwt:PrivateKey`, `Cryptography:SecretBase64`, `Cryptography:Keys`, `DataProtection:CertificatePassword` |
| `Tooark.Securities.OpenId`   | `OpenId:{provider}:ClientSecret`                                                                                       |
| `Tooark.Observability`       | the OTLP `Headers`, with the collector key                                                                             |
| `Tooark.Caching.Distributed` | `Cache:Distributed:ConnectionString`, with the server password                                                         |

---

## 🔍 Runtime reads

`ISecretService` reads a secret by its name in the store. The value stays cached for `CacheMinutes`; a missing secret
is not cached, so it is read as soon as it is created.

| Method                       | Returns   | Description                                                                      |
| ---------------------------- | --------- | -------------------------------------------------------------------------------- |
| `GetAsync(name)`             | `string?` | Current value of the secret, or null when it does not exist                      |
| `GetFieldAsync(name, field)` | `string?` | Field of a JSON secret, exact case; null when the secret or the field is missing |

In Vault, the value is the JSON object with the secret's fields, and `GetFieldAsync` reads one of them. Parameters do
not go through the service: they are configuration.

```csharp
using Tooark.Secrets.Interfaces;

public sealed class TenantService(ISecretService secrets)
{
  public Task<string?> ApiKey(string tenant, CancellationToken cancellationToken) =>
    secrets.GetFieldAsync($"arkuest/tenants/{tenant}", "ApiKey", cancellationToken);
}
```

### For a new store

A new store derives from `SecretServiceBase`, implementing only `ReadAsync` (the cache and `GetFieldAsync` come from
the base), and from `SecretsConfigurationProvider`, implementing only `LoadEntriesAsync`, which returns the entries
with names relative to the prefix (`RelativeName` applies the one-level boundary). `ToConfigurationValue` turns a JSON
value from the store into a configuration value with the same rule as `ExpandJson` and `GetFieldAsync`: text as is,
`null` as null, and numbers, booleans, objects and lists in JSON format.

---

## 📝 Usage Examples

### One document with every key (AWS)

```json
{ "Secrets": { "SecretsPrefix": "arkuest/prod", "ExpandJson": true } }
```

The secret `arkuest/prod` holds the JSON document, and each field becomes a key.

### One secret per key (Google Cloud)

```json
{ "Secrets": { "ProjectId": "arkuest", "SecretsPrefix": "arkuest-prod" } }
```

The secrets `arkuest-prod__Jwt__Secret` and `arkuest-prod__Storage__CredentialsJson` become `Jwt:Secret` and
`Storage:CredentialsJson`.

### Optional source in development

```csharp
builder.Configuration.AddTooarkSecretsVault(options => options.Optional = builder.Environment.IsDevelopment());
```

---

## 📋 Dependencies

| Package                                                                                                                                       | Version | Description                                 |
| --------------------------------------------------------------------------------------------------------------------------------------------- | ------- | ------------------------------------------- |
| [`Tooark.Exceptions`](https://www.nuget.org/packages/Tooark.Exceptions)                                                                       | 5.x     | Exceptions (`InternalServerErrorException`) |
| [`Microsoft.Extensions.Options.ConfigurationExtensions`](https://www.nuget.org/packages/Microsoft.Extensions.Options.ConfigurationExtensions) | 10.x    | Configuration abstractions and binder       |

The package runs on the base .NET runtime, without ASP.NET Core and without any cloud SDK.

---

## 🎯 Best Practices

1. **Nothing sensitive in `appsettings.json`** — with the store, the versioned file keeps only what is not secret:
   region, bucket, prefix.
2. **Environment identity for the store** — role, service account or Kubernetes auth; the store credential cannot
   come from the store.
3. **One prefix per environment** — `arkuest/prod`, `arkuest/staging`: the application's permission stays scoped to
   its own.
4. **Rotation with a restart** — Tooark packages read their options at startup; change the secret and deploy again or
   restart the instances.
5. **`Optional` only where it makes sense** — in production, starting without the secrets is usually worse than not
   starting.

---

## ⚠️ Error Codes and Solutions

| Message                                | Exception                      | Description                                           | Solution                                                 |
| -------------------------------------- | ------------------------------ | ----------------------------------------------------- | -------------------------------------------------------- |
| `Secrets.LoadFailed;{store}`           | `InternalServerErrorException` | The source did not load: access, network or timeout   | See the `InnerException`; check the identity and network |
| `Secrets.NameRequired`                 | `BadRequestException`          | Blank secret name                                     | Provide the name                                         |
| `Secrets.NameInvalid`                  | `BadRequestException`          | In Vault, a name with a `.` or `..` segment           | Use the direct path of the secret                        |
| `Secrets.FieldRequired`                | `BadRequestException`          | Blank field in `GetFieldAsync`                        | Provide the field                                        |
| `Secrets.NotJsonObject;{name}`         | `InternalServerErrorException` | `GetFieldAsync` on a secret that is not a JSON object | Use `GetAsync`, or keep the secret as an object          |
| `Secrets.AccessDenied`                 | `InternalServerErrorException` | The identity cannot read the secret                   | Grant the read permission                                |
| `Secrets.OperationFailed`              | `InternalServerErrorException` | Store or network failure                              | See the `InnerException`                                 |
| `Options.Secrets.TimeoutInvalid;1;300` | `InternalServerErrorException` | `TimeoutSeconds` outside 1 to 300                     | Use a value from 1 to 300 seconds                        |
| `Options.Secrets.CacheMinutesInvalid`  | `InternalServerErrorException` | Negative `CacheMinutes`                               | Use zero or more                                         |
| `Options.Secrets.SourceNotConfigured`  | `InternalServerErrorException` | Configuration source without a prefix or path         | Provide the store prefix or path                         |

Each store's own errors are in its README.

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
