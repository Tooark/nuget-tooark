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

### `AwsSecretsOptions` properties

Besides the [common options](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Secrets/README.md#secretsoptions-properties):

| Property         | Type    | Default | What it is for                                                                                                    |
| ---------------- | ------- | ------- | ----------------------------------------------------------------------------------------------------------------- |
| `Region`         | string? | `null`  | Secrets Manager and Parameter Store region, such as `sa-east-1`; without it, the one from the environment applies |
| `ServiceUrl`     | string? | `null`  | Address of a compatible service, such as LocalStack                                                               |
| `SecretsPrefix`  | string? | `null`  | Name prefix of the Secrets Manager secrets loaded into configuration, such as `arkuest/prod`                      |
| `ParametersPath` | string? | `null`  | Path of the Parameter Store parameters loaded into configuration, such as `/arkuest/prod`                         |

- **`Region`**: secrets and parameters are read only from this region, by the configuration source and by
  `ISecretService`. Without a value, the region comes from the environment: the `AWS_REGION` variable, the AWS
  profile in use or the EC2 instance metadata. With `ServiceUrl`, it only applies to signing the requests.
- **`ServiceUrl`**: both services are called at this address, by the source and by `ISecretService`. It must be an
  absolute `http` or `https` URL; any other value stops the application from starting, with
  `Options.Secrets.Aws.ServiceUrlInvalid;{value}`.
- **`SecretsPrefix`**: each secret below the prefix becomes a key (`arkuest/prod/Storage/SecretKey` becomes
  `Storage:SecretKey`). The prefix respects the one-level boundary and is case-sensitive; the secret named exactly like
  the prefix only comes in with `ExpandJson`. Each secret found costs one read at startup, within `TimeoutSeconds`.
  Without a value, no secret is loaded. `ISecretService` does not use the prefix: it reads any name or ARN.
- **`ParametersPath`**: the path is read recursively (`/arkuest/prod/Storage/Bucket` becomes `Storage:Bucket`), and
  the leading slash is optional. `SecureString` parameters arrive decrypted. Without a value, no parameter is loaded.
  Parameters only come in through the configuration source.

Credentials always come from the **AWS credential chain**, in this order: the `AWS_ACCESS_KEY_ID` and
`AWS_SECRET_ACCESS_KEY` variables, EKS web identity (IRSA), the AWS profile in use (`~/.aws/credentials` or
`~/.aws/config`), the container credentials (ECS task role or EKS Pod Identity) and the EC2 instance profile. There is
no access key in the options: the store credential cannot come from the store.

**Packages the chain loads at runtime.** Three steps use an AWS SDK package that Tooark does not reference; the
application has to reference it, on the same AWS SDK line the package uses (4.0.x):

- EKS web identity (IRSA, variables `AWS_WEB_IDENTITY_TOKEN_FILE` and `AWS_ROLE_ARN`) and a profile that assumes a
  role (`role_arn`): `AWSSDK.SecurityToken`;
- a single sign-on (SSO) profile: `AWSSDK.SSO` and `AWSSDK.SSOOIDC`.

Without the package, the step is still chosen, and the first AWS call fails with `InvalidOperationException`
(`Assembly AWSSDK.SecurityToken could not be found or loaded`), without moving on to the next step. The ECS task role
and EKS Pod Identity use the container credentials and need no extra package.

```shell
dotnet add package AWSSDK.SecurityToken --version 4.0.*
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

| Package                                                                                                                                         | Version  | Description                    |
| ----------------------------------------------------------------------------------------------------------------------------------------------- | -------- | ------------------------------ |
| [`Tooark.Secrets`](https://www.nuget.org/packages/Tooark.Secrets)                                                                               | 4.x      | Model and configuration source |
| [`AWSSDK.SecretsManager`](https://www.nuget.org/packages/AWSSDK.SecretsManager)                                                                 | 4.x      | Secrets Manager client         |
| [`AWSSDK.SimpleSystemsManagement`](https://www.nuget.org/packages/AWSSDK.SimpleSystemsManagement)                                               | 4.x      | Parameter Store client         |
| [`Microsoft.Extensions.DependencyInjection.Abstractions`](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection.Abstractions) | 8.x/10.x | Container registration         |

---

## ⚠️ Error Codes and Solutions

The common errors are in the
[`Tooark.Secrets` README](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Secrets/README.md#️-error-codes-and-solutions).
A failure to load the source arrives as `Secrets.LoadFailed;AWS`, with the AWS error in `InnerException`.

| Message                                         | Description                                           | Solution                                              |
| ----------------------------------------------- | ----------------------------------------------------- | ----------------------------------------------------- |
| `Options.Secrets.Aws.ServiceUrlInvalid;{value}` | `ServiceUrl` is not an absolute `http` or `https` URL | Use the full address, such as `http://localhost:4566` |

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
