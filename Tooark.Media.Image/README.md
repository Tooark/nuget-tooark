# Tooark.Media.Image

Library that turns one uploaded image into resized variants with Magick.NET: HEIC (iPhone photos), JPEG, PNG, GIF, WebP and AVIF in; WebP, AVIF, JPEG and PNG out, with the format confirmed by the bytes, resource limits and a restrictive ImageMagick policy.

An image goes in, the variants come out: the package does not depend on
[`Tooark.Storage`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage/README.md), on a queue or on a
database. Keeping the original, queueing the work, marking the upload as ready and serving the variants stay with the
application. The video counterpart is
[`Tooark.Media.Video`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Media.Video/README.md).

📖 **Docs:** [Tooark.Media.Image on the site](https://tooark.com/nuget-tooark/packages/tooark.media.image.html) · [All packages](https://tooark.com/nuget-tooark/) · [API reference](https://tooark.com/nuget-tooark/api/index.html)

🌍 **Languages:** 🇺🇸 **English (this file)** · [🇧🇷 Português](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Media.Image/README.pt-BR.md)

---

## 📑 Contents

- [Overview](#-overview)
- [Installation](#-installation)
- [Configuration](#️-configuration)
- [Service](#-service)
- [Processing](#-processing)
- [Security](#-security)
- [HEIC](#-heic)
- [Usage Examples](#-usage-examples)
- [Licenses](#️-licenses)
- [Dependencies](#-dependencies)
- [Best Practices](#-best-practices)
- [Error Codes and Solutions](#️-error-codes-and-solutions)
- [Contributing](#-contributing)
- [Help & Security](#-help--security)
- [Support](#-support)
- [License](#-license)

---

## 📖 Overview

[ImageMagick](https://imagemagick.org) is the image library behind most server-side image processing: it reads and
writes more than a hundred formats, in native code. [Magick.NET](https://github.com/dlemstra/Magick.NET) is its .NET
binding, published on NuGet with the native ImageMagick binaries for Windows, Linux (glibc and musl) and macOS, so
nothing is installed on the machine. This package uses the **Q8** build (8 bits per channel), which is enough for the
web and takes half the memory of the Q16 build.

| Piece                 | What it does                                                                                    |
| --------------------- | ----------------------------------------------------------------------------------------------- |
| `IImageProcessor`     | `ProbeAsync` checks an image by its header; `ProcessAsync` generates the variants               |
| `ImageVariant`        | One requested variant: name, format, maximum width and height, fit and quality                  |
| `ImageProcessResult`  | The original (real format, displayed size, animated) and the generated variants                 |
| `ImageVariantResult`  | One variant: content, format, MIME type, extension, width, height and length                    |
| `ImageInfo`           | What `ProbeAsync` found: real format, displayed size and whether the image is animated          |
| `MediaImageOptions`   | Options of the `Media:Image` section: limits, accepted formats, quality, metadata, memory, time |
| `AddTooarkMediaImage` | Registers the service and prepares ImageMagick: security policy and resource limits             |

What happens to each image:

1. The size is checked while the content is read, and the **real format is recognized by its bytes**
   ([`FileSignature`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Utils/README.md), in `Tooark.Utils`),
   never by the name or the `Content-Type`.
2. The header is read without decoding the pixels: dimensions, pixel count and frames are checked against the limits.
3. The first frame is decoded with the format found, rotated by the EXIF orientation, converted to sRGB and, with
   `StripMetadata` (the default), stripped of metadata (GPS included).
4. Each variant is resized from that image, without upscaling, and encoded in the requested format.

The package is out of the `Tooark` aggregator: the native binaries take 20 to 40 MB per platform, and an application
that does not process images does not need them.

---

## 🔧 Installation

```bash
dotnet add package Tooark.Media.Image
```

Magick.NET brings the native binary of every supported platform (`win-x64`, `win-x86`, `win-arm64`, `linux-x64`,
`linux-arm64`, `linux-musl-x64`, `linux-musl-arm64`, `osx-arm64`): the NuGet package has 98 MB. A publish with a runtime
identifier (`dotnet publish -r linux-x64`) keeps only the binary of that platform, about 37 MB; a publish without one
copies all of them, about 240 MB. Nothing has to be installed in the container, Alpine included.

Two requirements of the environment:

- **Temporary directory with write access.** At startup, Magick.NET writes the ImageMagick configuration files (the
  security policy among them) to a new folder under the temporary directory, deleted when the process exits, and HEIC
  and AVIF are decoded through a temporary file. A read-only root file system needs a writable `/tmp` (an `emptyDir`
  in Kubernetes).
- **Register before any other use of Magick.NET.** See [Security](#-security).

---

## ⚙️ Configuration

### appsettings.json

Every option has a default; the section can be left out.

```json
{
  "Media": {
    "Image": {
      "MaxInputBytes": 26214400,
      "MaxWidth": 16384,
      "MaxHeight": 16384,
      "MaxPixels": 50000000,
      "DefaultQuality": 80,
      "AllowedFormats": ["Jpeg", "Png", "Gif", "WebP", "Heic", "Avif"],
      "StripMetadata": true,
      "RejectAnimated": false,
      "MemoryLimitMegabytes": 1024,
      "TimeoutSeconds": 60
    }
  }
}
```

### Program.cs

```csharp
using Tooark.Media.Image.Injections;

// Before anything else that uses Magick.NET
builder.Services.AddTooarkMediaImage(builder.Configuration);

// Or without the configuration, only with code
builder.Services.AddTooarkMediaImage(options => options.AllowedFormats = ["Jpeg", "Png", "Heic"]);
```

The section is read at registration with the
[strict configuration](https://github.com/Tooark/nuget-tooark/blob/main/README.md#️-strict-configuration): an unknown
key fails there. The `Action` is applied over the section. The values are checked when the application starts
(`ValidateOnStart`), with the final options, which the service receives: a value out of range stops the application
from starting with `Options.Media.Image.ValueInvalid;{key};{minimum};{maximum}`. Without a host, the failure comes on
the first injection of the service. To get the failure right after building the container, call
`provider.GetService<IStartupValidator>()?.Validate()`. Only the first registration sets the options of the service:
the second call only checks its own section. The ImageMagick security policy is applied at registration itself, and
the resource limits when the application starts, with the final options.

### Where the options come from

The options add up from three places and are checked together when the application starts. The value checked at start
holds until the application restarts: a configuration reload after the start, such as an `appsettings.json` edited
while the application runs, reaches neither the options, not even through `IOptionsMonitor<T>`, nor the services, is
not checked and does not bring down the application.

**1. The section** (`appsettings.json` or another configuration source):

```csharp
builder.Services.AddTooarkMediaImage(builder.Configuration);
```

**2. The `Action` of the registration**, which runs after the section is read:

```csharp
builder.Services.AddTooarkMediaImage(builder.Configuration, options => options.DefaultQuality = 80);
```

**3. A separate `services.Configure` or `PostConfigure`**, such as one from an application module:

```csharp
using Tooark.Media.Image.Options;

builder.Services.AddTooarkMediaImage(builder.Configuration);

builder.Services.PostConfigure<MediaImageOptions>(options => options.MaxPixels = 40_000_000);
```

A `services.Configure` registered before `AddTooarkMediaImage` runs before the section is read: a key that is also in
the section keeps the section's value. A `Configure` registered after it and a `PostConfigure` apply on top of it.

### Options — `Media:Image`

| Option                 | Default                                      | What it does                                                                                      |
| ---------------------- | -------------------------------------------- | ------------------------------------------------------------------------------------------------- |
| `MaxInputBytes`        | `26214400` (25 MiB)                          | Largest upload, from 1 byte to 1 GiB, checked while reading                                       |
| `MaxWidth`             | `16384`                                      | Largest width, from 1 to 65535 pixels, checked in the header                                      |
| `MaxHeight`            | `16384`                                      | Largest height, from 1 to 65535 pixels, checked in the header                                     |
| `MaxPixels`            | `50000000` (50 MP)                           | Largest width × height, from 1 to 1000000000, checked in the header                               |
| `DefaultQuality`       | `80`                                         | Quality of the variants that do not set their own, from 1 to 100                                  |
| `AllowedFormats`       | `Jpeg`, `Png`, `Gif`, `WebP`, `Heic`, `Avif` | Accepted input formats, by content, among `Jpeg`, `Png`, `Gif`, `WebP`, `Heic`, `Heif` and `Avif` |
| `StripMetadata`        | `true`                                       | Removes EXIF (GPS, device, date), XMP, IPTC, comments and profiles from the variants              |
| `RejectAnimated`       | `false`                                      | Refuses animated GIF and WebP instead of using their first frame                                  |
| `MemoryLimitMegabytes` | `1024` (1 GiB)                               | Pixel memory of ImageMagick for the whole process, from 64 to 65536 MiB                           |
| `TimeoutSeconds`       | `60`                                         | Longest processing of one image, from decoding to the last variant, from 1 to 3600 seconds        |

What each option changes in practice:

- **`MaxInputBytes`:** the image is read into memory before anything is decoded, and a larger one is refused in the
  middle of the reading with `File.SizeExceeded;{limit}` (413), without taking more memory. 25 MiB cover phone photos (a
  48 MP HEIC is about 5 MB) and camera JPEGs with room to spare.
- **`MaxWidth`, `MaxHeight` and `MaxPixels`:** checked in the header, before the pixels take memory, and again after
  decoding: a small file that declares huge dimensions (a "decompression bomb") is refused with
  `Media.Image.DimensionsExceeded` or `Media.Image.PixelsExceeded` (422). Each pixel takes 4 bytes once decoded, so
  50 MP are about 200 MB of pixels per image being processed; a 48 MP iPhone photo fits. For larger panoramas, raise
  `MaxPixels` and `MemoryLimitMegabytes` together. In an animated WebP, which the decoder reads whole, the limit applies
  to the pixels of all frames added up.
- **`DefaultQuality`:** applies to WebP, AVIF and JPEG. At 80 the difference from the original does not show on screen,
  and the file is much smaller than at 90 or more. PNG is lossless and ignores it.
- **`AllowedFormats`:** the format is the real one, recognized by the bytes: an SVG named `photo.png` is refused with
  `Media.Image.FormatNotAllowed;Svg` (415). The given list replaces the default: `["Jpeg", "Png"]` refuses HEIC and WebP.
  Names are case-insensitive. Generic `Heif` is out of the default because phones write HEIC; add it to accept HEIF from
  other sources. A name outside the supported list fails at startup with `Options.Media.Image.FormatNotSupported`, and
  an empty list with `Options.Media.Image.FormatsRequired`. BMP and TIFF are not supported on purpose: neither is
  a web format, and each accepted format is more native code within reach of whoever sends the file.
- **`StripMetadata`:** on, nothing is lost on display, because the orientation was applied to the pixels and the color
  was converted to sRGB before the metadata left; the GPS a phone photo carries is gone. Off, the metadata of the
  original goes to the variants, GPS included, with the EXIF orientation set to normal (the pixels are already rotated).
  Of the texts of a PNG, at most the first six go. `MaxInputBytes` no longer bounds the size of the variants: a profile
  that arrives compressed in a 20 KB PNG can go out whole in each of them, with 3 MB. Turn it off only when the
  application needs that data and does not publish the variants.
- **`RejectAnimated`:** off, the variants of an animated image come from its first frame, as a still image, and
  `SourceAnimated` tells the application. On, the animated image is refused with `Media.Image.AnimatedNotAllowed` (422),
  from the header; the frames of a WebP are counted in the file, before ImageMagick reads it. The following frames of a
  GIF are never decoded; the WebP decoder reads every frame, so `MaxPixels` counts the frames of an animated WebP added
  up.
- **`MemoryLimitMegabytes`:** past the limit, the processing fails with `Media.Image.ResourceLimitExceeded` (503)
  instead of growing until the machine runs out of memory. The limit is shared by the images processed at once, so the
  same image can pass when tried again. The package also forbids ImageMagick from moving pixels to
  disk, which would turn an overload into a slowdown that is hard to see. Each 50 MP image takes about 200 MB of pixels
  while it is processed (a 48 MP photo with three variants went through with the default): size the limit for the
  images processed at once. **The limit counts only the pixels.** The working memory of the decoder is outside it and
  depends on the format: with one 49 MP image, the process reached about 240 MB for PNG, 420 MB for WebP, 520 MB for
  progressive JPEG and 800 MB for AVIF. Give the container the memory of the worst accepted format, times the images
  processed at once: three AVIF together go past 2 GB with the default limit. Without `Avif`, `Heic` and `Heif` in
  `AllowedFormats`, count 550 MB per image of that size.
- **`TimeoutSeconds`:** past the time, ImageMagick stops and the processing fails with
  `Media.Image.ResourceLimitExceeded` (503). The time is checked while the decoder delivers pixels. The scans of a
  progressive JPEG are read before that and are not interrupted, so they have a limit of their own (see
  [Processing](#-processing)). One minute is plenty for a 50 MP photo with several variants, AVIF included. A timeout
  does not tell a busy machine from an image made to hang: limit the retries.

ImageMagick resource limits belong to the process, like the security policy: with more than one registration, each
limit takes the largest value given, so a registration with smaller limits does not break another one.

---

## 🧰 Service

```csharp
public interface IImageProcessor
{
  Task<ImageInfo> ProbeAsync(Stream content, CancellationToken cancellationToken = default);

  Task<ImageProcessResult> ProcessAsync(
    Stream content,
    IReadOnlyList<ImageVariant> variants,
    CancellationToken cancellationToken = default);
}
```

- **`ProbeAsync`** applies the same checks as `ProcessAsync` (size, format, dimensions, frames) reading only the header,
  and returns the real format, the displayed size (after the orientation) and whether the image is animated. It is cheap
  enough to refuse an upload in the request, before queueing the processing.
- **`ProcessAsync`** decodes the image once and generates the variants in the order requested. The content is read from
  its current position and is not closed. The work takes CPU and memory of the instance: in an API, run it in a worker.
  The result describes the original in `Source`, an `ImageInfo` like the one `ProbeAsync` returns (the same values as
  `SourceFormat`, `SourceWidth`, `SourceHeight` and `SourceAnimated`).

### Variants — `ImageVariant`

| Property    | Default  | What it does                                                                                          |
| ----------- | -------- | ----------------------------------------------------------------------------------------------------- |
| `Name`      | required | Up to 64 letters, digits, `.`, `-` or `_`, starting with a letter or digit, unique in the request     |
| `Format`    | `WebP`   | `WebP`, `Avif`, `Jpeg` or `Png`                                                                       |
| `MaxWidth`  | none     | Maximum width, from 1 to 16384                                                                        |
| `MaxHeight` | none     | Maximum height, from 1 to 16384                                                                       |
| `Fit`       | `Inside` | `Inside`: the whole image inside the box. `Cover`: the box filled, the excess cropped from the center |
| `Quality`   | options  | From 1 to 100, for WebP, AVIF and JPEG; PNG is lossless and ignores it                                |

A request takes up to 16 variants. The limits are public constants of `ImageVariant`, for an application that checks
its own variant list against them: `MaximumCount` (16 variants), `MaximumNameLength` (64 characters) and `MaximumSize`
(16384 pixels).

Neither fit ever upscales, and both keep the aspect ratio:

- **`Inside`:** a 4000×3000 photo in an 800×800 box comes out 800×600. Either limit can be left empty, and with neither
  the image keeps its size (useful to normalize the original to WebP). A smaller image keeps its size.
- **`Cover`:** needs both limits. A 4000×3000 photo in a 400×400 box comes out 400×400, without the sides. When covering
  the box would need upscaling, the image is only cropped to the proportion of the box, at its own size: a 300×200 photo
  in a 400×400 box comes out 200×200.

| Format | When to use it                                                                                  |
| ------ | ----------------------------------------------------------------------------------------------- |
| `WebP` | The default: much smaller than JPEG, with transparency, fast to encode, read by every browser   |
| `Avif` | Smaller still, but encoding is several times slower than WebP: prefer it for small variants     |
| `Jpeg` | Progressive JPEG for the widest compatibility (e-mail, old systems); transparency becomes white |
| `Png`  | Lossless, for exact pixels; the file is much larger                                             |

A request with no variant, more than 16, an invalid or repeated name (compared ignoring case), a size out of range,
`Cover` without both limits or a quality out of range is refused with `BadRequestException` before the image is read.

---

## 🔄 Processing

- **Orientation:** phone cameras store the photo as the sensor saw it and write the rotation in the EXIF. The pixels are
  rotated and the orientation becomes normal, so the variants show upright in any viewer. HEIC keeps the rotation in its
  own box (`irot`), which the decoder applies. `SourceWidth` and `SourceHeight` are the displayed size.
- **Color:** a photo in Display P3 (iPhone) or Adobe RGB shown as sRGB looks washed out, and a CMYK image shows wrong
  colors. When the image has a color profile, it is converted to sRGB with it; a CMYK image without a profile is
  converted from the US Web Coated (SWOP) profile. Only then is the profile removed: browsers treat an image without a
  profile as sRGB.
- **Metadata:** with `StripMetadata`, EXIF, XMP, IPTC, comments and profiles leave. PNG variants also go without the
  creation and modification dates ImageMagick writes as text, with `StripMetadata` on or off. Of a PNG, at most the
  first six texts are read; the others are ignored without being decompressed. The color profile and the EXIF chunk are
  always read.
- **Animation:** an animated GIF or WebP gives its first frame; HEIF sequences and AVIF animations give their primary
  image. A GIF is read only up to the first frame; an animated WebP is decoded whole by its decoder, up to 999 frames,
  under `MaxPixels` for all of them. A WebP with 1000 frames or more is refused with `Media.Image.Invalid` (422) before
  it is read, in `ProbeAsync` too.
- **Progressive JPEG:** stores the image in several scans, and the decoder reads all of them before the first pixel.
  Common encoders write up to 18. A JPEG with more than 64 is refused with `Media.Image.Invalid` (422) before it is
  read, in `ProbeAsync` too. With arithmetic coding, which is slower, each scan counts as three. The same goes for one
  that declares, adding up the scans, more restarts than blocks of 8x8 pixels (or than 262,144, in a small image).
- **Resize:** the output size is computed by the package and passed to ImageMagick as exact dimensions, with the
  Lanczos filter.
- **Cancellation:** checked between steps and also inside decoding, resizing and encoding, through the progress
  callback of ImageMagick. The scans of a progressive JPEG are read before the first callback.

---

## 🔒 Security

ImageMagick and its codecs decode untrusted content in native code, and their security fixes arrive with each Magick.NET
release: keep this package up to date. It uses Magick.NET 15.1.2. The package does not make ImageMagick safe; it narrows
what an attacker can reach:

| Measure                           | Effect                                                                                                                      |
| --------------------------------- | --------------------------------------------------------------------------------------------------------------------------- |
| Format confirmed by the bytes     | An SVG, HTML, PDF, PostScript or MVG script named `photo.jpg` never reaches a decoder                                       |
| Allowlist of input formats        | Only JPEG, PNG, GIF, WebP, HEIC, HEIF and AVIF, narrowed by `AllowedFormats`                                                |
| Explicit format on decoding       | ImageMagick decodes with the format found and never guesses another: a "JPEG" that is not one fails                         |
| Restrictive ImageMagick policy    | Every coder denied but those (read) and the output formats (write); no delegates, `@file`, pipes, `fd:` or `../`            |
| Limits checked in the header      | Bytes, width, height, pixels and frames refused before the pixels take memory, and checked again after decoding             |
| ImageMagick resource limits       | Width, height, area, memory, single allocation, time per image, profile size and frame count; no pixel cache on disk        |
| Errors without the native message | Tooark exceptions with a resource key; the Magick.NET exception, which can quote temporary paths, stays in `InnerException` |

The policy follows ImageMagick's own `policy-secure.xml` and `policy-websafe.xml`, turned into an allowlist (the last
matching rule wins):

```xml
<policymap>
  <policy domain="delegate" rights="none" pattern="*" />
  <policy domain="filter" rights="none" pattern="*" />
  <policy domain="path" rights="none" pattern="@*" />
  <policy domain="path" rights="none" pattern="|*" />
  <policy domain="path" rights="none" pattern="-" />
  <policy domain="path" rights="none" pattern="[Ff][Dd]:*" />
  <policy domain="path" rights="none" pattern="*../*" />
  <policy domain="module" rights="none" pattern="{MSL,MVG,SVG,MSVG,RSVG,PS,PS2,PS3,EPS,EPI,EPT,PDF,PDFA,EPDF,AI,XPS,PCL,TEXT,TXT,URL,HTTP,HTTPS,FTP,VIDEO,EPHEMERAL,SHOW,WIN,X,LABEL,CAPTION,PANGO}" />
  <policy domain="coder" rights="none" pattern="*" />
  <policy domain="coder" rights="read" pattern="{JPEG,PNG,GIF,WEBP,HEIC,HEIF,AVIF}" />
  <policy domain="coder" rights="read|write" pattern="{JPEG,PNG,WEBP,AVIF,HEIC}" />
  <policy domain="resource" name="map" value="0" />
  <policy domain="system" name="max-profile-count" value="16" />
  <policy domain="system" name="filename:literal" value="true" />
</policymap>
```

`HEIC` is on the write line because it is the module that writes AVIF: from 7.1.2-38 on, ImageMagick checks both the
format and the module. Writing HEIC is still impossible, because the binary has no encoder for it.

**The policy belongs to the process.** ImageMagick reads it once, on the first operation, and never again. Magick.NET
15 has no call that sets a policy afterwards: `MagickNET.Initialize` with the configuration files only writes them to a
folder and points ImageMagick to it. So `AddTooarkMediaImage` writes the policy to a new folder and then checks it with a
forbidden operation (reading the `xc:` pseudo-format). If Magick.NET was already used in the process, the default policy
is the one loaded, and the registration fails with `Media.Image.PolicyNotApplied` instead of running without it.
Consequences:

- Register the package before any other use of Magick.NET in the process.
- The policy also applies to any other code of the application that uses Magick.NET: that code cannot read PDF or SVG,
  nor write GIF or TIFF. An application that needs those formats with Magick.NET runs that work in another process.

What still depends on the application:

- **Keep Magick.NET updated.** The repository groups its updates in Dependabot so they can be merged as soon as they
  come out; an application can also pin a newer `Magick.NET-Q8-AnyCPU` in its own project to get native fixes without
  waiting for a Tooark release.
- **Isolate the worker.** Process images in a worker with its own memory limit, without credentials it does not need
  and, ideally, without network access beyond the storage. A flaw in a decoder then reaches only that worker.
- **Serve with the right headers.** Serve the variants with the `Content-Type` of the result and
  `X-Content-Type-Options: nosniff`, from a domain other than the application's when the images come from users.

---

## 📱 HEIC

HEIC is the photo format of the iPhone (since iOS 11) and of many Android phones: an image compressed with HEVC (H.265)
inside a HEIF container, about half the size of the equivalent JPEG. Browsers other than Safari do not show it, so the
variants come out in WebP, AVIF or JPEG.

Magick.NET reads HEIC with [libheif](https://github.com/strukturag/libheif) and the HEVC decoder
[libde265](https://github.com/strukturag/libde265), both inside its native binary; it does not write HEIC, because it
has no HEVC encoder. Only the primary image of the container is read: thumbnails, depth maps and burst images are
ignored. The rotation in the `irot` box is applied by the decoder, and the GPS in the EXIF leaves with `StripMetadata`.

**HEVC patents.** HEVC is covered by patents licensed through pools (Access Advance, Via LA) and by individual holders.
Whether decoding HEVC in software needs a patent license depends on the jurisdiction and on how the software is
distributed and used; the open-source license of libde265 covers copyright, not patents. That is a decision for the
application, which neither this package nor Magick.NET settles. If it is a concern, remove `Heic` from `AllowedFormats`
and ask for JPEG: the "Most Compatible" camera format of the iPhone (Settings → Camera → Formats) records JPEG instead
of HEIC. AVIF uses AV1, which the Alliance for Open Media publishes royalty-free.

---

## 📝 Usage Examples

### Checking the upload in the request

```csharp
app.MapPost("/photos", async (IFormFile file, IImageProcessor images, IStorageService storage, IJobQueue queue, CancellationToken ct) =>
{
  await using var content = file.OpenReadStream();

  // Real format, size, dimensions: refused here, before anything is stored
  var info = await images.ProbeAsync(content, ct);

  var id = Guid.NewGuid();
  content.Position = 0;
  await storage.UploadAsync($"uploads/{id}/original", content, FileSignature.GetMimeType(info.Format), cancellationToken: ct);
  await queue.EnqueueAsync(new ProcessPhoto(id), ct);

  return Results.Accepted($"/photos/{id}");
});
```

### Worker that generates the variants

```csharp
public sealed class PhotoWorker(IJobQueue queue, IStorageService storage, IImageProcessor images, IPhotoRepository photos)
  : BackgroundService
{
  private static readonly ImageVariant[] Variants =
  [
    new() { Name = "thumb", MaxWidth = 320, MaxHeight = 320, Fit = EImageFit.Cover },
    new() { Name = "medium", MaxWidth = 1024 },
    new() { Name = "large", MaxWidth = 2048, Quality = 85 },
    new() { Name = "large-jpeg", MaxWidth = 2048, Format = EImageFormat.Jpeg },
  ];

  protected override async Task ExecuteAsync(CancellationToken stoppingToken)
  {
    await foreach (var job in queue.ReadAllAsync(stoppingToken))
    {
      try
      {
        await using var original = await storage.DownloadAsync($"uploads/{job.Id}/original", cancellationToken: stoppingToken);
        var result = await images.ProcessAsync(original, Variants, stoppingToken);

        foreach (var variant in result.Variants)
        {
          await using var content = variant.OpenRead();
          await storage.UploadAsync($"photos/{job.Id}/{variant.Name}{variant.Extension}", content, variant.MimeType, cancellationToken: stoppingToken);
        }

        await photos.MarkReadyAsync(job.Id, result.SourceWidth, result.SourceHeight, stoppingToken);
      }
      catch (TooarkException exception) when ((int)exception.GetStatusCode() < 500)
      {
        // The image itself is the problem (format, limits, damaged content): trying again does not help
        await photos.MarkRejectedAsync(job.Id, exception.Message, stoppingToken);
      }
      catch (TooarkException) when (job.Attempt < 3)
      {
        // Memory or time limit (503) or a failure of the machine: queue it again, a limited number of times
        await queue.RequeueAsync(job with { Attempt = job.Attempt + 1 }, TimeSpan.FromMinutes(1), stoppingToken);
      }
      catch (TooarkException exception)
      {
        // It failed on every attempt: treat it as refused
        await photos.MarkRejectedAsync(job.Id, exception.Message, stoppingToken);
      }
    }
  }
}
```

`IJobQueue`, `ProcessPhoto` and `IPhotoRepository` are the application's; `IStorageService` comes from
[`Tooark.Storage`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage/README.md).

---

## ⚖️ Licenses

- **Magick.NET** is licensed under the [Apache License 2.0](https://github.com/dlemstra/Magick.NET/blob/main/License.txt).
- **ImageMagick** is licensed under the [ImageMagick License](https://imagemagick.org/license/), an Apache-2.0-style
  license that asks for attribution and a copy of the license in redistributions.
- **The native binary** of Magick.NET links ImageMagick with the libraries of each format, under their own licenses.
  Most are permissive (libjpeg-turbo, libpng, libwebp, libaom, zlib, libtiff, OpenJPEG, libjxl); some are under the
  **GNU LGPL**, among them libheif and libde265 (HEIC), librsvg, cairo, pango, glib, gdk-pixbuf, fribidi, liblqr and
  libraw. The `Notice.txt` file inside the `Magick.NET-Q8-AnyCPU` package lists every library, its version and its
  license text.

An application that redistributes the Magick.NET binary (in a container image, in an installer) redistributes those
libraries too: keep the `Notice.txt` with it and check the obligations of each license with your legal team. This
section describes the licenses; it is not legal advice. Tooark itself is BSD-3-Clause.

---

## 📋 Dependencies

- [`Tooark.Exceptions`](https://www.nuget.org/packages/Tooark.Exceptions) 5.x
- [`Tooark.Utils`](https://www.nuget.org/packages/Tooark.Utils) 5.x (format recognition by the bytes)
- [`Magick.NET-Q8-AnyCPU`](https://www.nuget.org/packages/Magick.NET-Q8-AnyCPU) 15.1.2, with `Magick.NET.Core`
- [`Microsoft.Extensions.Options.ConfigurationExtensions`](https://www.nuget.org/packages/Microsoft.Extensions.Options.ConfigurationExtensions)

---

## 🎯 Best Practices

- Process in a worker, not in the request; use `ProbeAsync` in the request to refuse early.
- Store and serve the variants with the extension and the `Content-Type` of the result, never with the name the user sent.
- Keep `StripMetadata` on for anything public: the GPS of a phone photo shows where the user was.
- Raise `MaxPixels` and `MemoryLimitMegabytes` together, and size the worker memory for the images processed at once.
- Keep Magick.NET up to date, and register the package before any other use of Magick.NET.

---

## ⚠️ Error Codes and Solutions

| Key                                             | Exception (status)                    | Cause and solution                                                                                                                                        |
| ----------------------------------------------- | ------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `File.SizeExceeded;{limit}`                     | `PayloadTooLargeException` (413)      | The image is larger than `MaxInputBytes`.                                                                                                                 |
| `Media.Image.Empty`                             | `BadRequestException` (400)           | The content is empty.                                                                                                                                     |
| `Media.Image.FormatNotAllowed;{format}`         | `UnsupportedMediaTypeException` (415) | The real format is not in `AllowedFormats`; `Unknown` when no signature matches.                                                                          |
| `Media.Image.DimensionsExceeded`                | `UnprocessableEntityException` (422)  | Width or height above `MaxWidth` or `MaxHeight`; the message has the size and the limits.                                                                 |
| `Media.Image.PixelsExceeded`                    | `UnprocessableEntityException` (422)  | Width × height above `MaxPixels`.                                                                                                                         |
| `Media.Image.AnimatedNotAllowed`                | `UnprocessableEntityException` (422)  | Animated GIF or WebP with `RejectAnimated` on.                                                                                                            |
| `Media.Image.Invalid`                           | `UnprocessableEntityException` (422)  | Content damaged or not of its format (the Magick.NET exception is in `InnerException`), or a WebP with 1000 frames or more or a JPEG with too many scans. |
| `Media.Image.ResourceLimitExceeded`             | `ServiceUnavailableException` (503)   | ImageMagick hit the memory or time limit: try again a limited number of times, raise the limit or process fewer images at once.                           |
| `Media.Image.ProcessingFailed`                  | `InternalServerErrorException` (500)  | A variant could not be generated (resize, crop or encoding); see `InnerException`.                                                                        |
| `Media.Image.Variant*`, `Media.Image.Variants*` | `BadRequestException` (400)           | Invalid variant (name, repeated name, format, fit, size, `Cover` without both limits, quality), none or over 16.                                          |
| `Media.Image.PolicyNotApplied`                  | `InternalServerErrorException` (500)  | Magick.NET was used before `AddTooarkMediaImage`: register the package first.                                                                             |
| `Media.Image.InitializationFailed`              | `InternalServerErrorException` (500)  | The native library did not load (unsupported platform) or the temporary directory is not writable.                                                        |
| `Options.Media.Image.ValueInvalid`              | `InternalServerErrorException` (500)  | An option is out of range; the message has the key and the range.                                                                                         |
| `Options.Media.Image.FormatNotSupported`        | `InternalServerErrorException` (500)  | `AllowedFormats` has a name outside `Jpeg`, `Png`, `Gif`, `WebP`, `Heic`, `Heif` and `Avif`.                                                              |
| `Options.Media.Image.FormatsRequired`           | `InternalServerErrorException` (500)  | `AllowedFormats` is empty.                                                                                                                                |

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
