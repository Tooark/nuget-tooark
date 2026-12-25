# Tooark.Secrets.Vault

[`Tooark.Secrets`](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.Secrets) provider on **HashiCorp Vault**
and **OpenBao**: it loads the KV version 2 secrets into `IConfiguration` and implements `ISecretService` on them.
OpenBao keeps the Vault API, so the same package serves both.

The client is the package's own, on the HTTP API, without a third-party library: it covers reading and listing the KV
and authentication by token, AppRole or Kubernetes.

The model, the common options and the conversion of names into keys are in the
[`Tooark.Secrets` README](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Secrets/README.md). This README covers
what is specific to Vault.

📖 **Docs:** [Tooark.Secrets.Vault on the site](https://tooark.com/nuget-tooark/packages/tooark.secrets.vault.html) · [All packages](https://tooark.com/nuget-tooark/) · [API reference](https://tooark.com/nuget-tooark/api/index.html)

🌍 **Languages:** 🇺🇸 **English (this file)** · [🇧🇷 Português](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Secrets.Vault/README.pt-BR.md)

---

## 📑 Contents

- [Installation](#-installation)
- [Configuration](#️-configuration)
- [Authentication](#-authentication)
- [Access policy](#-access-policy)
- [Behavior on Vault](#-behavior-on-vault)
- [Dependencies](#-dependencies)
- [Error Codes and Solutions](#️-error-codes-and-solutions)
- [Contributing](#-contributing)
- [Help & Security](#-help--security)
- [Support](#-support)
- [License](#-license)

---

## 🔧 Installation

```bash
dotnet add package Tooark.Secrets.Vault
```

---

## ⚙️ Configuration

### appsettings.json

```json
{
  "Secrets": {
    "Address": "https://vault.company.com:8200",
    "Path": "arkuest/prod",
    "AuthMethod": "Kubernetes",
    "Role": "arkuest"
  }
}
```

### Program.cs

```csharp
using Tooark.Secrets.Vault.Injections;

// KV secrets in the configuration, on top of appsettings.json
builder.Configuration.AddTooarkSecretsVault();

// Runtime secret reads, with cache
builder.Services.AddTooarkSecretsVault(builder.Configuration);
```

The `IConfigurationBuilder` `AddTooarkSecretsVault` requires `Path`. The `IServiceCollection` one registers
`ISecretService`, which reads any KV path.

The `IServiceCollection` registration reads the section with the [strict
configuration](https://github.com/Tooark/nuget-tooark/blob/main/README.md#️-strict-configuration): an unknown key
fails there. The values, with the `VAULT_*` and `BAO_*` variables, are checked when the application starts
(`ValidateOnStart`), with the final options: the section, the `Action` and any
`services.Configure<VaultSecretsOptions>` or `PostConfigure` of the application. An invalid value keeps the host from
starting; without a host, the failure comes on the first injection of the service. To get the failure right after
building the container, call `provider.GetService<IStartupValidator>()?.Validate()`. Only the first registration
counts: a second call checks its own section and does not replace the options or the service.

Creating `VaultSecretService` directly, without the registration, validates the options the same way and fails with
the same message keys, such as `Options.Secrets.Vault.AddressNotConfigured`. The `VAULT_*` and `BAO_*` variables only
apply through the registration and the configuration source; the constructor takes the options as they are.

For a private CA, a proxy or a client certificate (mTLS), create the service with your own handler:
`new VaultSecretService(handler, options)`. The calls to the store go through it; the handler stays yours, is not
disposed with the service, and its connection lifetime applies. The registration does not use this constructor, even
with an `HttpMessageHandler` in the container: register the service before `AddTooarkSecretsVault`, which keeps the
first `ISecretService` and still registers and validates the options.

The configuration source takes the same handler: `AddTooarkSecretsVault(handler, configure)`. The action is required
in this overload (pass `null` when you do not use it), so that a call with a single argument is never ambiguous
between the two. The handler is only used during the load and is not disposed after it.

```csharp
using Microsoft.Extensions.Options;
using Tooark.Secrets.Interfaces;
using Tooark.Secrets.Vault;
using Tooark.Secrets.Vault.Injections;
using Tooark.Secrets.Vault.Options;

var handler = new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) };
handler.SslOptions.RemoteCertificateValidationCallback = ValidateWithCompanyCa;

// The configuration source and the service go through the same handler
builder.Configuration.AddTooarkSecretsVault(handler, null);

builder.Services.AddSingleton<ISecretService>(provider =>
  new VaultSecretService(handler, provider.GetRequiredService<IOptions<VaultSecretsOptions>>()));
builder.Services.AddTooarkSecretsVault(builder.Configuration);
```

### Where the `ISecretService` options come from

The `ISecretService` options add up from three places and are checked together when the application starts. The value
checked at start holds until the application restarts: a configuration reload after the start, such as an
`appsettings.json` edited while the application runs, reaches neither the options, not even through
`IOptionsMonitor<T>`, nor the services, is not checked and does not bring down the application.

**1. The section** (`appsettings.json` or the environment variables `VAULT_ADDR` and `VAULT_TOKEN`, or `BAO_ADDR` and
`BAO_TOKEN`):

```csharp
builder.Services.AddTooarkSecretsVault(builder.Configuration);
```

**2. The registration's `Action`**, which runs after the section is read:

```csharp
builder.Services.AddTooarkSecretsVault(builder.Configuration,
    options => options.Address = "https://vault.company.com:8200");
```

**3. A separate `services.Configure` or `PostConfigure`**:

```csharp
using Tooark.Secrets.Vault.Options;

builder.Services.AddTooarkSecretsVault(builder.Configuration);

// tokenStore: where the application reads the store token from
builder.Services.PostConfigure<VaultSecretsOptions>(options => options.Token = tokenStore.Read());
```

A `services.Configure` registered before `AddTooarkSecretsVault` runs before the section is read: a key that is also
in the section keeps the section's value. A `Configure` registered after it and a `PostConfigure` apply on top of it.

The configuration source (`builder.Configuration.AddTooarkSecretsVault()`) reads the store while the configuration is
built, before the container exists: it does not see a `services.Configure` and checks its own options when it is
added. Provide its options in the section or in its own `Action`.

### `VaultSecretsOptions` properties

Besides the [common options](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Secrets/README.md#secretsoptions-properties):

| Property                | Type    | Default           | What it is for                                                                             |
| ----------------------- | ------- | ----------------- | ------------------------------------------------------------------------------------------ |
| `Address`               | string? | `null`            | Store address; without it, `VAULT_ADDR` or `BAO_ADDR`. Required                            |
| `Namespace`             | string? | `null`            | Namespace in Vault Enterprise or OpenBao; without it, `VAULT_NAMESPACE` or `BAO_NAMESPACE` |
| `Mount`                 | string  | `secret`          | Mount path of the KV version 2                                                             |
| `Path`                  | string? | `null`            | KV path loaded into configuration, read recursively                                        |
| `AuthMethod`            | string  | `Token`           | How the application authenticates: `Token`, `AppRole` or `Kubernetes`                      |
| `AuthMount`             | string? | `null`            | Mount path of the authentication method; without it, `approle` or `kubernetes`             |
| `Token`                 | string? | `null`            | Token, in the `Token` method; without it, `VAULT_TOKEN` or `BAO_TOKEN`                     |
| `RoleId`                | string? | `null`            | Role ID, in the `AppRole` method                                                           |
| `SecretId`              | string? | `null`            | Secret ID, in the `AppRole` method                                                         |
| `Role`                  | string? | `null`            | Store role, in the `Kubernetes` method                                                     |
| `KubernetesTokenPath`   | string  | pod token (below) | File with the service account token sent in the `Kubernetes` login                         |
| `RequestTimeoutSeconds` | int     | `100`             | Time limit of each HTTP call to the store, in seconds                                      |

An address, token and namespace missing from the configuration and from the code adjustment come from the
command-line client's environment variables: first `VAULT_*`, then `BAO_*`. A value you set wins over them.

- **`Address`**: missing in all three places, the application does not start, with
  `Options.Secrets.Vault.AddressNotConfigured`; a value that is not an absolute `http` or `https` URL also stops it,
  with `Options.Secrets.Vault.AddressInvalid;{value}`. A path in the address is kept: with
  `https://proxy.company.com/vault`, the calls go to `https://proxy.company.com/vault/v1/...`.
- **`Namespace`**: sent in the `X-Vault-Namespace` header of every call, including the login, and the KV and the
  authentication method are looked up inside that namespace.
- **`Mount`**: reads go to `/v1/{Mount}/data/{path}` and listings to `/v1/{Mount}/metadata/{path}`, in the source and
  in `ISecretService`. Only KV version 2 is supported. Slashes at the ends are ignored (`/kv/` means `kv`); an empty
  value, one with only slashes, a blank segment or `.` and `..` stops the application from starting, with
  `Options.Secrets.Vault.MountInvalid;{value}`.
- **`Path`**: walked down to 10 levels below it, and each field of a secret becomes a key (see
  [Behavior on Vault](#-behavior-on-vault)). Required for the configuration source; without it, the application does
  not start, with `Options.Secrets.SourceNotConfigured`. `ISecretService` does not use `Path` and reads any KV path.
- **`AuthMethod`**: compared case-insensitively; any other value stops the application from starting, with
  `Options.Secrets.Vault.AuthMethodInvalid;{value}`. Each method requires its own credentials in the final options:
  `Token` (`Options.Secrets.Vault.TokenNotConfigured`), `RoleId` and `SecretId`
  (`Options.Secrets.Vault.AppRoleNotConfigured`) or `Role` (`Options.Secrets.Vault.KubernetesRoleNotConfigured`). The
  configuration source and `ISecretService` each log in on their own. See [Authentication](#-authentication).
- **`AuthMount`**: the login goes to `/v1/auth/{AuthMount}/login`. Set it when the method was enabled at another path,
  such as one path per Kubernetes cluster. Not used in the `Token` method, but checked in every method: it follows
  the same rule as `Mount`, with `Options.Secrets.Vault.AuthMountInvalid;{value}`.
- **`Token`**: sent as is in every call and never renewed: when it expires or is revoked, reads fail with
  `Secrets.AccessDenied`. Deliver it through the environment, never through the versioned `appsettings.json`.
- **`SecretId`**: it is the login credential; deliver it through the environment. The same Secret ID is used in every
  login, including the new logins after the token expires, and the source and `ISecretService` log in once each: a
  single-use or short-lived Secret ID makes one of those logins fail, with `Secrets.Vault.LoginFailed`.
- **`KubernetesTokenPath`**: default `/var/run/secrets/kubernetes.io/serviceaccount/token`. The file is read on every
  login, so a token that Kubernetes renews in the file applies to the next login. Its existence is not checked with
  the options: without the file, the login fails with `Secrets.Vault.KubernetesTokenNotFound;{path}`.
- **`RequestTimeoutSeconds`**: applies to each login, read and listing, in the source and in `ISecretService`, with the
  default handler or yours. When it runs out without a response, the call fails with `Secrets.OperationFailed`, with
  the `TaskCanceledException` in `InnerException`. The default, 100, is the one of the .NET `HttpClient`. In
  `ISecretService`, it is the limit of each call besides the caller's `CancellationToken`: lower it so that a read
  gives up sooner when the store does not answer. In the source, the whole load also stops at `TimeoutSeconds` (30 by
  default), and whichever ends first applies. It accepts 1 to 300 seconds; outside that, the application does not
  start, with `Options.Secrets.Vault.RequestTimeoutInvalid;1;300`.

---

## 🔑 Authentication

| Method       | When to use                         | How it works                                                                    |
| ------------ | ----------------------------------- | ------------------------------------------------------------------------------- |
| `Kubernetes` | Application in a Kubernetes cluster | The pod's service account token goes into the login; no secret in configuration |
| `AppRole`    | Machine, VM or pipeline             | Role ID in configuration and Secret ID delivered by the deployment environment  |
| `Token`      | Development and tests               | The token goes straight into the requests, without login                        |

The AppRole and Kubernetes token is obtained on first use. When the store rejects it, because it expired or was
revoked, the client logs in again and repeats the request once. The `Token` method's token is not renewed.

---

## 🔒 Access policy

The identity's policy needs to read the secrets and list the path's folders:

```hcl
path "secret/data/arkuest/prod/*" {
  capabilities = ["read"]
}

path "secret/data/arkuest/prod" {
  capabilities = ["read"]
}

path "secret/metadata/arkuest/prod/*" {
  capabilities = ["list"]
}

path "secret/metadata/arkuest/prod" {
  capabilities = ["list"]
}
```

---

## 🧭 Behavior on Vault

- **One field, one key** — the `SecretKey` field of the secret `arkuest/prod/Storage` becomes `Storage:SecretKey`; the
  fields of the secret at `Path` itself sit at the root.
- **Recursive read** — `Path` is walked folder by folder, up to 10 levels. A path that is both a secret and a folder
  has both read.
- **JSON fields** — a field's value stays as text, even when it is JSON, unless `ExpandJson`. A field that is not
  text (number, object) arrives in JSON format.
- **Current version** — the current version of each secret applies; a deleted secret is skipped.
- **`ISecretService`** — the name is the KV path, and the value is the JSON object with the fields; `GetFieldAsync`
  reads one field. A name with a `.` or `..` segment is refused with `Secrets.NameInvalid`, without calling the store.
  In a name built with an outside value, also check the value for `/`: it takes the read to a level below the path.

---

## 📋 Dependencies

| Package                                                                                                                                         | Version | Description                    |
| ----------------------------------------------------------------------------------------------------------------------------------------------- | ------- | ------------------------------ |
| [`Tooark.Secrets`](https://www.nuget.org/packages/Tooark.Secrets)                                                                               | 5.x     | Model and configuration source |
| [`Microsoft.Extensions.DependencyInjection.Abstractions`](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection.Abstractions) | 10.x    | Container registration         |

There is no third-party client: the calls to the store use the .NET `HttpClient`. Without a handler of yours, the
connections are recycled every 5 minutes, so a DNS change of the store (failover, a new node) applies without a
restart.

---

## ⚠️ Error Codes and Solutions

The common errors are in the
[`Tooark.Secrets` README](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Secrets/README.md#️-error-codes-and-solutions).
A failure to load the source arrives as `Secrets.LoadFailed;Vault`, with the store error in `InnerException`.

| Message                                             | Description                                                  | Solution                                                           |
| --------------------------------------------------- | ------------------------------------------------------------ | ------------------------------------------------------------------ |
| `Options.Secrets.Vault.AddressNotConfigured`        | No address nor `VAULT_ADDR`/`BAO_ADDR`                       | Configure `Secrets:Address`                                        |
| `Options.Secrets.Vault.AddressInvalid;{value}`      | Address is not an absolute `http` or `https` URL             | Use the full address, with the port                                |
| `Options.Secrets.Vault.MountInvalid;{value}`        | `Mount` empty, only slashes, a blank segment or `.`/`..`     | Set the path where KV was enabled, such as `secret`                |
| `Options.Secrets.Vault.AuthMountInvalid;{value}`    | `AuthMount` with the same problem                            | Set the path of the authentication method, such as `k8s-cluster-a` |
| `Options.Secrets.Vault.AuthMethodInvalid;{value}`   | Unknown authentication method                                | Use `Token`, `AppRole` or `Kubernetes`                             |
| `Options.Secrets.Vault.TokenNotConfigured`          | `Token` method without a token nor `VAULT_TOKEN`/`BAO_TOKEN` | Provide the token through the environment                          |
| `Options.Secrets.Vault.AppRoleNotConfigured`        | `AppRole` method without Role ID or Secret ID                | Provide both                                                       |
| `Options.Secrets.Vault.KubernetesRoleNotConfigured` | `Kubernetes` method without `Role`                           | Provide the role configured in the store                           |
| `Options.Secrets.Vault.RequestTimeoutInvalid;1;300` | `RequestTimeoutSeconds` outside 1 to 300                     | Use a value from 1 to 300 seconds                                  |
| `Secrets.Vault.LoginFailed`                         | The store rejected the login                                 | Check the role, the Role ID and the Secret ID                      |
| `Secrets.Vault.KubernetesTokenNotFound;{path}`      | The service account token does not exist                     | Check `automountServiceAccountToken` and the path                  |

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
