# Tooark.Storage

Library with the Tooark family's **cloud object storage** abstractions: the `IStorageService` contract (upload,
download, delete, metadata and signed URL), the `IDirectUploadService` contract (direct upload from the browser and
signed forms), the DTOs, the common options and the providers' base classes.
The package has **no cloud SDK**: each provider lives in its own package, and the application only loads the SDK of
the cloud it uses.

| Package                                                                                     | Provider                                                  | SDK                       |
| ------------------------------------------------------------------------------------------- | --------------------------------------------------------- | ------------------------- |
| [`Tooark.Storage.Aws`](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.Storage.Aws) | Amazon S3 and compatible services (MinIO, LocalStack, R2) | `AWSSDK.S3`               |
| [`Tooark.Storage.Gcp`](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.Storage.Gcp) | Google Cloud Storage                                      | `Google.Cloud.Storage.V1` |

Azure Blob Storage is planned as `Tooark.Storage.Azure`.

📖 **Docs:** [Tooark.Storage on the site](https://tooark.com/nuget-tooark/packages/tooark.storage.html) · [All packages](https://tooark.com/nuget-tooark/) · [API reference](https://tooark.com/nuget-tooark/api/index.html)

🌍 **Languages:** 🇺🇸 **English (this file)** · [🇧🇷 Português](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage/README.pt-BR.md)

---

## 📑 Contents

- [Overview](#-overview)
- [Installation](#-installation)
- [Configuration](#️-configuration)
- [Components](#-components)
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

- **One contract for any cloud** — the application code depends only on `IStorageService`. Switching from AWS to
  Google Cloud changes the registration in `Program.cs`, not the code that uploads and downloads files.
- **Large files with the same calls** — `UploadAsync` sends large content in parts (S3 multipart, Google Cloud
  resumable upload in chunks), and `DownloadAsync` streams on both providers, without loading the file into memory.
- **Direct upload from the browser, one backend** — `IDirectUploadService` opens an upload session and returns its
  mode: **Parts** on AWS, **Resumable** on Google Cloud. The backend code is the same on both; the front-end follows
  the mode.
- **Signed form with limits** — `CreateUploadFormAsync` generates a POST form in which the storage itself checks the
  key, the size, the content type and the `Cache-Control`.
- **Read and write signed URLs** — the read URL delivers a private file without exposing the bucket; the write URL
  lets the browser send the file straight to the storage, without going through the API.
- **Tooark errors** — a missing object is a `NotFoundException`; a missing bucket, denied access and provider
  failures are `InternalServerErrorException`, with the SDK exception kept in `InnerException`.
- **Validation before the provider** — a blank or too long key, a missing bucket, an expiration out of range, a size
  above the limit and an invalid content type are rejected before any call to the cloud.
- **One provider per application** — the options live in the `Storage` section, and each operation can point to
  another bucket.

---

## 🔧 Installation

Install the provider package, which brings this one:

```bash
dotnet add package Tooark.Storage.Aws
# or
dotnet add package Tooark.Storage.Gcp
```

The `Tooark` aggregator brings only this package, with the abstractions, and no provider: an application uses one
cloud, and it makes no sense to load both SDKs into every aggregator consumer.

---

## ⚙️ Configuration

### appsettings.json

The common options live in the `Storage` section, together with the provider's
([AWS](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage.Aws/README.md#️-configuration),
[Google Cloud](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage.Gcp/README.md#️-configuration)):

```json
{
  "Storage": {
    "Bucket": "my-application-files",
    "SignedUrlExpirationMinutes": 15,
    "UploadPartSizeMegabytes": 16,
    "MaxUploadSizeMegabytes": 5120,
    "UploadSessionExpirationMinutes": 60,
    "CacheControl": "private, max-age=31536000, immutable"
  }
}
```

### `StorageOptions` properties

| Property                         | Type    | Default | What it is for                                                                                            |
| -------------------------------- | ------- | ------- | --------------------------------------------------------------------------------------------------------- |
| `Bucket`                         | string? | `null`  | Bucket of the operations that do not provide one                                                          |
| `SignedUrlExpirationMinutes`     | int     | `5`     | Expiration of signed URLs and forms requested without one, from 1 to 10080 minutes (7 days)               |
| `UploadPartSizeMegabytes`        | int     | `16`    | Size of each part of a large upload, from the server or the browser, from 5 to 1024 MiB                   |
| `MaxUploadSizeMegabytes`         | int     | `5120`  | Largest file the browser can send through direct upload or the signed form, from 1 to 5242880 MiB (5 TiB) |
| `UploadSessionExpirationMinutes` | int     | `60`    | Expiration of the part URLs of a direct upload session requested without one, from 1 to 10080 minutes     |
| `CacheControl`                   | string? | `null`  | `Cache-Control` written on uploaded objects that do not bring their own                                   |

- **`Bucket`**: each operation accepts its own bucket, which applies instead of this one. With no bucket here or in the
  call, the operation throws `Storage.BucketNotConfigured`; a missing bucket does not stop the application from
  starting, and the bucket's existence is only checked by the operations.
- **`SignedUrlExpirationMinutes`**: applies to `GetSignedUrlAsync` called without `expiration` and to
  `CreateUploadFormAsync` called without `Expiration`. After that time, the storage rejects the URL and whoever
  received it needs a new one. A longer time gives a slow download or upload room to finish, and keeps the URL usable
  for longer if it leaks. The credential used to sign can end the URL earlier: on AWS, a URL signed with a temporary
  credential stops working when the session expires.
- **`UploadPartSizeMegabytes`**: in `UploadAsync`, content larger than this goes in parts (S3 multipart, Google Cloud
  resumable upload in chunks), and smaller content in one piece (a `PutObject` on S3, one chunk on Google Cloud); on
  S3, a non-seekable stream always goes in multipart. One whole part stays in memory while it is sent when the
  stream is not seekable (on S3) and always on Google Cloud: a larger value makes fewer requests and uses more memory
  per upload in progress. In direct uploads it is the part size on AWS and the chunk size on Google Cloud; on AWS it
  grows by itself when the file would go past S3's 10,000 parts. In a server upload of a stream with unknown length
  to S3, nothing grows by itself: the largest possible object is this value times 10,000 (156 GiB with the default).
  Being a whole number of MiB, it is always a multiple of 256 KiB, as Google Cloud requires of chunks. Outside 5 to
  1024, the application does not start, with `Options.Storage.UploadPartSizeInvalid;5;1024`.
- **`MaxUploadSizeMegabytes`**: the ceiling of `IDirectUploadService`. A session requested for a larger file, or a
  form with a maximum above it, is refused with `Storage.UploadSizeInvalid;{limit}`; each call declares the file size
  (session) or a smaller maximum (form). It does not apply to `UploadAsync`, where the content comes from the server
  itself. Outside 1 to 5242880, the application does not start, with `Options.Storage.MaxUploadSizeInvalid;5242880`.
- **`UploadSessionExpirationMinutes`**: on AWS, the expiration of each part URL: the browser must send every part
  before it, or the application aborts the upload and opens another. A longer time gives a large file on a
  slow connection room to finish, and keeps the URLs usable for longer if they leak. On Google Cloud it does not
  apply: the resumable session lasts one week, a deadline set by Google. Outside 1 to 10080, the application does not
  start, with `Options.Storage.UploadSessionExpirationInvalid;10080`.
- **`CacheControl`**: applies to `UploadAsync` and to direct uploads and forms requested without `CacheControl`. The
  storage returns it on every download, and browsers and CDNs decide by it how long to keep the file: a long time
  takes load off the storage, and an old copy keeps being served after the object changes at the same key. Without a
  value, the object has no `Cache-Control`, and caching follows whoever serves it (see the provider's README). An
  invalid value stops the application from starting, with `Options.Storage.CacheControlInvalid`. `UploadAsync` has no
  `Cache-Control` per call, to keep its contract unchanged: use this option, or the direct upload.

The section is read when the provider is registered, with Tooark's strict configuration, on by default: a key that the
provider in use does not know, such as `CredentialsJson` with the AWS provider, fails there. The values are checked
when the application starts, with the final options: the section, the registration's `Action` and any
`services.Configure<...>` or `PostConfigure` of the application, which can provide a credential read from a secret
store. A value outside its range stops the application from starting; without a host, the failure comes on the first
injection of the service. To get the failure right after building the container, call
`provider.GetService<IStartupValidator>()?.Validate()`. The provider's client is built from those same final options.

---

## 📦 Components

### `IStorageService`

Every operation accepts `bucket` (optional: without it, the options' bucket applies) and a `CancellationToken`.

| Method                                               | Returns             | Description                                                                                                    |
| ---------------------------------------------------- | ------------------- | -------------------------------------------------------------------------------------------------------------- |
| `UploadAsync(key, content, contentType?)`            | `StorageObjectDto`  | Sends the object, replacing whatever exists at the key; large content goes in parts. The stream is not closed  |
| `DownloadAsync(key)`                                 | `Stream`            | Streams the content; the caller closes the stream. A missing object throws `NotFoundException`                 |
| `DeleteAsync(key)`                                   | `bool`              | Deletes the object: true when deleted, false when it did not exist                                             |
| `ExistsAsync(key)`                                   | `bool`              | Tells whether the object exists                                                                                |
| `GetInfoAsync(key)`                                  | `StorageObjectDto?` | Object data without downloading the content; null when it does not exist                                       |
| `GetSignedUrlAsync(key, expiration?, access = Read)` | `Uri`               | Temporary URL to read (GET) or write (PUT) without credentials. Without `expiration`, the options' one applies |

`UploadAsync` sends a seekable stream whole: it goes back to the start before sending, whatever the position, and the
stream's position changes. A non-seekable stream is sent from where it is.

The signed URL is computed **locally**, without querying the storage: generating it does not check whether the object
exists.

### `IDirectUploadService`

Registered by `AddTooarkStorageAws` and `AddTooarkStorageGcp` next to `IStorageService`, with the same client and
options. It is a separate interface, so whoever already implements `IStorageService` does not break.

| Method                                             | Returns                  | Description                                                                                                                                                                                                                                                   |
| -------------------------------------------------- | ------------------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `StartUploadAsync(DirectUploadRequest)`            | `DirectUploadSessionDto` | Opens a session for the browser to send a large file; returns the mode, the URLs and the part size                                                                                                                                                            |
| `CompleteUploadAsync(DirectUploadCompleteRequest)` | `StorageObjectDto`       | **Parts**: checks the parts against what the storage received and joins them. **Resumable**: takes no parts; asks the session whether it finished and checks that the object it created has the recorded key and size and is still the current one at the key |
| `AbortUploadAsync(key, uploadId, bucket?)`         | `bool`                   | Discards the upload: true when aborted, false when it no longer existed                                                                                                                                                                                       |
| `CreateUploadFormAsync(UploadFormRequest)`         | `UploadFormDto`          | Signed POST form for a file that fits in one request, with key, size, type and `Cache-Control` checked by the storage                                                                                                                                         |

### `EDirectUploadMode`

| Mode        | Provider              | What the browser does                                                                                                                  |
| ----------- | --------------------- | -------------------------------------------------------------------------------------------------------------------------------------- |
| `Parts`     | AWS and S3-compatible | Sends each part with `PUT` to its own URL (in parallel, in any order), keeps the `ETag` of each response and returns numbers and ETags |
| `Resumable` | Google Cloud          | Sends chunks of `PartSize` bytes in sequence with `PUT` to `SessionUri`, with `Content-Range`; the last chunk creates the object       |

With `System.Text.Json`, the mode is written by name (`"Parts"`, `"Resumable"`), with or without a naming policy. An
enum converter registered in the serializer options applies instead, and another serializer follows its own rule.

### Direct upload DTOs

`DirectUploadRequest` (input of `StartUploadAsync`):

| Property       | Type        | Description                                                                                                        |
| -------------- | ----------- | ------------------------------------------------------------------------------------------------------------------ |
| `Key`          | `string`    | Key of the object the upload creates; generate it on the server                                                    |
| `Size`         | `long`      | Exact file size, from 1 byte to `MaxUploadSizeMegabytes`                                                           |
| `ContentType`  | `string`    | Content type written on the object; the browser does not choose it                                                 |
| `CacheControl` | `string?`   | `Cache-Control` of the object; without it, the options' one applies                                                |
| `Origin`       | `string?`   | Origin of the page, such as `https://app.example.com`; required for a browser on Google Cloud, only checked on AWS |
| `Expiration`   | `TimeSpan?` | Expiration of the part URLs (AWS); without it, `UploadSessionExpirationMinutes` applies                            |
| `Bucket`       | `string?`   | Bucket; without it, the options' one applies                                                                       |

`DirectUploadSessionDto` (what the API returns to the browser):

| Property      | Type                                 | Description                                                                                               |
| ------------- | ------------------------------------ | --------------------------------------------------------------------------------------------------------- |
| `Bucket`      | `string`                             | Bucket of the upload                                                                                      |
| `Key`         | `string`                             | Key of the object                                                                                         |
| `Mode`        | `EDirectUploadMode`                  | How the browser sends the file                                                                            |
| `UploadId`    | `string`                             | Identifier the application keeps to complete or abort; on Google Cloud, the session URI itself (a secret) |
| `Size`        | `long`                               | File size, as requested                                                                                   |
| `ContentType` | `string`                             | Content type written on the object                                                                        |
| `PartSize`    | `long`                               | Size of the parts (Parts) or of the chunks (Resumable, a multiple of 256 KiB)                             |
| `Parts`       | `IReadOnlyList<DirectUploadPartDto>` | One item per part, with `PartNumber`, `Offset`, `Size` and `Url`; empty in Resumable mode                 |
| `SessionUri`  | `Uri?`                               | URI of the resumable session; null in Parts mode                                                          |
| `ExpiresAt`   | `DateTimeOffset`                     | When the part URLs (Parts) or the session (Resumable, one week) stop working                              |

`DirectUploadCompleteRequest` takes `Key`, `UploadId`, `Size` (the one **the application recorded** when it opened
the session, not one sent by the browser), `Parts` (a list of `UploadedPartDto` with `PartNumber` and `ETag`;
required in Parts mode, ignored in Resumable mode) and `Bucket`.

`UploadFormRequest` takes `Key`, `ContentType` (the storage refuses another one), `MaxSize` (bytes; without it,
`MaxUploadSizeMegabytes` applies), `CacheControl`, `Expiration` (without it, `SignedUrlExpirationMinutes` applies)
and `Bucket`. `UploadFormDto` returns `Url`, `Fields` (sent as they are, before the file), `MaxSize` (it can be lower
than requested when the provider has a ceiling, such as the 5 GiB of an S3 POST) and `ExpiresAt`.

### `StorageObjectDto`

| Property       | Type              | Description                                                          |
| -------------- | ----------------- | -------------------------------------------------------------------- |
| `Bucket`       | `string`          | Object bucket                                                        |
| `Key`          | `string`          | Object key (name)                                                    |
| `Size`         | `long?`           | Size in bytes; null when uploading a non-seekable stream to S3       |
| `ContentType`  | `string?`         | Content type (MIME)                                                  |
| `ETag`         | `string?`         | Content version, without quotes; the format varies between providers |
| `LastModified` | `DateTimeOffset?` | Last modification date, when the provider reports it                 |

### `ESignedUrlAccess`

`Read` (default) generates a read URL (GET); `Write` generates a write URL (PUT).

### `StorageServiceBase` and `DirectUploadServiceBase`

Bases for a new provider. The public operations validate the arguments and resolve the bucket and the expiration; the
provider implements the protected `...CoreAsync` methods, which receive everything already resolved. In
`StorageServiceBase`, they are `UploadCoreAsync`, `DownloadCoreAsync`, `DeleteCoreAsync`, `GetInfoCoreAsync` and
`GetSignedUrlCoreAsync` (`ExistsAsync` comes from `GetInfoCoreAsync`); in `DirectUploadServiceBase`,
`StartUploadCoreAsync`, `CompleteUploadCoreAsync`, `AbortUploadCoreAsync` and `CreateUploadFormCoreAsync`.

`UploadAsync` rewinds a seekable stream before calling `UploadCoreAsync`, so the provider always sends the whole
content; a non-seekable stream goes as is.

The bases also give the provider what every provider needs from the options, as protected members:

- **`UploadPartSizeBytes`** (both bases): `UploadPartSizeMegabytes` in bytes, for the upload's parts and blocks.
- **`DefaultCacheControl`** (`StorageServiceBase`): the options' `CacheControl` without whitespace at the ends, or
  `null` when not configured, for the object sent by `UploadCoreAsync`.
- **`NormalizeETag`** (both bases): the provider's ETag without whitespace at the ends and without quotes, with the
  same rule in both.

| Validation                                                                      | Exception                      | Message                                    |
| ------------------------------------------------------------------------------- | ------------------------------ | ------------------------------------------ |
| Blank key                                                                       | `BadRequestException`          | `Storage.KeyRequired`                      |
| Key longer than 1024 UTF-8 bytes                                                | `BadRequestException`          | `Storage.KeyTooLong;1024`                  |
| No bucket provided nor configured                                               | `InternalServerErrorException` | `Storage.BucketNotConfigured`              |
| Expiration not positive or above 7 days                                         | `BadRequestException`          | `Storage.SignedUrlExpirationInvalid;10080` |
| Size below 1 byte or above `MaxUploadSizeMegabytes` (session, form, completion) | `BadRequestException`          | `Storage.UploadSizeInvalid;{limit}`        |
| Content type blank or not a concrete MIME type (`image/*` is refused)           | `BadRequestException`          | `Storage.ContentTypeInvalid`               |
| `Cache-Control` of the call invalid                                             | `BadRequestException`          | `Storage.CacheControlInvalid`              |
| Origin other than `http(s)://host[:port]` (blank counts as not provided)        | `BadRequestException`          | `Storage.UploadOriginInvalid`              |
| Blank upload identifier                                                         | `BadRequestException`          | `Storage.UploadIdInvalid`                  |
| Part with number below 1, blank ETag or repeated number                         | `BadRequestException`          | `Storage.UploadPartsInvalid`               |
| Form key with the `${filename}` variable                                        | `BadRequestException`          | `Storage.UploadFormKeyInvalid`             |

### Provider errors

| Situation                                                                                                     | Exception                      | Message                      |
| ------------------------------------------------------------------------------------------------------------- | ------------------------------ | ---------------------------- |
| Missing object                                                                                                | `NotFoundException`            | `Storage.ObjectNotFound`     |
| Missing bucket                                                                                                | `InternalServerErrorException` | `Storage.BucketNotFound`     |
| Access denied                                                                                                 | `InternalServerErrorException` | `Storage.AccessDenied`       |
| Any other provider failure                                                                                    | `InternalServerErrorException` | `Storage.OperationFailed`    |
| Completion before the storage received the whole content                                                      | `BadRequestException`          | `Storage.UploadIncomplete`   |
| A part not received or with another ETag                                                                      | `BadRequestException`          | `Storage.UploadPartsInvalid` |
| Received size different from the recorded one                                                                 | `BadRequestException`          | `Storage.UploadSizeMismatch` |
| Upload aborted or expired, already completed (AWS), or its object deleted or replaced after it (Google Cloud) | `NotFoundException`            | `Storage.UploadNotFound`     |
| Download stream failing after it started (Google Cloud)                                                       | `InternalServerErrorException` | `Storage.DownloadFailed`     |

A missing bucket and denied access are `InternalServerErrorException` because they point to the application's
configuration, not to a caller error. Cancellation still arrives as `OperationCanceledException`.

---

## 📝 Usage Examples

**The package does not check who owns the file.** The key is opaque, with no separation by user or by tenant:
`DownloadAsync` and `GetSignedUrlAsync` serve any key in the bucket. Authorization belongs to the application: keep the
key and the owner in the database, take the identifier of the record in the route, not the key, and check the access
before downloading or signing. In the examples, that record is `IFiles`:

```csharp
public interface IFiles
{
  // Saves the key with the current user and tenant, and returns the identifier
  Task<Guid> AddAsync(string key, CancellationToken cancellationToken);

  // Returns the key only when the current user may read the file; otherwise, null
  Task<string?> GetKeyAsync(Guid id, CancellationToken cancellationToken);
}
```

### Uploading a file received by the API

```csharp
using Microsoft.AspNetCore.Mvc;
using Tooark.Storage.Interfaces;
using Tooark.Utils;
using Tooark.Utils.Enums;

[ApiController]
[Route("documents")]
public sealed class DocumentController(IStorageService storage, IFiles files) : ControllerBase
{
  // The formats the application accepts
  private static readonly EFileFormat[] Formats = [EFileFormat.Pdf, EFileFormat.Jpeg, EFileFormat.Png];

  [HttpPost]
  public async Task<IActionResult> Upload(IFormFile file, CancellationToken cancellationToken)
  {
    await using var content = file.OpenReadStream();

    // The declared type and extension come from the user: what counts is the format recognized in the content
    var format = await FileSignature.DetectAsync(content, cancellationToken);

    if (!Formats.Contains(format))
    {
      return BadRequest();
    }

    // The key is generated on the server, not taken from the user's file name
    var key = $"documents/{Guid.NewGuid()}{FileSignature.GetExtension(format)}";
    var type = FileSignature.GetMimeType(format);
    var stored = await storage.UploadAsync(key, content, type, cancellationToken: cancellationToken);
    var id = await files.AddAsync(stored.Key, cancellationToken);

    return Ok(new { id, stored.Size });
  }
}
```

`FileSignature` comes from the
[`Tooark.Utils`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Utils/README.md#3-file-signature) package. It
recognizes the format by the start of the file and does not guarantee that the rest is safe: that is why the download
below delivers the file as an attachment.

### Large uploads from the server

The call does not change: above `UploadPartSizeMegabytes` (16 MiB by default), `UploadAsync` sends the content in
parts, and on S3 the multipart is aborted if the upload fails midway.

```csharp
await using var backup = File.OpenRead("/backups/2026-11-29.tar"); // 20 GB
await storage.UploadAsync("backups/2026-11-29.tar", backup, "application/x-tar", cancellationToken: cancellationToken);
```

Memory stays at one part per upload in progress on Google Cloud, and on S3 when the stream is not seekable; a seekable
stream on S3 is read part by part, without a buffer. A non-seekable stream to S3 tops out at part size × 10,000.

### Streaming download

Both providers return a stream that reads from the network as it is consumed. Close it (`await using`, or return it
with `File(...)`, which closes it at the end of the response) to release the connection; on Google Cloud, closing it
before the end cancels the download.

```csharp
[HttpGet("{id:guid}/content")]
public async Task<IActionResult> Download(Guid id, CancellationToken cancellationToken)
{
  // The key comes from the application's record, which checks the owner, and not from the route
  var key = await files.GetKeyAsync(id, cancellationToken);

  if (key is null)
  {
    return NotFound();
  }

  var info = await storage.GetInfoAsync(key, cancellationToken: cancellationToken);

  if (info is null)
  {
    return NotFound();
  }

  var content = await storage.DownloadAsync(key, cancellationToken: cancellationToken);

  // The file came from a user: with the name in File(...), the response goes out as an attachment, and the browser saves
  // the file instead of opening it as a page of the API. nosniff keeps the browser from guessing another type
  Response.Headers.XContentTypeOptions = "nosniff";

  return File(content, info.ContentType ?? "application/octet-stream", Path.GetFileName(key));
}
```

The stream is not seekable and has no `Length`: copy it to a `MemoryStream` if you need either. A missing object or
denied access comes from `DownloadAsync`; a failure after the download started comes from the read (on Google Cloud,
`Storage.DownloadFailed`).

### Direct upload of a large file

The same backend serves both providers: it opens the session, stores the key, the `UploadId` and the size, returns
the session to the browser and, when the browser reports the end, completes with the **recorded** size.

```csharp
using Tooark.Storage.Dtos;
using Tooark.Storage.Interfaces;

[ApiController]
[Route("videos")]
public sealed class VideoUploadController(IDirectUploadService uploads, IPendingUploads pending) : ControllerBase
{
  [HttpPost("uploads")]
  public async Task<IActionResult> Start(StartVideoUpload body, CancellationToken cancellationToken)
  {
    // Size and type rules are the application's; the key comes from the server
    var key = $"videos/{Guid.NewGuid()}";

    var session = await uploads.StartUploadAsync(new DirectUploadRequest
    {
      Key = key,
      Size = body.Size,
      ContentType = body.ContentType,
      // Google Cloud answers CORS only to this origin; check it against the origins the API accepts
      Origin = Request.Headers.Origin.ToString()
    }, cancellationToken);

    await pending.AddAsync(key, session.UploadId, body.Size, cancellationToken);

    return Ok(session);
  }

  [HttpPost("uploads/complete")]
  public async Task<IActionResult> Complete(CompleteVideoUpload body, CancellationToken cancellationToken)
  {
    // UploadId and size come from the application's record, not from the browser
    var upload = await pending.GetAsync(body.Key, cancellationToken);

    var stored = await uploads.CompleteUploadAsync(new DirectUploadCompleteRequest
    {
      Key = upload.Key,
      UploadId = upload.UploadId,
      Size = upload.Size,
      Parts = body.Parts // empty in Resumable mode
    }, cancellationToken);

    // Queue, processing and the "ready" state stay in the application
    await pending.MarkReceivedAsync(upload.Key, cancellationToken);

    return Ok(new { stored.Key, stored.Size });
  }
}
```

The browser follows the mode of the session:

```ts
const session = await api.post("/videos/uploads", {
  size: file.size,
  contentType: file.type,
});
let parts: { partNumber: number; eTag: string }[] = [];

if (session.mode === "Parts") {
  // AWS: one URL per part; four at a time, keeping the ETag of each response
  const queue = [...session.parts];
  await Promise.all(
    Array.from({ length: 4 }, async () => {
      for (let part = queue.shift(); part; part = queue.shift()) {
        const response = await fetch(part.url, {
          method: "PUT",
          body: file.slice(part.offset, part.offset + part.size),
        });
        if (!response.ok)
          throw new Error(`part ${part.partNumber}: ${response.status}`);
        parts.push({
          partNumber: part.partNumber,
          eTag: response.headers.get("ETag")!,
        }); // bucket CORS exposes ETag
      }
    }),
  );
} else {
  // Google Cloud: one session, chunks in sequence; resumes from what Google persisted
  let offset = await persistedOffset(session.sessionUri, file.size);
  while (offset < file.size) {
    const end = Math.min(offset + session.partSize, file.size);
    const response = await fetch(session.sessionUri, {
      method: "PUT",
      headers: { "Content-Range": `bytes ${offset}-${end - 1}/${file.size}` },
      body: file.slice(offset, end),
    });
    if (response.status === 308) {
      // Chunk received: continue from what was persisted, which can be less than what was sent
      const next = nextOffset(response);
      if (next <= offset)
        throw new Error(
          "Google persisted nothing new; check that the Range header is readable",
        );
      offset = next;
    } else if (response.ok)
      offset = file.size; // 200/201: the last chunk created the object
    else throw new Error(`chunk at ${offset}: ${response.status}`);
  }
}

await api.post("/videos/uploads/complete", { key: session.key, parts });

// Asks Google how much it already has (after a reload or a network failure)
async function persistedOffset(
  sessionUri: string,
  size: number,
): Promise<number> {
  const response = await fetch(sessionUri, {
    method: "PUT",
    headers: { "Content-Range": `bytes */${size}` },
  });
  return response.status === 308
    ? nextOffset(response)
    : response.ok
      ? size
      : 0;
}

// "Range: bytes=0-8388607" means 8388608 bytes persisted; without the header, nothing was persisted
function nextOffset(response: Response): number {
  const range = response.headers.get("Range");
  return range ? Number(range.split("-")[1]) + 1 : 0;
}
```

If the user gives up, or the completion is refused, call `AbortUploadAsync(key, uploadId)`: on S3, the parts already
sent are billed until then.

### Upload form with size and type limits

For a file that fits in one request (an avatar, a document), the signed form makes the storage itself refuse another
key, a larger file or another type.

```csharp
[HttpPost("avatar-form")]
public async Task<IActionResult> AvatarForm([FromQuery] string contentType, CancellationToken cancellationToken)
{
  if (contentType is not ("image/png" or "image/jpeg" or "image/webp"))
  {
    return BadRequest();
  }

  var form = await uploads.CreateUploadFormAsync(new UploadFormRequest
  {
    Key = $"avatars/{Guid.NewGuid()}",
    ContentType = contentType,
    MaxSize = 5 * 1024 * 1024,
    CacheControl = "public, max-age=86400"
  }, cancellationToken);

  return Ok(form);
}
```

```ts
const form = await api.post(
  `/profile/avatar-form?contentType=${encodeURIComponent(file.type)}`,
);
const body = new FormData();
for (const [name, value] of Object.entries(form.fields))
  body.append(name, value as string);
body.append("file", file); // the file goes last
const response = await fetch(form.url, { method: "POST", body });
// 204: stored; 400 or 403: outside the signed rules (size, type, expired form)
```

### Temporary link to a private file

```csharp
[HttpGet("{id:guid}")]
public async Task<IActionResult> Open(Guid id, CancellationToken cancellationToken)
{
  // Whoever holds the signed URL reads the file without a credential: the owner is checked before signing
  var key = await files.GetKeyAsync(id, cancellationToken);

  if (key is null || !await storage.ExistsAsync(key, cancellationToken: cancellationToken))
  {
    return NotFound();
  }

  var url = await storage.GetSignedUrlAsync(key, TimeSpan.FromMinutes(10), cancellationToken: cancellationToken);

  return Redirect(url.ToString());
}
```

### Direct upload with a write URL

The API generates the key and a write URL; the browser sends the file with `PUT`, without the content going through
the API. The URL limits **neither the size nor the type**: whoever holds it sends any content to the key until it
expires. For files chosen by the user, prefer the upload form above.

```csharp
using Tooark.Storage.Enums;

[HttpPost("upload-url")]
public async Task<IActionResult> CreateUploadUrl(CancellationToken cancellationToken)
{
  var key = $"uploads/{Guid.NewGuid()}";
  var url = await storage.GetSignedUrlAsync(key, access: ESignedUrlAccess.Write, cancellationToken: cancellationToken);

  return Ok(new { key, url });
}
```

```ts
const { key, url } = await api.post("/documents/upload-url");
await fetch(url, { method: "PUT", body: file });
```

### `@tooark/wysiwyg` media

The [`@tooark/wysiwyg`](https://www.npmjs.com/package/@tooark/wysiwyg) editor stores images and videos through the
`uploadFile` hook, and the saved JSON carries the URL. Save the **key** in the application's record and return a path of
your own API, which checks the access and generates a fresh signed URL each time: a signed URL in the JSON would expire
within 7 days at most. The relative path starts with `/`, which the component and `Tooark.Sanitizers` accept.

```ts
editor.uploadFile = async (file) => {
  const { id } = await api.upload(file); // POST /documents, as in the first example
  return { src: `/documents/${id}`, alt: file.name }; // GET /documents/{id} redirects
};
```

### Switching providers

Only the registration changes:

```csharp
// builder.Services.AddTooarkStorageAws(builder.Configuration);
builder.Services.AddTooarkStorageGcp(builder.Configuration);
```

### CORS and limits

A browser on another origin only sends to the storage what the CORS rules allow. What each flow needs:

| Flow                                     | AWS (and S3-compatible)                              | Google Cloud                                              |
| ---------------------------------------- | ---------------------------------------------------- | --------------------------------------------------------- |
| Write URL (`GetSignedUrlAsync`, `Write`) | Bucket CORS with `PUT` from the page's origin        | Bucket CORS with `PUT` from the page's origin             |
| Upload form (`CreateUploadFormAsync`)    | Bucket CORS with `POST`                              | Bucket CORS with `POST`                                   |
| Direct upload (`StartUploadAsync`)       | Bucket CORS with `PUT` and `ExposeHeaders: ["ETag"]` | `Origin` in the session; the bucket CORS is not consulted |

The configuration of each provider is in its README
([AWS](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage.Aws/README.md#-direct-upload-and-cors),
[Google Cloud](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage.Gcp/README.md#-direct-upload-and-cors)).

| Limit                | AWS                                                        | Google Cloud                                              |
| -------------------- | ---------------------------------------------------------- | --------------------------------------------------------- |
| Part or chunk        | 5 MiB to 5 GiB, except the last; option from 5 to 1024 MiB | Multiple of 256 KiB, except the last; option in whole MiB |
| Parts per upload     | 10,000 (the direct upload part grows by itself)            | No limit                                                  |
| Direct upload file   | Up to `MaxUploadSizeMegabytes` (ceiling of 5 TiB)          | Up to `MaxUploadSizeMegabytes` (ceiling of 5 TiB)         |
| Upload form          | 5 GiB (a larger `MaxSize` is reduced)                      | Up to `MaxUploadSizeMegabytes`                            |
| Part URLs or session | `UploadSessionExpirationMinutes`, up to 7 days             | One week, set by Google                                   |
| Signed URL and form  | Up to 7 days                                               | Up to 7 days                                              |

---

## 📋 Dependencies

| Package                                                                 | Version | Description                                                      |
| ----------------------------------------------------------------------- | ------- | ---------------------------------------------------------------- |
| [`Tooark.Exceptions`](https://www.nuget.org/packages/Tooark.Exceptions) | 5.x     | Exceptions (`BadRequestException`, `NotFoundException` and more) |

The package runs on the base .NET runtime, without ASP.NET Core and without any cloud SDK.

---

## 🎯 Best Practices

1. **Generate the key on the server** — the user's file name can overwrite another object or carry unexpected
   paths; use a generated identifier and keep the original name elsewhere if you need it.
2. **Save the key, not the signed URL** — the URL expires; generate a new one when the file is accessed.
3. **Private bucket and signed URL** — instead of a public bucket, deliver each file with a short-lived URL.
4. **Credentials from the environment** — prefer the AWS role or Google's Application Default Credentials to keys
   in the configuration; see each provider's README.
5. **Large files straight from the storage** — downloading through the API holds a connection of the API for the
   whole transfer; the read URL delivers the file straight from the storage.
6. **Record the upload on the server** — keep the key, the `UploadId` and the size when opening the session, and
   complete with the recorded size: it is what stops a browser from creating an object larger than requested.
7. **Abort what you give up** — call `AbortUploadAsync` for an abandoned upload or a refused completion; on S3, also
   add a lifecycle rule that aborts incomplete multipart uploads.
8. **Form instead of the write URL** — for files chosen by the user, `CreateUploadFormAsync` lets the storage check
   the size and the type; the write URL checks neither.
9. **User files go out as attachments** — an HTML or SVG file opened through the API's domain runs script in its
   origin. Check the format by the content on upload, and answer the download with `Content-Disposition: attachment`
   and `nosniff`; to show an image in the page, serve without the attachment only the types in a list, without SVG.
10. **Check the owner before delivering** — the package does not separate users or tenants. Do not take the key from the
    route: look it up in the application's record, by the identifier, and only download or sign when the caller may read
    the file.

---

## ⚠️ Error Codes and Solutions

| Message                                                | Exception                      | Description                                                                                                                   | Solution                                                     |
| ------------------------------------------------------ | ------------------------------ | ----------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------ |
| `Storage.KeyRequired`                                  | `BadRequestException`          | Blank object key                                                                                                              | Provide the key                                              |
| `Storage.KeyTooLong;1024`                              | `BadRequestException`          | Key longer than 1024 UTF-8 bytes                                                                                              | Shorten the key                                              |
| `Storage.SignedUrlExpirationInvalid;10080`             | `BadRequestException`          | URL, form or session expiration not positive or above 7 days                                                                  | Use an expiration between 1 minute and 7 days                |
| `Storage.UploadSizeInvalid;{limit}`                    | `BadRequestException`          | Size below 1 byte or above `MaxUploadSizeMegabytes`                                                                           | Check the file size, or raise the limit in the options       |
| `Storage.ContentTypeInvalid`                           | `BadRequestException`          | Blank content type or not a concrete MIME type                                                                                | Use a type such as `image/png`                               |
| `Storage.CacheControlInvalid`                          | `BadRequestException`          | Invalid `Cache-Control` in the call                                                                                           | Use a value such as `public, max-age=60`                     |
| `Storage.UploadOriginInvalid`                          | `BadRequestException`          | Origin with a path, another scheme or credentials                                                                             | Pass the page's origin, such as `https://app.example.com`    |
| `Storage.UploadIdInvalid`                              | `BadRequestException`          | Blank upload identifier, one from another storage, or a session of another bucket or key (Google Cloud)                       | Pass the `UploadId` of the session                           |
| `Storage.UploadPartsInvalid`                           | `BadRequestException`          | Invalid parts, or ones that do not match what the storage got                                                                 | Send each part again and complete with the ETags returned    |
| `Storage.UploadIncomplete`                             | `BadRequestException`          | Completion before the storage received the whole content                                                                      | Finish sending the file, then complete                       |
| `Storage.UploadSizeMismatch`                           | `BadRequestException`          | The received size differs from the recorded one                                                                               | Abort the upload and open another                            |
| `Storage.UploadFormKeyInvalid`                         | `BadRequestException`          | Form key with `${filename}`                                                                                                   | Generate the full key on the server                          |
| `Storage.BucketNotConfigured`                          | `InternalServerErrorException` | No bucket in the call nor in the options                                                                                      | Configure `Storage:Bucket` or provide the bucket in the call |
| `Storage.ObjectNotFound`                               | `NotFoundException`            | The object does not exist                                                                                                     | Check the key; use `ExistsAsync` when absence is expected    |
| `Storage.UploadNotFound`                               | `NotFoundException`            | The upload was aborted or expired, was already completed (AWS), or its object was deleted or replaced after it (Google Cloud) | Open a new session                                           |
| `Storage.BucketNotFound`                               | `InternalServerErrorException` | The bucket does not exist                                                                                                     | Check the bucket name and the region or project              |
| `Storage.AccessDenied`                                 | `InternalServerErrorException` | The credential has no permission on the bucket                                                                                | Grant the permission to the application's identity           |
| `Storage.OperationFailed`                              | `InternalServerErrorException` | Provider, SDK or network failure                                                                                              | See the `InnerException`                                     |
| `Storage.DownloadFailed`                               | `InternalServerErrorException` | The download stream failed after it started (Google Cloud)                                                                    | Download again; see the `InnerException`                     |
| `Options.Storage.SignedUrlExpirationInvalid;10080`     | `InternalServerErrorException` | `SignedUrlExpirationMinutes` outside 1 to 10080                                                                               | Fix the default expiration in the options                    |
| `Options.Storage.UploadPartSizeInvalid;5;1024`         | `InternalServerErrorException` | `UploadPartSizeMegabytes` outside 5 to 1024                                                                                   | Fix the part size in the options                             |
| `Options.Storage.MaxUploadSizeInvalid;5242880`         | `InternalServerErrorException` | `MaxUploadSizeMegabytes` outside 1 to 5242880                                                                                 | Fix the upload limit in the options                          |
| `Options.Storage.UploadSessionExpirationInvalid;10080` | `InternalServerErrorException` | `UploadSessionExpirationMinutes` outside 1 to 10080                                                                           | Fix the session expiration in the options                    |
| `Options.Storage.CacheControlInvalid`                  | `InternalServerErrorException` | Invalid `CacheControl` in the options                                                                                         | Fix the value, such as `private, max-age=600`                |

Each provider's own errors are in its README.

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
