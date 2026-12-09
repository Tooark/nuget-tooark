# Tooark.Storage.Aws

[`Tooark.Storage`](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.Storage) provider on **Amazon S3** and
services compatible with the S3 API, such as MinIO, LocalStack and Cloudflare R2. It implements `IStorageService`
with upload (multipart for large content), streaming download, delete, metadata and **presigned URLs** for reading and
writing, and `IDirectUploadService` with **direct upload from the browser in parts** and **presigned POST forms** with
size and type limits.

The contract, the common options and the shared errors are in the
[`Tooark.Storage` README](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage/README.md). This README covers
what is specific to AWS.

📖 **Docs:** [Tooark.Storage.Aws on the site](https://tooark.com/nuget-tooark/packages/tooark.storage.aws.html) · [All packages](https://tooark.com/nuget-tooark/) · [API reference](https://tooark.com/nuget-tooark/api/index.html)

🌍 **Languages:** 🇺🇸 **English (this file)** · [🇧🇷 Português](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage.Aws/README.pt-BR.md)

---

## 📑 Contents

- [Installation](#-installation)
- [Configuration](#️-configuration)
- [Credentials](#-credentials)
- [Compatible services](#-compatible-services)
- [Behavior on S3](#-behavior-on-s3)
- [Direct upload and CORS](#-direct-upload-and-cors)
- [Dependencies](#-dependencies)
- [Best Practices](#-best-practices)
- [Error Codes and Solutions](#️-error-codes-and-solutions)
- [Contributing](#-contributing)
- [Help & Security](#-help--security)
- [Support](#-support)
- [License](#-license)

---

## 🔧 Installation

```bash
dotnet add package Tooark.Storage.Aws
```

---

## ⚙️ Configuration

### appsettings.json

```json
{
  "Storage": {
    "Bucket": "my-application-files",
    "Region": "sa-east-1",
    "SignedUrlExpirationMinutes": 15
  }
}
```

### Program.cs

```csharp
using Tooark.Storage.Aws.Injections;

builder.Services.AddTooarkStorageAws(builder.Configuration);

// With an adjustment in code, applied on top of the section
builder.Services.AddTooarkStorageAws(builder.Configuration, options => options.Bucket = "another-bucket");
```

The section is read at registration with the [strict
configuration](https://github.com/Tooark/nuget-tooark/blob/main/README.md#️-strict-configuration): an unknown key
fails there. The values and the profile are checked when the application starts (`ValidateOnStart`), with the final
options: the section, the `Action` and any `services.Configure<AwsStorageOptions>` or `PostConfigure` of the
application. An incomplete configuration or a profile that does not exist keeps the host from starting; without a
host, as in a console application that builds the `ServiceProvider` itself, the failure comes on the first injection
of the service. To get the failure right after building the container, call
`provider.GetService<IStartupValidator>()?.Validate()`. On 5.0.0 the values were checked at registration, from the
section and the `Action` only, and the client came from those options: keys given in a separate `Configure` were
ignored without an error, and a `SecretKey` given apart, with the `AccessKey` in the section, failed the registration.

The S3 client is built from the final options and registered as `IAmazonS3`, with one instance for the whole
application, and serves `IStorageService` and `IDirectUploadService`. Only the first registration counts: a second
call checks its own section and does not replace the options or the client.

### Where the options come from

The options add up from three places and are checked together when the application starts. The value checked at start
holds until the application restarts: a configuration reload after the start, such as an `appsettings.json` edited
while the application runs, reaches neither the options, not even through `IOptionsMonitor<T>`, nor the services, is
not checked and does not bring down the application.

**1. The section** (`appsettings.json`, the environment variables `Storage__AccessKey` and `Storage__SecretKey`, or a
secret store loaded into the configuration):

```csharp
builder.Services.AddTooarkStorageAws(builder.Configuration);
```

**2. The registration's `Action`**, which runs after the section is read:

```csharp
builder.Services.AddTooarkStorageAws(builder.Configuration, options => options.Region = "sa-east-1");
```

**3. A separate `services.Configure` or `PostConfigure`**:

```csharp
using Tooark.Storage.Aws.Options;

builder.Services.AddTooarkStorageAws(builder.Configuration);

// secretStore: the application's client for its secret store
builder.Services.PostConfigure<AwsStorageOptions>(options =>
{
    options.AccessKey = secretStore.Get("s3-access-key");
    options.SecretKey = secretStore.Get("s3-secret-key");
});
```

A `services.Configure` registered before `AddTooarkStorageAws` runs before the section is read: a key that is also in
the section keeps the section's value. A `Configure` registered after it and a `PostConfigure` apply on top of it.

### `AwsStorageOptions` properties

Besides the
[common options](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage/README.md#storageoptions-properties)
(`Bucket`, `SignedUrlExpirationMinutes` and the upload ones, such as `UploadPartSizeMegabytes`):

| Property         | Type    | Default | What it is for                                                                         |
| ---------------- | ------- | ------- | -------------------------------------------------------------------------------------- |
| `Region`         | string? | `null`  | Bucket region, such as `sa-east-1`; without it, the one from the environment applies   |
| `AccessKey`      | string? | `null`  | Access key; without it and `SecretKey`, the credentials come from the AWS chain        |
| `SecretKey`      | string? | `null`  | Secret key paired with `AccessKey`                                                     |
| `SessionToken`   | string? | `null`  | Session token of a temporary credential, together with both keys                       |
| `Profile`        | string? | `null`  | AWS profile the credentials come from, such as `dev-sso`; for SSO login in development |
| `ServiceUrl`     | string? | `null`  | Address of an S3-compatible service (MinIO, LocalStack, Cloudflare R2)                 |
| `ForcePathStyle` | bool    | `false` | Bucket in the URL path (`host/bucket/key`) instead of the subdomain                    |

- **`Region`**: without `ServiceUrl`, sets the AWS region the requests go to and the region that requests and signed
  URLs are signed with. Without a value, the region comes from the environment: the `AWS_REGION` variable, the AWS
  profile in use or the EC2 instance metadata. With `ServiceUrl`, it only applies to the signature: set the region the
  compatible service checks. With `Profile` and no `Region` or `ServiceUrl`, the profile's region applies. A value outside the AWS
  format (`us-east-1`, `sa-east-1`) stops the application from starting, with
  `Options.Storage.Aws.RegionInvalid;{value}`; with `ServiceUrl`, the service's own values, such as `auto` on
  Cloudflare R2, are accepted.
- **`AccessKey`** and **`SecretKey`**: with both, the client uses only them, and the environment's credential chain is
  not consulted (see [Credentials](#-credentials)). Only one of them stops the application from starting, with
  `Options.Storage.Aws.CredentialsIncomplete`. A long-term key does not expire and AWS does not rotate it: keep it in a
  secrets store or an environment variable.
- **`SessionToken`**: makes both keys count as a temporary credential (the ones from an `AssumeRole`, for example).
  Without both keys, it stops the application from starting. It is not renewed: when the session expires, operations
  start failing and the URLs signed with it stop working, even before the requested expiration.
- **`Profile`**: the credentials come only from this profile of the AWS files (`~/.aws/config` and
  `~/.aws/credentials`), and the chain is not consulted. It is the way to use single sign-on (SSO) in development,
  which the AWS SDK chain refuses (see [Credentials](#-credentials)); it also works for profiles with keys or a role,
  but not for those that ask for an MFA code. A profile that does not exist or does not form a credential stops the
  application from starting (`Options.Storage.Aws.ProfileNotFound`, `Options.Storage.Aws.ProfileInvalid`), and so does
  combining it with the keys (`Options.Storage.Aws.ProfileWithKeys`).
- **`ServiceUrl`**: requests and signed URLs use this address, usually with `ForcePathStyle` set to `true`. It must be
  an absolute `http` or `https` URL; any other value stops the application from starting, with
  `Options.Storage.Aws.ServiceUrlInvalid;{value}`. See [Compatible services](#-compatible-services).
- **`ForcePathStyle`**: applies to requests and signed URLs. With the `files` bucket on a MinIO at
  `http://localhost:9000`, the URL is `http://localhost:9000/files/key` with `true` and
  `http://files.localhost:9000/key` with `false`, which only works if that name resolves in DNS.

---

## 🔑 Credentials

Without `AccessKey`, `SecretKey` and `Profile`, the credentials come from the **AWS credential chain**, in this order:
the `AWS_ACCESS_KEY_ID` and `AWS_SECRET_ACCESS_KEY` variables, EKS web identity (IRSA), the AWS profile in use
(`~/.aws/credentials` or `~/.aws/config`), the container credentials (ECS task role or EKS Pod Identity) and the EC2
instance profile. **It is the recommended path in production**: no key stays in the configuration, and the role's
temporary credential is renewed without intervention.

The package already brings the credential packages that the AWS SDK loads at runtime: `AWSSDK.SecurityToken`, used by
EKS web identity (IRSA) and by profiles that assume a role (`role_arn`), and `AWSSDK.SSO` and `AWSSDK.SSOOIDC`, used by
an SSO profile set in `Profile`. None of them needs an extra package in the application.

**Single sign-on (SSO) in development.** The AWS SDK credential chain refuses SSO profiles (`The profile [...] is an
SSO profile. This type of profile is not allowed here`), with or without the packages, including through
`AWS_PROFILE`. To use an SSO profile, set `Profile`: the credentials then come only from it, with the token that
`aws sso login` caches. With the token expired, the first call fails with `No valid SSO Token could be found` until a
new login.

```json
// appsettings.Development.json
{
  "Storage": { "Bucket": "my-bucket", "Profile": "dev-sso" }
}
```

With the keys in the options, they take precedence. One key without the other in the final options keeps the
application from starting: silently falling back to the default chain would make the application use another identity.

The identity needs `s3:PutObject`, `s3:GetObject` and `s3:DeleteObject` on the bucket objects, and `s3:ListBucket` on
the bucket. Large uploads and the direct upload also need `s3:AbortMultipartUpload` and `s3:ListMultipartUploadParts` on
the objects: the first discards a failed or abandoned multipart, the second lets the completion check the parts S3
received. Without `s3:ListBucket`, S3 answers 403, not 404, for an object that does not exist: `ExistsAsync` throws
`Storage.AccessDenied` instead of returning `false`, and `DownloadAsync` throws the same error instead of
`Storage.ObjectNotFound`.

### Your own client

If the application registers its own `IAmazonS3` first, for example with `AddAWSService<IAmazonS3>()` from
`AWSSDK.Extensions.NETCore.Setup`, that one is used. In that case, `Region`, the credentials, `ServiceUrl` and
`ForcePathStyle` from the options do not apply; `Bucket`, `SignedUrlExpirationMinutes` and the upload options still
do. `UploadAsync` uses the AWS SDK transfer support, which reads the client's `Config`: a mocked `IAmazonS3` in the
application's tests needs `Config` set up (`new AmazonS3Config()`).

---

## 🔌 Compatible services

`ServiceUrl` points the client to another service with the S3 API. With it, the address defines the destination and
`Region` applies only to request signing. A local MinIO, for example:

```json
{
  "Storage": {
    "Bucket": "files",
    "ServiceUrl": "http://localhost:9000",
    "ForcePathStyle": true,
    "AccessKey": "minioadmin",
    "SecretKey": "minioadmin"
  }
}
```

Keep development keys in `appsettings.Development.json` or in the Secret Manager, never in the versioned
`appsettings.json`.

The direct upload in parts works on compatible services through `ServiceUrl` and `ForcePathStyle`: the part URLs and
the completion use the same address. The presigned POST form depends on the service: **Cloudflare R2 does not
support it** (it lists POST forms as unsupported in its presigned URL docs), so on R2 use the direct upload, whose size
check happens at completion; check the support of other services before relying on the form. The compatible service
also needs CORS for the page's origin, exposing the `ETag` header.

---

## 🪣 Behavior on S3

- **Streaming download** — `DownloadAsync` returns the S3 response stream, without loading the file into memory.
  Closing the stream releases the connection.
- **Delete with a query first** — S3 answers success when deleting an object that does not exist. To return `false`
  in that case, `DeleteAsync` queries the metadata first, which costs one more call.
- **Missing bucket in the metadata query** — the query response has no body, so `ExistsAsync`, `GetInfoAsync` and
  `DeleteAsync` (which queries first) cannot tell a missing bucket from a missing object: they give `false`, `null`
  and `false`. In the other operations, a missing bucket throws `Storage.BucketNotFound`.
- **Presigned URL with Signature V4** — up to 7 days. With temporary credentials (role), the URL stops working when the
  session expires, even before the requested expiration.
- **Upload in parts** — `UploadAsync` uses the AWS SDK transfer support (`TransferUtility`). Below
  `UploadPartSizeMegabytes` (16 MiB by default), the object goes in one `PutObject`; from it on, and always when the
  stream is not seekable, it goes in multipart with parts of that size, and the SDK aborts the multipart when the
  upload fails. A seekable stream is sent from the start and read part by part, and its size comes back in `Size`; a
  non-seekable one holds one part in memory, tops out at part size × 10,000, and comes back with `Size` null.
- **Caller's stream** — never closed by the service, not even by the SDK's multipart of a non-seekable stream, which
  closes the stream it receives: the service hands it a wrapper.
- **Cache-Control** — `UploadAsync` writes the options' `CacheControl`, and the direct upload and the form, the one of
  the call or of the options. Without one, S3 stores no `Cache-Control`, and browsers and CDNs apply their own rules.

---

## 📤 Direct upload and CORS

### Parts mode

`StartUploadAsync` creates a multipart upload with the content type and the `Cache-Control` of the request and signs,
locally, one `UploadPart` URL per part (`PUT`, with `uploadId` and `partNumber` in the signature). The session comes
in `Parts` mode, with the URL, the offset and the size of each part.

- **Part size** — `UploadPartSizeMegabytes`, grown in whole MiB when the file would go past S3's 10,000 parts. S3
  accepts parts from 5 MiB to 5 GiB, except the last, which can be smaller.
- **URL expiration** — `UploadSessionExpirationMinutes` (60 by default) or the request's `Expiration`: the browser
  must send every part before `ExpiresAt`. With temporary credentials (a role), the URLs stop working when the session
  of the credential expires, even before that.
- **Completion** — `CompleteUploadAsync` lists the parts S3 received (`ListParts`, all pages) and checks that each part
  informed exists with the same ETag and that the sizes add up to the recorded size. The part URLs do not bound the
  size of each part, so this check is what stops a larger object: fewer bytes throw `Storage.UploadIncomplete`, more
  bytes `Storage.UploadSizeMismatch`, and a part not received `Storage.UploadPartsInvalid`, all without completing.
  Then it joins the parts, in order, and returns the object's data.
- **Abort** — `AbortUploadAsync` discards the multipart and the parts already sent, which S3 bills until then. An
  upload already completed or aborted returns `false`. Opening the session also aborts the multipart if signing
  fails.

### Bucket CORS

The browser sends the parts with `PUT` from another origin and must read the `ETag` of each response, which S3 only
exposes with `ExposeHeaders`. The form needs `POST`, and the write URL, `PUT`:

```json
[
  {
    "AllowedOrigins": ["https://app.example.com"],
    "AllowedMethods": ["GET", "PUT", "POST"],
    "AllowedHeaders": ["*"],
    "ExposeHeaders": ["ETag"],
    "MaxAgeSeconds": 3000
  }
]
```

```bash
aws s3api put-bucket-cors --bucket my-application-files --cors-configuration '{"CORSRules": [ ... ]}'
```

### Abandoned uploads

An upload the browser never finishes keeps its parts billed until it is aborted. Besides calling `AbortUploadAsync`,
add a lifecycle rule that aborts incomplete multipart uploads after a few days:

```json
{
  "Rules": [
    {
      "ID": "abort-incomplete-multipart",
      "Status": "Enabled",
      "Filter": {},
      "AbortIncompleteMultipartUpload": { "DaysAfterInitiation": 2 }
    }
  ]
}
```

### Presigned POST form

`CreateUploadFormAsync` uses the AWS SDK presigned POST, signed locally with Signature V4. The policy fixes the bucket,
the key, the `Content-Type` and the `Cache-Control` (exact match) and the size (`content-length-range` from 1 byte to
`MaxSize`). S3 accepts a POST of up to 5 GiB: a larger `MaxSize` is reduced to 5 GiB, and `UploadFormDto.MaxSize`
shows the value signed. On success, S3 answers `204 No Content`.

---

## 📋 Dependencies

| Package                                                                                                                                         | Version | Description                              |
| ----------------------------------------------------------------------------------------------------------------------------------------------- | ------- | ---------------------------------------- |
| [`Tooark.Storage`](https://www.nuget.org/packages/Tooark.Storage)                                                                               | 5.x     | Contract and common validations          |
| [`AWSSDK.S3`](https://www.nuget.org/packages/AWSSDK.S3)                                                                                         | 4.x     | Amazon S3 client                         |
| [`AWSSDK.SecurityToken`](https://www.nuget.org/packages/AWSSDK.SecurityToken)                                                                   | 4.x     | STS credentials (IRSA and role profiles) |
| [`AWSSDK.SSO`](https://www.nuget.org/packages/AWSSDK.SSO)                                                                                       | 4.x     | Single sign-on (SSO) credentials         |
| [`AWSSDK.SSOOIDC`](https://www.nuget.org/packages/AWSSDK.SSOOIDC)                                                                               | 4.x     | Single sign-on (SSO) token               |
| [`Microsoft.Extensions.Options.ConfigurationExtensions`](https://www.nuget.org/packages/Microsoft.Extensions.Options.ConfigurationExtensions)   | 10.x    | Reading the options from configuration   |
| [`Microsoft.Extensions.DependencyInjection.Abstractions`](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection.Abstractions) | 10.x    | Container registration                   |

---

## 🎯 Best Practices

1. **Role instead of keys** — on ECS, EKS or EC2, leave `AccessKey` and `SecretKey` empty and grant the permission to
   the role.
2. **Permission only on the application's bucket** — scope the policy to the bucket ARN, not `s3:*` on `*`.
3. **Private bucket** — keep Block Public Access on and deliver the files through presigned URLs.
4. **CORS for direct upload** — the write URL, the form and the parts only work in the browser with a bucket CORS
   rule for the page's origin; the direct upload also needs `ExposeHeaders: ["ETag"]`.
5. **Lifecycle rule for multipart** — abort incomplete multipart uploads after a few days, so an abandoned upload is
   not billed forever.

---

## ⚠️ Error Codes and Solutions

The configuration errors are `InternalServerErrorException` thrown **when the application starts**, with the final
options, or, without a host, on the first injection of the service; an unknown key in the section fails at
registration (`AddTooarkStorageAws`). The operation errors are in the
[`Tooark.Storage` README](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage/README.md#️-error-codes-and-solutions).

| Message                                         | Description                                                                                | Solution                                                                         |
| ----------------------------------------------- | ------------------------------------------------------------------------------------------ | -------------------------------------------------------------------------------- |
| `Options.Storage.Aws.CredentialsIncomplete`     | Only one of the keys, or a session token without the keys                                  | Provide both keys, or neither to use the default chain                           |
| `Options.Storage.Aws.ServiceUrlInvalid;{value}` | `ServiceUrl` is not an absolute `http` or `https` URL                                      | Use the full address, such as `http://localhost:9000`                            |
| `Options.Storage.Aws.RegionInvalid;{value}`     | Region outside the AWS format, or, with `ServiceUrl`, one that does not fit in a host name | Use the `us-east-1` format, or a value of the compatible service, such as `auto` |
| `Options.Storage.Aws.ProfileNotFound;{profile}` | `Profile` does not exist in the AWS files                                                  | Check the name in `~/.aws/config` and `AWS_CONFIG_FILE`                          |
| `Options.Storage.Aws.ProfileInvalid;{profile}`  | The profile does not form a credential (a role without a source profile, for example)      | Fix the profile; the SDK message is in the inner exception                       |
| `Options.Storage.Aws.ProfileWithKeys`           | `Profile` together with `AccessKey`/`SecretKey`                                            | Use one of them                                                                  |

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
