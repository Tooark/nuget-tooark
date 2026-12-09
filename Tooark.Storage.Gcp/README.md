# Tooark.Storage.Gcp

[`Tooark.Storage`](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.Storage) provider on **Google Cloud
Storage**. It implements `IStorageService` with upload in chunks, streaming download, delete, metadata and **V4 signed
URLs** for reading and writing, and `IDirectUploadService` with **resumable sessions for direct upload from the
browser** and **V4 POST forms** with size and type limits.

The contract, the common options and the shared errors are in the
[`Tooark.Storage` README](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage/README.md). This README covers
what is specific to Google Cloud.

📖 **Docs:** [Tooark.Storage.Gcp on the site](https://tooark.com/nuget-tooark/packages/tooark.storage.gcp.html) · [All packages](https://tooark.com/nuget-tooark/) · [API reference](https://tooark.com/nuget-tooark/api/index.html)

🌍 **Languages:** 🇺🇸 **English (this file)** · [🇧🇷 Português](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage.Gcp/README.pt-BR.md)

---

## 📑 Contents

- [Installation](#-installation)
- [Configuration](#️-configuration)
- [Credentials and URL signing](#-credentials-and-url-signing)
- [Behavior on Google Cloud Storage](#-behavior-on-google-cloud-storage)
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
dotnet add package Tooark.Storage.Gcp
```

---

## ⚙️ Configuration

### appsettings.json

On Cloud Run, GKE or Compute Engine, the bucket is enough: the credential comes from the environment's service
account.

```json
{
  "Storage": {
    "Bucket": "my-application-files",
    "SignedUrlExpirationMinutes": 15
  }
}
```

### Program.cs

```csharp
using Tooark.Storage.Gcp.Injections;

builder.Services.AddTooarkStorageGcp(builder.Configuration);

// With an adjustment in code, applied on top of the section
builder.Services.AddTooarkStorageGcp(builder.Configuration, options => options.Bucket = "another-bucket");
```

The section is read at registration with the [strict
configuration](https://github.com/Tooark/nuget-tooark/blob/main/README.md#️-strict-configuration): an unknown key
fails there. The values are checked when the application starts (`ValidateOnStart`), with the final options: the
section, the `Action` and any `services.Configure<GcpStorageOptions>` or `PostConfigure` of the application. An
invalid value keeps the host from starting; without a host, as in a console application that builds the
`ServiceProvider` itself, the failure comes on the first injection of the service. To get the failure right after
building the container, call `provider.GetService<IStartupValidator>()?.Validate()`. On 5.0.0 the values were checked
at registration, from the section and the `Action` only, and the credential came from those options: a key given in a
separate `Configure` was ignored without an error.

The credential is loaded from the final options on first use, and the client is registered as `StorageClient`, with
one instance for the whole application. A load that fails is not kept: the next use tries again, so a key file that
was not ready yet or an environment credential that was unavailable does not require a restart. Only the first
registration counts: a second call checks its own section and does not replace the options, the credential or the
client.

### Where the options come from

The options add up from three places and are checked together when the application starts. The value checked at start
holds until the application restarts: a configuration reload after the start, such as an `appsettings.json` edited
while the application runs, reaches neither the options, not even through `IOptionsMonitor<T>`, nor the services, is
not checked and does not bring down the application.

**1. The section** (`appsettings.json`, the environment variable `Storage__CredentialsJson`, or a secret store loaded
into the configuration):

```csharp
builder.Services.AddTooarkStorageGcp(builder.Configuration);
```

**2. The registration's `Action`**, which runs after the section is read:

```csharp
builder.Services.AddTooarkStorageGcp(builder.Configuration,
    options => options.CredentialsPath = "/var/secrets/gcs/key.json");
```

**3. A separate `services.Configure` or `PostConfigure`**:

```csharp
using Tooark.Storage.Gcp.Options;

builder.Services.AddTooarkStorageGcp(builder.Configuration);

// secretStore: the application's client for its secret store
builder.Services.PostConfigure<GcpStorageOptions>(options => options.CredentialsJson = secretStore.Get("gcs-key"));
```

A `services.Configure` registered before `AddTooarkStorageGcp` runs before the section is read: a key that is also in
the section keeps the section's value. A `Configure` registered after it and a `PostConfigure` apply on top of it.

### `GcpStorageOptions` properties

Besides the
[common options](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage/README.md#storageoptions-properties)
(`Bucket`, `SignedUrlExpirationMinutes` and the upload ones, such as `UploadPartSizeMegabytes`):

| Property          | Type    | Default | What it is for                                                                                |
| ----------------- | ------- | ------- | --------------------------------------------------------------------------------------------- |
| `CredentialsJson` | string? | `null`  | Content, as JSON, of a service account key, for a secrets store that delivers the key as text |
| `CredentialsPath` | string? | `null`  | Path of the file with a service account key                                                   |

Provide one of them, or neither to use Application Default Credentials. Both together stop the application from
starting, with `Options.Storage.Gcp.CredentialsAmbiguous`.

- **`CredentialsJson`**: with it, operations use that service account and URLs are signed locally, with the private
  key. The content is only read on the storage's first use: malformed JSON or another credential type does not stop
  the application from starting, and the first use throws `Options.Storage.Gcp.CredentialsInvalid`.
- **`CredentialsPath`**: for a key delivered as a file, such as a secret volume mounted in the container; it has the
  same effect as `CredentialsJson`. The file must exist when the application starts, otherwise it does not start, with
  `Options.Storage.Gcp.CredentialsNotFound;{path}`; a relative path starts from the process working directory. The
  content is read on first use and kept: a file replaced after that only applies after the application restarts.

---

## 🔑 Credentials and URL signing

Without `CredentialsJson` and `CredentialsPath`, the credential comes from **Application Default Credentials** (ADC):
the `GOOGLE_APPLICATION_CREDENTIALS` variable, `gcloud auth application-default login` or the Cloud Run, GKE or
Compute Engine service account. **It is the recommended path in production**: no key stays in the configuration.

With `CredentialsJson` or `CredentialsPath`, **only a service account key** is accepted. Loading any credential type
from external JSON is what Google advises against, because the JSON can point to another token source.

URL signing depends on the credential:

| Credential                                       | Signs URLs?                                                                             |
| ------------------------------------------------ | --------------------------------------------------------------------------------------- |
| Service account key (`CredentialsJson`/`Path`)   | Yes, locally, with the private key                                                      |
| Cloud Run, GKE or Compute Engine service account | Yes, through the IAM Credentials API (`signBlob`)                                       |
| `gcloud auth application-default login` (user)   | No: `GetSignedUrlAsync` throws `Storage.SigningNotSupported`; the other operations work |

The upload form (`CreateUploadFormAsync`) is signed like the URLs and needs the same credential. The direct upload
session does not: the server opens it with an ordinary write.

To sign with the environment's service account, it needs the **Service Account Token Creator** role
(`roles/iam.serviceAccountTokenCreator`) on itself, and the IAM Service Account Credentials API must be enabled in the
project. Without them, the credential is created but Google refuses the signature when it is requested, and the call
fails with `Storage.SigningNotSupported`, like a credential that cannot sign at all.

The identity needs **Storage Object Admin** (`roles/storage.objectAdmin`) on the bucket, or the
`storage.objects.create`, `storage.objects.get` and `storage.objects.delete` permissions. Opening a direct upload
session needs `storage.objects.create` (and `storage.objects.delete` to replace an existing object), and its
completion, `storage.objects.get` (the session status query needs no permission: the session URI is the credential).

### Your own client

If the application registers its own `StorageClient` first, that one is used for the operations and for the direct
upload sessions, and the options' credential applies only to signing URLs and forms.

---

## 📁 Behavior on Google Cloud Storage

- **Streaming download** — the Google client writes the object to a destination stream; the service runs that download
  in the background over a pipe and returns the read side as soon as the first block (256 KiB) arrives, without
  holding the file in memory. The download only moves forward as the stream is read. A missing object or denied
  access comes from `DownloadAsync`; a failure after that, including Google's integrity check at the end of the
  content, comes from the read, as `Storage.DownloadFailed`. Closing the stream before the end cancels the download.
  The stream is not seekable and has no `Length`.
- **Delete in one call** — `DeleteAsync` returns `false` when the object did not exist, without a query first.
- **Missing bucket and object** — Google answers 404 for both, and only the message tells them apart. The service
  throws `Storage.BucketNotFound` for the bucket and treats the object as missing.
- **V4 signed URL** — up to 7 days, with the verb (`GET` or `PUT`) inside the signature: the read URL cannot be used to
  write.
- **Upload in chunks** — `UploadAsync` uses the Google client's resumable upload with chunks of
  `UploadPartSizeMegabytes` (16 MiB by default): up to that size, the content goes in one chunk; above it, in several,
  and each chunk stays in memory while it is sent. The caller's stream is not closed, a seekable one is sent from the
  start, and the size comes back in `Size`, as reported by Google.
- **Cache-Control** — `UploadAsync` writes the options' `CacheControl`, and the direct upload and the form, the one of
  the call or of the options. Without one, Google applies its own rule: according to its metadata docs, a publicly
  readable object without `Cache-Control` is served with `public, max-age=3600`.

---

## 📤 Direct upload and CORS

### Resumable mode

`StartUploadAsync` opens a **resumable upload session from the server**, with the application's own credential,
declaring the exact size (`X-Upload-Content-Length`), the content type, the `Cache-Control` and the page's `Origin`.
The session comes in `Resumable` mode, with `SessionUri`, which is also the `UploadId`.

Why the server opens the session, instead of a URL signed with the `RESUMABLE` method that the browser would use to
open it:

- **Exact size** — Google refuses content of another length than the declared one, so the session cannot create an
  object larger than requested. A signed URL cannot carry `X-Upload-Content-Length`, which is not an `x-goog-` header.
- **Type and `Cache-Control` fixed** — they go in the object metadata of the session, not in the browser's request.
- **No signing permission** — opening the session is an ordinary write; it works even with the credential of
  `gcloud auth application-default login`, which does not sign.
- **CORS by origin** — the session URI belongs to the JSON API, which answers CORS by itself, without consulting the
  bucket configuration, but only to the `Origin` sent when the session was opened. Without `Origin`, Google adds no
  CORS headers, and only a client outside the browser uses the session.

The browser sends chunks of `PartSize` bytes (a whole number of MiB, so always a multiple of the 256 KiB Google
requires), in sequence, with `PUT` and `Content-Range: bytes {first}-{last}/{total}`. Each intermediate chunk is
answered with `308` and a `Range: bytes=0-{last persisted}` header: the next chunk starts after the persisted byte, not
after the bytes sent. The last chunk answers `200` or `201` and creates the object.

- **Resume** — after a network failure or a page reload, a `PUT` with an empty body and `Content-Range: bytes */{total}`
  returns `308` with the persisted `Range` (or none, when nothing was persisted), or `200`/`201` when the upload is
  already complete. Bytes sent again at a persisted offset are ignored by Google.
- **Lifetime** — the session lasts **one week**, a deadline set by Google; `UploadSessionExpirationMinutes` and the
  request's `Expiration` do not apply, and `ExpiresAt` shows the week. The session URI grants write access to the key
  without another credential: keep the `UploadId` as a secret and deliver it only over HTTPS.
- **Completion** — the last chunk has already created the object. `CompleteUploadAsync` takes no parts: it asks the
  session itself whether it finished, with the same empty `PUT` and `Content-Range: bytes */*`, so the object checked
  is the one this session created, never an older object at the same key. A session still waiting for content fails
  with `Storage.UploadIncomplete`; a cancelled or expired one, with `Storage.UploadNotFound`. The finished session
  answers with its object, which must have the recorded bucket and key (`Storage.UploadIdInvalid` otherwise) and size
  (`Storage.UploadSizeMismatch`). Then the object currently at the key must be the same generation: an object deleted
  or replaced after the upload fails with `Storage.UploadNotFound`. Calling the completion again for the same session
  returns the same object.
- **Abort** — `AbortUploadAsync` cancels the session with a `DELETE` to its URI (Google answers `499`); a session
  already finished, cancelled or expired returns `false`. The `DELETE` and the completion only accept an `UploadId` on
  the same scheme, host and port as the Google client and on the upload path of the bucket of the call
  (`/upload/storage/v1/b/{bucket}/o`), with a real `upload_id` parameter: the client's credential never goes to an
  address chosen by someone else nor reaches another object of the host (`Storage.UploadIdInvalid`). The session URI
  does not always carry the key; when it does (`name`), it must be the key of the call. The URI itself is the
  credential of the session at Google, which cancels it for whoever holds it.

### Bucket CORS

The session URI does not need the bucket CORS. The **upload form** and the **write URL** go to the XML API, which only
answers CORS according to the bucket configuration:

```json
[
  {
    "origin": ["https://app.example.com"],
    "method": ["GET", "PUT", "POST"],
    "responseHeader": ["Content-Type"],
    "maxAgeSeconds": 3600
  }
]
```

```bash
gcloud storage buckets update gs://my-application-files --cors-file=cors.json
```

### Signed POST form

`CreateUploadFormAsync` signs a V4 POST policy (`UrlSigner.PostPolicy`) that fixes the bucket, the key, the
`content-type` and the `cache-control` (exact match) and the size (`content-length-range` from 1 byte to `MaxSize`).
The signature depends on the credential, as for signed URLs: without one that signs, the form throws
`Storage.SigningNotSupported`. Google names the fields in lowercase (`content-type`); the browser sends them as they
come, and the file goes last.

---

## 📋 Dependencies

| Package                                                                                                                                         | Version | Description                            |
| ----------------------------------------------------------------------------------------------------------------------------------------------- | ------- | -------------------------------------- |
| [`Tooark.Storage`](https://www.nuget.org/packages/Tooark.Storage)                                                                               | 5.x     | Contract and common validations        |
| [`Google.Cloud.Storage.V1`](https://www.nuget.org/packages/Google.Cloud.Storage.V1)                                                             | 5.x     | Google Cloud Storage client            |
| [`Microsoft.Extensions.Options.ConfigurationExtensions`](https://www.nuget.org/packages/Microsoft.Extensions.Options.ConfigurationExtensions)   | 10.x    | Reading the options from configuration |
| [`Microsoft.Extensions.DependencyInjection.Abstractions`](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection.Abstractions) | 10.x    | Container registration                 |

---

## 🎯 Best Practices

1. **Environment service account instead of a key** — on Cloud Run and GKE, leave the credentials empty and grant the
   roles to the application's service account.
2. **Key in a vault, never in the repository** — when you need a key, deliver the JSON from Secret Manager into
   `CredentialsJson` (`Storage__CredentialsJson`).
3. **Uniform bucket-level access** — control access through the bucket's IAM, not object ACLs.
4. **CORS for direct upload** — the write URL and the form only work in the browser with a bucket CORS configuration
   for the page's origin; the direct upload session needs the page's `Origin` in `DirectUploadRequest.Origin`.

---

## ⚠️ Error Codes and Solutions

The configuration errors are `InternalServerErrorException`. Option errors come **when the application starts**, with
the final options, or, without a host, on the first injection of the service; an unknown key in the section, at
registration (`AddTooarkStorageGcp`); credential errors come **on first use**, when it is loaded. The common operation
errors are in
the [`Tooark.Storage` README](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage/README.md#️-error-codes-and-solutions).

| Message                                          | When         | Description                                                                     | Solution                                                         |
| ------------------------------------------------ | ------------ | ------------------------------------------------------------------------------- | ---------------------------------------------------------------- |
| `Options.Storage.Gcp.CredentialsAmbiguous`       | Start        | `CredentialsJson` and `CredentialsPath` together                                | Provide only one of them                                         |
| `Options.Storage.Gcp.CredentialsNotFound;{path}` | Start        | The `CredentialsPath` file does not exist                                       | Check the path and the mounted volume                            |
| `Options.Storage.Gcp.CredentialsInvalid`         | First use    | The JSON is not a valid service account key                                     | Use the JSON key generated for the service account               |
| `Options.Storage.Gcp.CredentialsUnavailable`     | First use    | No key in the options and no ADC in the environment                             | Provide the key or configure Application Default Credentials     |
| `Storage.SigningNotSupported`                    | Signing      | The credential cannot sign (a user credential), or Google refused the signature | Use a service account key or grant Service Account Token Creator |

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
