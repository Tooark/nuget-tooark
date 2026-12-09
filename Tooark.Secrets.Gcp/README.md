# Tooark.Secrets.Gcp

[`Tooark.Secrets`](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.Secrets) provider on Google Cloud: it loads
**Secret Manager** secrets and **Parameter Manager** parameters into `IConfiguration`, and implements `ISecretService`
on Secret Manager.

The model, the common options and the conversion of names into keys are in the
[`Tooark.Secrets` README](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Secrets/README.md). This README covers
what is specific to Google Cloud.

📖 **Docs:** [Tooark.Secrets.Gcp on the site](https://tooark.com/nuget-tooark/packages/tooark.secrets.gcp.html) · [All packages](https://tooark.com/nuget-tooark/) · [API reference](https://tooark.com/nuget-tooark/api/index.html)

🌍 **Languages:** 🇺🇸 **English (this file)** · [🇧🇷 Português](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Secrets.Gcp/README.pt-BR.md)

---

## 📑 Contents

- [Installation](#-installation)
- [Configuration](#️-configuration)
- [Permissions](#-permissions)
- [Behavior on Google Cloud](#-behavior-on-google-cloud)
- [Dependencies](#-dependencies)
- [Error Codes and Solutions](#️-error-codes-and-solutions)
- [Contributing](#-contributing)
- [Help & Security](#-help--security)
- [Support](#-support)
- [License](#-license)

---

## 🔧 Installation

```bash
dotnet add package Tooark.Secrets.Gcp
```

---

## ⚙️ Configuration

### appsettings.json

```json
{
  "Secrets": {
    "ProjectId": "arkuest",
    "SecretsPrefix": "arkuest-prod",
    "ParametersPrefix": "arkuest-prod"
  }
}
```

### Program.cs

```csharp
using Tooark.Secrets.Gcp.Injections;

// Secrets and parameters in the configuration, on top of appsettings.json
builder.Configuration.AddTooarkSecretsGcp();

// Runtime secret reads, with cache
builder.Services.AddTooarkSecretsGcp(builder.Configuration);
```

The `IConfigurationBuilder` `AddTooarkSecretsGcp` requires `SecretsPrefix`, `ParametersPrefix` or both. The
`IServiceCollection` one registers `ISecretService`; the Secret Manager client is created on first use, and a
`SecretManagerServiceClient` already registered by the application is used instead.

The `IServiceCollection` registration reads the section with the [strict
configuration](https://github.com/Tooark/nuget-tooark/blob/main/README.md#️-strict-configuration): an unknown key
fails there. The values are checked when the application starts (`ValidateOnStart`), with the final options: the
section, the `Action` and any `services.Configure<GcpSecretsOptions>` or `PostConfigure` of the application. An
invalid value keeps the host from starting; without a host, the failure comes on the first injection of the service.
To get the failure right after building the container, call `provider.GetService<IStartupValidator>()?.Validate()`.
Only the first registration counts: a second call checks its own section and does not replace the options or the
service.

Creating `GcpSecretService` directly, without the registration, also validates the options: without `ProjectId`, it
fails with `Options.Secrets.Gcp.ProjectIdNotConfigured`.

### Where the `ISecretService` options come from

The `ISecretService` options add up from three places and are checked together when the application starts. The value
checked at start holds until the application restarts: a configuration reload after the start, such as an
`appsettings.json` edited while the application runs, reaches neither the options, not even through
`IOptionsMonitor<T>`, nor the services, is not checked and does not bring down the application.

**1. The section** (`appsettings.json` or the environment variable `Secrets__ProjectId`):

```csharp
builder.Services.AddTooarkSecretsGcp(builder.Configuration);
```

**2. The registration's `Action`**, which runs after the section is read:

```csharp
builder.Services.AddTooarkSecretsGcp(builder.Configuration,
    options => options.ProjectId = "my-project");
```

**3. A separate `services.Configure` or `PostConfigure`**:

```csharp
using Tooark.Secrets.Gcp.Options;

builder.Services.AddTooarkSecretsGcp(builder.Configuration);

// projectId: the project the application reads from elsewhere
builder.Services.PostConfigure<GcpSecretsOptions>(options => options.ProjectId = projectId);
```

A `services.Configure` registered before `AddTooarkSecretsGcp` runs before the section is read: a key that is also in
the section keeps the section's value. A `Configure` registered after it and a `PostConfigure` apply on top of it.

The configuration source (`builder.Configuration.AddTooarkSecretsGcp()`) reads the store while the configuration is
built, before the container exists: it does not see a `services.Configure` and checks its own options when it is
added. Provide its options in the section or in its own `Action`.

### `GcpSecretsOptions` properties

Besides the [common options](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Secrets/README.md#secretsoptions-properties):

| Property           | Type    | Default | What it is for                                                                                |
| ------------------ | ------- | ------- | --------------------------------------------------------------------------------------------- |
| `ProjectId`        | string? | `null`  | ID of the Google Cloud project that holds the secrets and parameters. Required                |
| `SecretsPrefix`    | string? | `null`  | Name prefix of the Secret Manager secrets loaded into configuration                           |
| `ParametersPrefix` | string? | `null`  | Name prefix of the Parameter Manager parameters (`global` location) loaded into configuration |

- **`ProjectId`**: applies to the configuration source and to `ISecretService`, which only reads secrets from this
  project. It is not inferred from the credential or the environment: without a value, the application does not
  start, with `Options.Secrets.Gcp.ProjectIdNotConfigured`.
- **`SecretsPrefix`**: the load lists every secret in the project and reads the `latest` version, the most recently
  created one, of each secret that matches the prefix; when that version is disabled or the secret has no version, it
  is left out, without an error. The prefix respects the one-level boundary and is case-sensitive; the secret named
  exactly like the prefix only comes in with `ExpandJson`. Without a value, no secret is loaded.
- **`ParametersPrefix`**: for each parameter, the most recently created enabled version applies, already rendered,
  with references to Secret Manager secrets resolved; a parameter without an enabled version is left out. Without a
  value, no parameter is loaded. Parameters only come in through the configuration source.

The credential always comes from **Application Default Credentials**: the Cloud Run, GKE or Compute Engine service
account, the `GOOGLE_APPLICATION_CREDENTIALS` variable, or `gcloud auth application-default login` in development.
There is no key in the options: the store credential cannot come from the store.

### Names with a double underscore

Google only accepts letters, digits, `_` and `-` in names, so levels use `__`:

| Secret or parameter                         | Key                           |
| ------------------------------------------- | ----------------------------- |
| `arkuest-prod__Jwt__Secret`                 | `Jwt:Secret`                  |
| `arkuest-prod__Storage__CredentialsJson`    | `Storage:CredentialsJson`     |
| `arkuest-prod__OpenId__Entra__ClientSecret` | `OpenId:Entra:ClientSecret`   |
| `arkuest-prod`, with `ExpandJson`           | the keys of the JSON document |

---

## 🔑 Permissions

The application's identity needs:

| Role or permission                                  | For                                      |
| --------------------------------------------------- | ---------------------------------------- |
| `roles/secretmanager.viewer` on the project         | Listing the prefix's secrets             |
| `roles/secretmanager.secretAccessor` on the secrets | Reading the secrets and `ISecretService` |
| Listing parameters, listing and rendering versions  | Loading the Parameter Manager parameters |

A parameter that references Secret Manager secrets is rendered with the parameter's own identity, which needs to read
those secrets.

---

## 🟦 Behavior on Google Cloud

- **Secret Manager** — the `latest` version of each secret applies, the most recently created one. When it is
  disabled, even with earlier versions enabled, or the secret has no version, the secret is skipped.
- **Parameter Manager** — the most recently created enabled version applies, because Parameter Manager has no
  `latest` alias. The version is **rendered**: references to Secret Manager secrets arrive resolved. Only the `global`
  location is read.
- **JSON parameter** — with `ExpandJson`, a parameter in JSON format becomes several keys. YAML parameters arrive as
  text.
- **Same name** — with the same name in a secret and a parameter, the secret wins.
- **`ISecretService`** — the name is the secret's identifier in the options' project; a missing secret, or one whose
  `latest` version is disabled, returns null.
- **Cancellation** — when the caller cancels the `CancellationToken`, the read throws `OperationCanceledException`,
  with the gRPC error in `InnerException`, as in the AWS and Vault providers. A `Cancelled` from Google with the token
  still active is a failure, `Secrets.OperationFailed`.

---

## 📋 Dependencies

| Package                                                                                                                                         | Version | Description                    |
| ----------------------------------------------------------------------------------------------------------------------------------------------- | ------- | ------------------------------ |
| [`Tooark.Secrets`](https://www.nuget.org/packages/Tooark.Secrets)                                                                               | 5.x     | Model and configuration source |
| [`Google.Cloud.SecretManager.V1`](https://www.nuget.org/packages/Google.Cloud.SecretManager.V1)                                                 | 3.x     | Secret Manager client          |
| [`Google.Cloud.ParameterManager.V1`](https://www.nuget.org/packages/Google.Cloud.ParameterManager.V1)                                           | 1.x     | Parameter Manager client       |
| [`Microsoft.Extensions.DependencyInjection.Abstractions`](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection.Abstractions) | 10.x    | Container registration         |

---

## ⚠️ Error Codes and Solutions

The common errors are in the
[`Tooark.Secrets` README](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Secrets/README.md#️-error-codes-and-solutions).
A failure to load the source arrives as `Secrets.LoadFailed;Google Cloud`, with the Google error in `InnerException`.

| Message                                      | Description                                           | Solution                                          |
| -------------------------------------------- | ----------------------------------------------------- | ------------------------------------------------- |
| `Options.Secrets.Gcp.ProjectIdNotConfigured` | Missing `ProjectId`                                   | Configure `Secrets:ProjectId`                     |
| `Options.Secrets.Gcp.CredentialsUnavailable` | No Application Default Credentials in the environment | Run with a service account or configure local ADC |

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
