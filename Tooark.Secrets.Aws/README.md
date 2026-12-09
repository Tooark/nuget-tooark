# Tooark.Secrets.Aws

[`Tooark.Secrets`](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.Secrets) provider on AWS: it loads
**Secrets Manager** secrets and **Parameter Store** parameters into `IConfiguration`, and implements `ISecretService`
on Secrets Manager.

The model, the common options and the conversion of names into keys are in the
[`Tooark.Secrets` README](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Secrets/README.md). This README covers
what is specific to AWS.

📖 **Docs:** [Tooark.Secrets.Aws on the site](https://tooark.com/nuget-tooark/packages/tooark.secrets.aws.html) · [All packages](https://tooark.com/nuget-tooark/) · [API reference](https://tooark.com/nuget-tooark/api/index.html)

🌍 **Languages:** 🇺🇸 **English (this file)** · [🇧🇷 Português](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Secrets.Aws/README.pt-BR.md)

---

## 📑 Contents

- [Installation](#-installation)
- [Configuration](#️-configuration)
- [Permissions](#-permissions)
- [Behavior on AWS](#-behavior-on-aws)
- [Dependencies](#-dependencies)
- [Error Codes and Solutions](#️-error-codes-and-solutions)
- [Contributing](#-contributing)
- [Help & Security](#-help--security)
- [Support](#-support)
- [License](#-license)

---

## 🔧 Installation

```bash
dotnet add package Tooark.Secrets.Aws
```

---

## ⚙️ Configuration

### appsettings.json

```json
{
  "Secrets": {
    "Region": "sa-east-1",
    "SecretsPrefix": "arkuest/prod",
    "ParametersPath": "/arkuest/prod"
  }
}
```

### Program.cs

```csharp
using Tooark.Secrets.Aws.Injections;

// Secrets and parameters in the configuration, on top of appsettings.json
builder.Configuration.AddTooarkSecretsAws();

// Runtime secret reads, with cache
builder.Services.AddTooarkSecretsAws(builder.Configuration);
```

The `IConfigurationBuilder` `AddTooarkSecretsAws` requires `SecretsPrefix`, `ParametersPath` or both. The
`IServiceCollection` one registers `ISecretService` and the Secrets Manager client as `IAmazonSecretsManager`; a
client already registered by the application is kept.

The `IServiceCollection` registration reads the section with the [strict
configuration](https://github.com/Tooark/nuget-tooark/blob/main/README.md#️-strict-configuration): an unknown key
fails there. The values and the profile are checked when the application starts (`ValidateOnStart`), with the final
options: the section, the `Action` and any `services.Configure<AwsSecretsOptions>` or `PostConfigure` of the
application. An invalid value keeps the host from starting; without a host, the failure comes on the first injection
of the service. To get the failure right after building the container, call
`provider.GetService<IStartupValidator>()?.Validate()`. Only the first registration counts: a second call checks its
own section and does not replace the options or the service.

### Where the `ISecretService` options come from

The `ISecretService` options add up from three places and are checked together when the application starts. The value
checked at start holds until the application restarts: a configuration reload after the start, such as an
`appsettings.json` edited while the application runs, reaches neither the options, not even through
`IOptionsMonitor<T>`, nor the services, is not checked and does not bring down the application.

**1. The section** (`appsettings.json` or the environment variables `Secrets__Region` and `Secrets__Profile`):

```csharp
builder.Services.AddTooarkSecretsAws(builder.Configuration);
```

**2. The registration's `Action`**, which runs after the section is read:

```csharp
builder.Services.AddTooarkSecretsAws(builder.Configuration,
    options => options.Region = "sa-east-1");
```

**3. A separate `services.Configure` or `PostConfigure`**:

```csharp
using Tooark.Secrets.Aws.Options;

builder.Services.AddTooarkSecretsAws(builder.Configuration);

// awsRegion: the region the application reads from elsewhere
builder.Services.PostConfigure<AwsSecretsOptions>(options => options.Region = awsRegion);
```

A `services.Configure` registered before `AddTooarkSecretsAws` runs before the section is read: a key that is also in
the section keeps the section's value. A `Configure` registered after it and a `PostConfigure` apply on top of it.

The configuration source (`builder.Configuration.AddTooarkSecretsAws()`) reads the store while the configuration is
built, before the container exists: it does not see a `services.Configure` and checks its own options when it is
added. Provide its options in the section or in its own `Action`.

### `AwsSecretsOptions` properties

Besides the [common options](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Secrets/README.md#secretsoptions-properties):

| Property         | Type    | Default | What it is for                                                                                                    |
| ---------------- | ------- | ------- | ----------------------------------------------------------------------------------------------------------------- |
| `Region`         | string? | `null`  | Secrets Manager and Parameter Store region, such as `sa-east-1`; without it, the one from the environment applies |
| `ServiceUrl`     | string? | `null`  | Address of a compatible service, such as LocalStack                                                               |
| `Profile`        | string? | `null`  | AWS profile the credentials come from, such as `dev-sso`; for SSO login in development                            |
| `SecretsPrefix`  | string? | `null`  | Name prefix of the Secrets Manager secrets loaded into configuration, such as `arkuest/prod`                      |
| `ParametersPath` | string? | `null`  | Path of the Parameter Store parameters loaded into configuration, such as `/arkuest/prod`                         |

- **`Region`**: secrets and parameters are read only from this region, by the configuration source and by
  `ISecretService`. Without a value, the region comes from the environment: the `AWS_REGION` variable, the AWS profile
  in use or the EC2 instance metadata. With `ServiceUrl`, it only applies to signing the requests. With `Profile` and
  no `Region` or `ServiceUrl`, the profile's region applies. A value outside the AWS format (`us-east-1`,
  `sa-east-1`) stops the application from starting, with `Options.Secrets.Aws.RegionInvalid;{value}`; with
  `ServiceUrl`, any value that fits in a host name is accepted, such as `auto`.
- **`ServiceUrl`**: both services are called at this address, by the source and by `ISecretService`. It must be an
  absolute `http` or `https` URL; any other value stops the application from starting, with
  `Options.Secrets.Aws.ServiceUrlInvalid;{value}`.
- **`Profile`**: the credentials of both services come only from this profile of the AWS files (`~/.aws/config` and
  `~/.aws/credentials`), in the source and in `ISecretService`, and the chain is not consulted. It is the way to use
  single sign-on (SSO) in development, which the AWS SDK chain refuses (see below); it also works for profiles with
  keys or a role, but not for those that ask for an MFA code. A profile that does not exist or does not form a
  credential stops the application from starting, even with an optional source (`Options.Secrets.Aws.ProfileNotFound`,
  `Options.Secrets.Aws.ProfileInvalid`).
- **`SecretsPrefix`**: each secret below the prefix becomes a key (`arkuest/prod/Storage/SecretKey` becomes
  `Storage:SecretKey`). The prefix respects the one-level boundary and is case-sensitive; the secret named exactly like
  the prefix only comes in with `ExpandJson`. Each secret found costs one read at startup, within `TimeoutSeconds`.
  Without a value, no secret is loaded. `ISecretService` does not use the prefix: it reads any name or ARN.
- **`ParametersPath`**: the path is read recursively (`/arkuest/prod/Storage/Bucket` becomes `Storage:Bucket`), and
  the leading slash is optional. `SecureString` parameters arrive decrypted. Without a value, no parameter is loaded.
  Parameters only come in through the configuration source.

Without `Profile`, credentials come from the **AWS credential chain**, in this order: the `AWS_ACCESS_KEY_ID` and
`AWS_SECRET_ACCESS_KEY` variables, EKS web identity (IRSA), the AWS profile in use (`~/.aws/credentials` or
`~/.aws/config`), the container credentials (ECS task role or EKS Pod Identity) and the EC2 instance profile. There is
no access key in the options: the store credential cannot come from the store.

The package already brings `AWSSDK.SecurityToken`, `AWSSDK.SSO` and `AWSSDK.SSOOIDC`, which the AWS SDK loads at
runtime: EKS web identity (IRSA) and profiles that assume a role (`role_arn`) work with no extra package in the
application.

**Single sign-on (SSO) in development.** The AWS SDK credential chain refuses SSO profiles (`The profile [...] is an
SSO profile. This type of profile is not allowed here`), with or without the packages, including through
`AWS_PROFILE`. To use an SSO profile, set `Profile`: the credentials of both services then come only from it, with
the token that `aws sso login` caches. With the token expired, the load fails with `No valid SSO Token could be found`
until a new login.

```json
// appsettings.Development.json
{
  "Secrets": { "SecretsPrefix": "arkuest/dev", "Profile": "dev-sso" }
}
```

---

## 🔑 Permissions

The application's identity needs:

| Permission                      | Resource                                    | For                                          |
| ------------------------------- | ------------------------------------------- | -------------------------------------------- |
| `secretsmanager:ListSecrets`    | `*` (the action takes no specific resource) | Listing the prefix's secrets                 |
| `secretsmanager:GetSecretValue` | ARN of the prefix's secrets                 | Reading the secrets and `ISecretService`     |
| `ssm:GetParametersByPath`       | ARN of the parameters path                  | Listing and reading the parameters           |
| `kms:Decrypt`                   | Your own KMS key, when used                 | Secrets and `SecureString` with your own key |

---

## 🟧 Behavior on AWS

- **Secrets Manager** — the prefix filters the listing on AWS and is then checked against the level boundary. A
  secret scheduled for deletion does not show up, and one deleted between listing and reading is skipped. A binary
  secret is read as UTF-8 text.
- **"Key/value" secret** — Secrets Manager stores this type as JSON. With `ExpandJson`, each pair becomes a key;
  without it, the key receives the whole JSON.
- **Parameter Store** — the path is read recursively, with `SecureString` decrypted. A `StringList` arrives as the
  comma-separated text.
- **Same name** — with the same name in a secret and a parameter, the secret wins.
- **`ISecretService`** — the name is the secret's name or its ARN; a missing secret returns null.

---

## 📋 Dependencies

| Package                                                                                                                                         | Version | Description                              |
| ----------------------------------------------------------------------------------------------------------------------------------------------- | ------- | ---------------------------------------- |
| [`Tooark.Secrets`](https://www.nuget.org/packages/Tooark.Secrets)                                                                               | 5.x     | Model and configuration source           |
| [`AWSSDK.SecretsManager`](https://www.nuget.org/packages/AWSSDK.SecretsManager)                                                                 | 4.x     | Secrets Manager client                   |
| [`AWSSDK.SimpleSystemsManagement`](https://www.nuget.org/packages/AWSSDK.SimpleSystemsManagement)                                               | 4.x     | Parameter Store client                   |
| [`AWSSDK.SecurityToken`](https://www.nuget.org/packages/AWSSDK.SecurityToken)                                                                   | 4.x     | STS credentials (IRSA and role profiles) |
| [`AWSSDK.SSO`](https://www.nuget.org/packages/AWSSDK.SSO)                                                                                       | 4.x     | Single sign-on (SSO) credentials         |
| [`AWSSDK.SSOOIDC`](https://www.nuget.org/packages/AWSSDK.SSOOIDC)                                                                               | 4.x     | Single sign-on (SSO) token               |
| [`Microsoft.Extensions.DependencyInjection.Abstractions`](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection.Abstractions) | 10.x    | Container registration                   |

---

## ⚠️ Error Codes and Solutions

The common errors are in the
[`Tooark.Secrets` README](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Secrets/README.md#️-error-codes-and-solutions).
A failure to load the source arrives as `Secrets.LoadFailed;AWS`, with the AWS error in `InnerException`.

| Message                                         | Description                                                                                | Solution                                                         |
| ----------------------------------------------- | ------------------------------------------------------------------------------------------ | ---------------------------------------------------------------- |
| `Options.Secrets.Aws.ServiceUrlInvalid;{value}` | `ServiceUrl` is not an absolute `http` or `https` URL                                      | Use the full address, such as `http://localhost:4566`            |
| `Options.Secrets.Aws.RegionInvalid;{value}`     | Region outside the AWS format, or, with `ServiceUrl`, one that does not fit in a host name | Use the `us-east-1` format, or a value of the compatible service |
| `Options.Secrets.Aws.ProfileNotFound;{profile}` | `Profile` does not exist in the AWS files                                                  | Check the name in `~/.aws/config` and `AWS_CONFIG_FILE`          |
| `Options.Secrets.Aws.ProfileInvalid;{profile}`  | The profile does not form a credential (a role without a source profile, for example)      | Fix the profile; the SDK message is in the inner exception       |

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
