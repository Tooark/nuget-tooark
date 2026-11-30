# Tooark.Media.Video

Library that turns one uploaded video into streaming renditions by calling the ffmpeg and ffprobe the application installs: probe with limits, HLS with CMAF segments and MP4 per resolution in H.264 and AAC, and a WebP poster.

A video goes in, a folder of renditions comes out: the package does not depend on
[`Tooark.Storage`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage/README.md), on a queue or on a
database. Keeping the original, queueing the work, uploading the folder, marking the upload as ready and serving the
player stay with the application. The image counterpart is
[`Tooark.Media.Image`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Media.Image/README.md).

📖 **Docs:** [Tooark.Media.Video on the site](https://tooark.com/nuget-tooark/packages/tooark.media.video.html) · [All packages](https://tooark.com/nuget-tooark/) · [API reference](https://tooark.com/nuget-tooark/api/index.html)

🌍 **Languages:** 🇺🇸 **English (this file)** · [🇧🇷 Português](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Media.Video/README.pt-BR.md)

---

## 📑 Contents

- [Overview](#-overview)
- [Installation](#-installation)
- [Configuration](#️-configuration)
- [Service](#-service)
- [Output](#-output)
- [Security](#-security)
- [Usage Examples](#-usage-examples)
- [Serving HLS](#-serving-hls)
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

[FFmpeg](https://ffmpeg.org) is the open-source toolkit behind most video processing: `ffprobe` reads what a file
contains (container, streams, duration, rotation), and `ffmpeg` decodes, scales and encodes. The package calls both as
separate processes, **with no wrapper library**, and does not distribute them: the application installs FFmpeg on the
machine or in the container image.

What comes out is what a browser and a phone play:

- **H.264 and AAC:** the video and audio codecs every browser and device decodes in hardware.
- **MP4 per resolution:** one file per rendition, with the index at the start, for download or a plain `<video>` tag.
- **HLS with CMAF segments:** a master playlist that lists the renditions, and per rendition a playlist and short fMP4
  segments. The player picks the rendition by the available bandwidth and switches in the middle of the video. Safari
  plays HLS natively; browsers without native HLS use a JavaScript player such as hls.js.
- **A poster:** the frame shown before playback, in WebP or JPEG.

| Piece                 | What it does                                                                                             |
| --------------------- | -------------------------------------------------------------------------------------------------------- |
| `IVideoProcessor`     | `EnsureAvailableAsync` checks FFmpeg; `ProbeAsync` analyzes a video; `ProcessAsync` makes the renditions |
| `VideoProcessRequest` | Resolutions, outputs (HLS, MP4) and poster of one processing                                             |
| `VideoInfo`           | What the probe found: container, duration, displayed size, rotation, codecs, frame rate                  |
| `VideoProcessResult`  | The renditions, the HLS master playlist, the poster and every file written, with its content type        |
| `VideoProgress`       | Stage and percentage, reported while ffmpeg encodes                                                      |
| `MediaVideoOptions`   | Options of the `Media:Video` section: binaries, limits, containers, encoding                             |
| `AddTooarkMediaVideo` | Registers the service                                                                                    |

Processing is CPU-bound: in a measurement on an Intel i7, 30 seconds of 1080p into 1080p, 720p and 360p took about 36
seconds. Run it in a worker, never in the request.

The package is out of the `Tooark` aggregator, like `Tooark.Media.Image`: an application that does not process videos
does not need it.

---

## 🔧 Installation

```bash
dotnet add package Tooark.Media.Video
```

FFmpeg is installed apart, with `ffmpeg` and `ffprobe` in the `PATH` or at the paths in the options. The build needs the
`libx264` and `aac` encoders, and `libwebp` for the WebP poster; the packages of Debian, Ubuntu and Alpine have all three.
The package was tested with FFmpeg 9.0.2 and 8.0.1; the repository runs its FFmpeg tests only with FFmpeg 6.1 or
newer.

### Container (Debian or Ubuntu)

```dockerfile
FROM mcr.microsoft.com/dotnet/aspnet:10.0
RUN apt-get update \
 && apt-get install -y --no-install-recommends ffmpeg \
 && rm -rf /var/lib/apt/lists/*
```

### Container (Alpine)

```dockerfile
FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine
RUN apk add --no-cache ffmpeg
```

### Windows

```powershell
winget install Gyan.FFmpeg
```

The installer puts `ffmpeg.exe` and `ffprobe.exe` in the `PATH` of new sessions; restart the terminal or the service.
Without the `PATH`, set `FFmpegPath` and `FFprobePath` with the full paths.

### macOS

```bash
brew install ffmpeg
```

A missing binary does not stop the application at startup: the registration does not run anything. It fails on first
use with `Media.Video.BinaryNotFound;ffmpeg`, or earlier if the worker calls `EnsureAvailableAsync` when it starts.

---

## ⚙️ Configuration

### appsettings.json

Every option has a default; the section can be left out.

```json
{
  "Media": {
    "Video": {
      "FFmpegPath": null,
      "FFprobePath": null,
      "MaxInputBytes": 4294967296,
      "MaxDurationSeconds": 1800,
      "MaxWidth": 4096,
      "MaxHeight": 4096,
      "AllowedContainers": ["mp4", "mov", "webm", "mkv"],
      "TimeoutSeconds": 7200,
      "ProbeTimeoutSeconds": 30,
      "Threads": 0,
      "SegmentDurationSeconds": 6,
      "Preset": "veryfast",
      "Crf": 23,
      "MaxFrameRate": 60
    }
  }
}
```

### Program.cs

```csharp
using Tooark.Media.Video.Injections;

builder.Services.AddTooarkMediaVideo(builder.Configuration);

// Or without the configuration, only with code
builder.Services.AddTooarkMediaVideo(options => options.MaxDurationSeconds = 600);
```

The options are read with the [strict configuration](https://github.com/Tooark/nuget-tooark/blob/main/README.md#️-strict-configuration)
and validated at registration, without running FFmpeg: a value out of range stops the application at startup with
`Options.Media.Video.ValueInvalid;{key};{minimum};{maximum}`. The `Action` is applied over the section. Only the first
registration sets the options of the service.

### Options — `Media:Video`

| Option                   | Default                     | What it does                                                           |
| ------------------------ | --------------------------- | ---------------------------------------------------------------------- |
| `FFmpegPath`             | none: `ffmpeg` in `PATH`    | Full path of the ffmpeg executable                                     |
| `FFprobePath`            | none: `ffprobe` in `PATH`   | Full path of the ffprobe executable                                    |
| `MaxInputBytes`          | `4294967296` (4 GiB)        | Largest video, from 1 byte to 1 TiB, checked by the file size          |
| `MaxDurationSeconds`     | `1800` (30 minutes)         | Longest video, from 1 to 86400 seconds, checked in the probe           |
| `MaxWidth`               | `4096`                      | Largest displayed width, from 1 to 16384 pixels, checked in the probe  |
| `MaxHeight`              | `4096`                      | Largest displayed height, from 1 to 16384 pixels, checked in the probe |
| `AllowedContainers`      | `mp4`, `mov`, `webm`, `mkv` | Accepted containers, by content                                        |
| `TimeoutSeconds`         | `7200` (2 hours)            | Longest run of each ffmpeg process, from 1 to 172800 seconds           |
| `ProbeTimeoutSeconds`    | `30`                        | Longest probe, from 1 to 3600 seconds                                  |
| `Threads`                | `0` (ffmpeg decides)        | ffmpeg threads, from 0 to 64                                           |
| `SegmentDurationSeconds` | `6`                         | HLS segment length and keyframe interval, from 1 to 30 seconds         |
| `Preset`                 | `veryfast`                  | libx264 preset, from `ultrafast` to `veryslow`                         |
| `Crf`                    | `23`                        | libx264 constant quality, from 16 to 35                                |
| `MaxFrameRate`           | `60`                        | Highest frame rate of the renditions, from 1 to 240                    |

What each option changes in practice:

- **`FFmpegPath` and `FFprobePath`:** without them, the first `ffmpeg` and `ffprobe` of the `PATH` are used, resolved to
  the full path once. A relative path fails at startup with `Options.Media.Video.PathInvalid`; a path that does not exist
  fails on first use with `Media.Video.BinaryNotFound`.
- **`MaxInputBytes`:** checked by the file size before any process, with `File.SizeExceeded;{limit}` (413). 4 GiB cover
  about 25 minutes of 4K at 30 fps recorded in HEVC by an iPhone (about 170 MB per minute, according to Apple), and much
  more in 1080p.
- **`MaxDurationSeconds`:** checked in the duration the container declares, before encoding, which is the expensive step
  (`Media.Video.DurationExceeded`, 422). The declared duration comes from the file and can lie: the output is also cut at
  it, and without a declared duration (WebM recorded by a browser) at this limit.
- **`MaxWidth` and `MaxHeight`:** checked after the rotation. 4096 fits phone 4K (3840×2160 landscape or 2160×3840
  portrait) and cinema 4K (`Media.Video.DimensionsExceeded`, 422).
- **`AllowedContainers`:** the container is the real one, recognized by the bytes: an AVI or an HLS playlist named
  `video.mp4` is refused with `Media.Video.FormatNotAllowed` (415) before FFmpeg runs. The given list replaces the
  default; names are case-insensitive. A name outside the four fails at startup with
  `Options.Media.Video.ContainerNotSupported`, and an empty list with `Options.Media.Video.ContainersRequired`.
- **`TimeoutSeconds`:** past it, the ffmpeg process is stopped with its children and the processing fails with
  `Media.Video.Timeout` (504), deleting what was written. Two hours are plenty for 30 minutes of video on a slow
  machine; raise it together with `MaxDurationSeconds`.
- **`ProbeTimeoutSeconds`:** the probe reads only the start of the file and takes less than a second; a file made to
  hang ffprobe does not hold the worker longer than this. Past it, the probe fails with the same
  `Media.Video.Timeout` (504).
- **A timeout does not say whether the cause passes.** A busy machine or a slow disk passes; a video too long for the
  limit, or a file made to be slow to decode, times out every time. That is why the timeout is a
  `GatewayTimeoutException` (504), which a worker can retry, and not a refusal of the file: retry a few times, with a
  pause, and then treat the file as refused. If valid videos time out, raise the limit or the worker CPU.
- **`Threads`:** with several videos processed at once on the same machine, a smaller number per video keeps them from
  fighting for the cores. Applies to decoding and to each rendition.
- **`SegmentDurationSeconds`:** also the keyframe interval of every rendition, aligned so the player switches at a
  segment boundary. 6 seconds is Apple's recommendation: shorter segments start and switch faster, with more files and
  more requests.
- **`Preset`:** trades CPU time for file size: at the same quality, a slower preset makes a smaller file. `veryfast` is
  much faster than `medium`, with slightly larger files, which suits a worker processing user uploads. A name outside the
  list, or not in lowercase, fails at startup with `Options.Media.Video.PresetNotSupported`.
- **`Crf`:** lower is better and larger; about every 6 points double or halve the size. At 23 the loss does not show on a
  phone. The bitrate also has a cap per resolution, so the HLS never goes above the bandwidth its playlist declares.
- **`MaxFrameRate`:** a video with more frames, like the 240 fps slow motion of a phone, comes out at 60: above that the
  file grows and many devices do not play the H.264. A video with fewer frames keeps its own.

---

## 🧰 Service

```csharp
public interface IVideoProcessor
{
  Task EnsureAvailableAsync(CancellationToken cancellationToken = default);

  Task<VideoInfo> ProbeAsync(string inputPath, CancellationToken cancellationToken = default);

  Task<VideoProcessResult> ProcessAsync(
    string inputPath,
    string outputDirectory,
    VideoProcessRequest? request = null,
    IProgress<VideoProgress>? progress = null,
    CancellationToken cancellationToken = default);
}
```

- **`EnsureAvailableAsync`** resolves `ffmpeg` and `ffprobe`, runs them once and checks the `libx264` and `aac` encoders.
  It runs by itself on first use; call it when the worker starts or in a health check to see a missing FFmpeg early.
  Only success is remembered: FFmpeg installed after a failure is found on the next call. `libwebp`, for the WebP
  poster, is checked by `ProcessAsync`, only when that poster is requested.
- **`ProbeAsync`** checks the path, the size, the container by its bytes and, after ffprobe, the video stream, the
  dimensions and the duration. It takes less than a second.
- **`ProcessAsync`** takes local file paths (download the upload to a temporary file first) and writes into an
  **empty or new** output folder. On failure, timeout or cancellation, ffmpeg is stopped with its children and everything
  written to the folder is deleted: no half-done rendition is ever left looking complete.

### Request — `VideoProcessRequest`

| Property         | Default                     | What it does                                                         |
| ---------------- | --------------------------- | -------------------------------------------------------------------- |
| `Resolutions`    | `1080`, `720`, `480`, `360` | Renditions by the short side of the frame, from 144 to 4320, up to 8 |
| `Hls`            | `true`                      | Writes the HLS: `hls/master.m3u8` and one folder per rendition       |
| `Mp4`            | `true`                      | Keeps one MP4 per rendition, such as `720p.mp4`                      |
| `Poster`         | `WebP`                      | `WebP`, `Jpeg` or `None`                                             |
| `PosterPosition` | 10% of the duration         | Moment of the poster frame; past the end, the last half second       |

- **Resolutions are the short side:** 720 makes 1280×720 from a 16:9 landscape video and 720×1280 from the same video
  in portrait. The other side follows the aspect ratio, rounded to even (H.264 4:2:0 needs even dimensions).
- **Never upscales:** a resolution above the original is dropped; if all are, one rendition comes out at the original
  size. A 320×240 video with the default request gives only `240p`.
- **Rotation:** phones record landscape and store the rotation; ffmpeg applies it while encoding, so the renditions come
  out upright, without rotation metadata.
- **No metadata:** global metadata and chapters are dropped (`-map_metadata -1`), which removes the location phones
  write in the video, as `Tooark.Media.Image` does with the GPS of photos.
- **One decode:** all renditions come from one ffmpeg process that decodes the original once; the HLS is then packaged by
  copying the MP4s, in seconds. With `Mp4 = false`, the MP4s are written to a work folder and deleted after packaging.
- **Bitrate cap:** CRF with a ceiling of about 0.1 bit per pixel per frame at 30 fps (6.2 Mbit/s in 1080p, 2.8 in 720p,
  1.2 in 480p, 0.7 in 360p), following the frame rate from 0.5× (15 fps or less) to 1.5× (45 fps or more). AAC stereo
  at 128 kbit/s.
- **Poster position:** without a declared duration (WebM recorded by a browser), the default is the start of the video,
  and a position past the real end also falls back to the start, instead of an empty poster.

### Progress

`IProgress<VideoProgress>` receives the stage (`Encoding`, `Packaging`, `Poster`, `Completed`) and, while encoding, the
percentage of the duration and the position. Without a declared duration, the percentage is null.

---

## 📁 Output

```text
<output>/
├── 1080p.mp4                  (Mp4 = true)
├── 720p.mp4
├── poster.webp                (Poster = WebP)
└── hls/                       (Hls = true)
    ├── master.m3u8            master playlist: one entry per rendition, with bandwidth, resolution and codecs
    ├── 1080p/
    │   ├── index.m3u8         rendition playlist (VOD)
    │   ├── init_0.mp4         initialization segment (CMAF)
    │   ├── segment_00000.m4s
    │   └── segment_00001.m4s
    └── 720p/
        └── ...
```

The initialization segment is numbered by the position of the rendition, from the largest (`init_0.mp4`, `init_1.mp4`,
...); with a single rendition it is `init.mp4`.

`VideoProcessResult.Files` lists every file with its path relative to the folder (with `/`), its content type and its
length, ready to upload the whole folder under a prefix:

| Extension | Content type                    |
| --------- | ------------------------------- |
| `.m3u8`   | `application/vnd.apple.mpegurl` |
| `.m4s`    | `video/iso.segment`             |
| `.mp4`    | `video/mp4`                     |
| `.webp`   | `image/webp`                    |
| `.jpg`    | `image/jpeg`                    |

The playlists reference the segments by relative paths, so the folder works from any prefix or domain.

---

## 🔒 Security

FFmpeg decodes untrusted content in native code and has a long history of vulnerabilities in its demuxers and decoders.
Its documentation also describes features that read other files or the network from inside a media file (HLS playlists,
concat lists, image sequences, network protocols). The package narrows what a crafted upload can reach:

| Measure                              | Effect                                                                                                                                              |
| ------------------------------------ | --------------------------------------------------------------------------------------------------------------------------------------------------- |
| Container confirmed by the bytes     | Only MP4, MOV, WebM and MKV reach FFmpeg; a playlist, concat list, AVI or image named `video.mp4` is refused before                                 |
| Forced demuxer                       | `-f mov` or `-f matroska` with `-format_whitelist`: ffmpeg never probes the format nor opens another demuxer                                        |
| File protocol only                   | `-protocol_whitelist file` and the input as `file:<full path>`: no network, no other protocol, not even from inside the file                        |
| No shell                             | `ProcessStartInfo.ArgumentList`, one argument per item, `UseShellExecute = false`                                                                   |
| No user text in arguments            | The input is a checked full path; outputs are fixed names relative to the process working directory, so a `%` in the folder never becomes a pattern |
| Limits before encoding               | Bytes, duration, displayed dimensions, and `-t` with the declared duration on the outputs                                                           |
| Timeout and cancellation stop ffmpeg | `Process.Kill(entireProcessTree: true)`, then the output folder is cleaned                                                                          |
| No standard input, no report files   | stdin closed (`-nostdin`), `FFREPORT` removed from the environment                                                                                  |
| Errors without the native output     | Tooark exceptions with a resource key; the stderr tail (8 KB, control characters removed) stays in `InnerException`                                 |
| Metadata dropped                     | `-map_metadata -1 -map_chapters -1`: no location, device or chapters in the renditions                                                              |

What still depends on the application:

- **Keep FFmpeg updated.** The fixes come with FFmpeg releases and the packages of the distribution; rebuild the image
  regularly.
- **Isolate the worker.** Run it as a non-root user, with CPU and memory limits (cgroups, Kubernetes limits), without
  credentials it does not need and, ideally, without network access beyond the storage. A flaw in a decoder then reaches
  only that worker.
- **Use temporary paths you create.** Download the upload to a file name the application generates; never use the name
  the user sent as a path.

---

## 📝 Usage Examples

### Worker that processes an upload

```csharp
public sealed class VideoWorker(IJobQueue queue, IStorageService storage, IVideoProcessor videos, IVideoRepository repository)
  : BackgroundService
{
  protected override async Task ExecuteAsync(CancellationToken stoppingToken)
  {
    // A missing FFmpeg shows up now, and not on the first job
    await videos.EnsureAvailableAsync(stoppingToken);

    await foreach (var job in queue.ReadAllAsync(stoppingToken))
    {
      var work = Path.Combine(Path.GetTempPath(), $"video-{job.Id:N}");
      var input = Path.Combine(work, "original");
      var output = Path.Combine(work, "output");
      Directory.CreateDirectory(work);

      try
      {
        await using (var original = await storage.DownloadAsync($"uploads/{job.Id}/original", cancellationToken: stoppingToken))
        await using (var file = File.Create(input))
        {
          await original.CopyToAsync(file, stoppingToken);
        }

        var progress = new Progress<VideoProgress>(p => repository.ReportProgress(job.Id, p.Percent));
        var result = await videos.ProcessAsync(input, output, progress: progress, cancellationToken: stoppingToken);

        foreach (var item in result.Files)
        {
          await using var content = File.OpenRead(Path.Combine(output, item.Path));
          await storage.UploadAsync($"videos/{job.Id}/{item.Path}", content, item.ContentType, cancellationToken: stoppingToken);
        }

        await repository.MarkReadyAsync(job.Id, result.HlsMasterPlaylist!, result.Poster?.Path, result.Source.Duration, stoppingToken);
      }
      catch (TooarkException exception) when ((int)exception.GetStatusCode() < 500)
      {
        // The video itself is the problem (format, limits, damaged): trying again does not help
        await repository.MarkRejectedAsync(job.Id, exception.Message, stoppingToken);
      }
      catch (TooarkException) when (job.Attempt < 3)
      {
        // Timeout (504) or a failure of the machine: queue it again, a limited number of times
        await queue.RequeueAsync(job with { Attempt = job.Attempt + 1 }, TimeSpan.FromMinutes(5), stoppingToken);
      }
      catch (TooarkException exception)
      {
        // It failed on every attempt: treat it as refused
        await repository.MarkRejectedAsync(job.Id, exception.Message, stoppingToken);
      }
      finally
      {
        Directory.Delete(work, recursive: true);
      }
    }
  }
}
```

`IJobQueue` and `IVideoRepository` are the application's; `IStorageService` comes from
[`Tooark.Storage`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage/README.md), whose direct upload lets
the browser send large videos straight to the bucket.

### Checking the upload before queueing

```csharp
var info = await videos.ProbeAsync(path, cancellationToken);

// info.Duration, info.Width, info.Height, info.VideoCodec: refused here when out of the limits
```

---

## 📺 Serving HLS

### Players

- **Safari** (macOS and iOS) plays HLS natively: `<video src=".../hls/master.m3u8">`.
- **Browsers without native HLS** need a JavaScript player over Media Source Extensions: [hls.js](https://github.com/video-dev/hls.js),
  [Video.js](https://videojs.com) (which uses it) or [Shaka Player](https://github.com/shaka-project/shaka-player).
- **Android and iOS apps** play HLS natively (ExoPlayer/Media3 and AVPlayer).
- The **MP4** works anywhere with a plain `<video src>`, as a fallback or for download; the storage must answer `Range`
  requests, which S3 and Google Cloud Storage do.

```html
<video id="player" controls poster="https://cdn.example.com/videos/123/poster.webp"></video>
<script src="https://cdn.jsdelivr.net/npm/hls.js@1"></script>
<script>
  const video = document.getElementById("player");
  const source = "https://cdn.example.com/videos/123/hls/master.m3u8";
  if (video.canPlayType("application/vnd.apple.mpegurl")) {
    video.src = source;
  } else if (Hls.isSupported()) {
    const hls = new Hls();
    hls.loadSource(source);
    hls.attachMedia(video);
  }
</script>
```

### CORS

A JavaScript player downloads the playlists and segments with `fetch`/XHR, so the bucket or the CDN must answer CORS
for the page origin: `GET` and `HEAD`, the `Range` header allowed, and `Content-Length`/`Content-Range` exposed. Native
Safari playback does not need CORS. Upload each file with the content type of `VideoProcessResult.Files`: a playlist
served as `application/octet-stream` is refused by some players.

### Caching

The output is VOD: the playlists and segments never change after processing. Cache them for a long time at the CDN
(`Cache-Control: public, max-age=31536000, immutable`); to replace a video, process it into a new prefix.

### Private videos

A signed URL per file does not work on its own: the master playlist references the rendition playlists, and those the
segments, by **relative** paths, which the player resolves without the signature. The usual options:

- **Signed cookies:** the CDN accepts a cookie signed by the application that covers the whole prefix
  (`videos/123/*`). Amazon CloudFront has signed cookies; Google Cloud CDN has signed cookies too. The page and the CDN
  need the same parent domain for the cookie to be sent.
- **Playlist rewriting:** the application serves the playlists itself, after checking access, rewriting each URI to a
  short-lived signed URL of the storage; the segments go straight from the bucket. The playlists are small text files.
- **Proxy:** the application streams everything after checking access. Simple, but all the traffic goes through it.

---

## ⚖️ Licenses

- **FFmpeg is not distributed by this package.** Whoever installs it (the machine, the container image) receives it
  under its own license. FFmpeg is LGPL 2.1 or later, but builds with GPL components, such as `libx264`, which the
  package needs, are **GPL** as a whole; the builds of Debian, Ubuntu, Alpine and gyan.dev are of this kind.
- The package runs FFmpeg as a separate program, through its command line, and does not link it. Distributing an image
  that contains FFmpeg is distributing FFmpeg: keep its license and the source offer that the GPL asks for, which the
  distribution packages already cover.
- **H.264 and AAC are covered by patents** licensed through pools. Whether a license is needed depends on the use and the
  jurisdiction; check with your legal team.

This section describes the licenses; it is not legal advice. Tooark itself is BSD-3-Clause.

---

## 📋 Dependencies

- [`Tooark.Exceptions`](https://www.nuget.org/packages/Tooark.Exceptions) 5.x
- [`Tooark.Utils`](https://www.nuget.org/packages/Tooark.Utils) 5.x (container recognition by the bytes)
- [`Microsoft.Extensions.Options.ConfigurationExtensions`](https://www.nuget.org/packages/Microsoft.Extensions.Options.ConfigurationExtensions)
- FFmpeg (`ffmpeg` and `ffprobe`), installed by the application, with `libx264`, `aac` and, for the WebP poster, `libwebp`

---

## 🎯 Best Practices

- Process in a worker; use `ProbeAsync` before queueing and `EnsureAvailableAsync` when the worker starts.
- Give each job its own temporary folder, and delete it at the end, success or not.
- Upload the files with the content type of the result, and cache them for a long time at the CDN.
- Size `TimeoutSeconds` and the worker CPU for the longest video accepted, and use `Threads` when one machine runs
  several jobs.
- Retry a job that fails with a 5xx (`Media.Video.Timeout` included) a limited number of times, and refuse the file
  on a 4xx.
- Keep FFmpeg updated and the worker isolated.

---

## ⚠️ Error Codes and Solutions

| Key                                         | Exception (status)                    | Cause and solution                                                                                          |
| ------------------------------------------- | ------------------------------------- | ----------------------------------------------------------------------------------------------------------- |
| `File.SizeExceeded;{limit}`                 | `PayloadTooLargeException` (413)      | The video is larger than `MaxInputBytes`.                                                                   |
| `Media.Video.Empty`                         | `BadRequestException` (400)           | The file is empty.                                                                                          |
| `Media.Video.FormatNotAllowed;{format}`     | `UnsupportedMediaTypeException` (415) | The real format is not an accepted container.                                                               |
| `Media.Video.Invalid`                       | `UnprocessableEntityException` (422)  | ffprobe could not read the file; the stderr tail is in `InnerException`.                                    |
| `Media.Video.NoVideoStream`                 | `UnprocessableEntityException` (422)  | The file has no video stream (an audio file, for example).                                                  |
| `Media.Video.DimensionsExceeded`            | `UnprocessableEntityException` (422)  | Displayed width or height above `MaxWidth` or `MaxHeight`.                                                  |
| `Media.Video.DurationExceeded`              | `UnprocessableEntityException` (422)  | Declared duration above `MaxDurationSeconds`.                                                               |
| `Media.Video.Timeout;{seconds}`             | `GatewayTimeoutException` (504)       | ffmpeg or ffprobe took longer than the limit and was stopped; the output was deleted.                       |
| `Media.Video.ProcessingFailed`              | `InternalServerErrorException` (500)  | ffmpeg failed: encoding, HLS or poster (disk full, for example); the stderr tail is in `InnerException`.    |
| `Media.Video.BinaryNotFound;{binary}`       | `InternalServerErrorException` (500)  | ffmpeg or ffprobe was not found or does not run: install FFmpeg or set the paths.                           |
| `Media.Video.EncoderNotAvailable;{encoder}` | `InternalServerErrorException` (500)  | The installed FFmpeg lacks `libx264`, `aac` or `libwebp`: install a full build, or use the JPEG poster.     |
| `Media.Video.InputNotFound`                 | `InternalServerErrorException` (500)  | The input path does not exist.                                                                              |
| `Media.Video.PathInvalid`                   | `InternalServerErrorException` (500)  | A path is relative, has control characters, or the output path is a file.                                   |
| `Media.Video.OutputDirectoryNotEmpty`       | `InternalServerErrorException` (500)  | The output folder already has content: use a new or empty folder.                                           |
| `Media.Video.OutputRequired`                | `BadRequestException` (400)           | The request turned off both HLS and MP4.                                                                    |
| `Media.Video.Resolution*`                   | `BadRequestException` (400)           | No resolution, more than 8, or one out of 144 to 4320.                                                      |
| `Media.Video.PosterInvalid`                 | `BadRequestException` (400)           | Poster format not supported or negative position.                                                           |
| `Options.Media.Video.ValueInvalid`          | `InternalServerErrorException` (500)  | An option is out of range; the message has the key and the range.                                           |
| `Options.Media.Video.PathInvalid`           | `InternalServerErrorException` (500)  | `FFmpegPath` or `FFprobePath` is not a full path.                                                           |
| `Options.Media.Video.ContainerNotSupported` | `InternalServerErrorException` (500)  | `AllowedContainers` has a name outside `mp4`, `mov`, `webm` and `mkv`.                                      |
| `Options.Media.Video.ContainersRequired`    | `InternalServerErrorException` (500)  | `AllowedContainers` is empty.                                                                               |
| `Options.Media.Video.PresetNotSupported`    | `InternalServerErrorException` (500)  | `Preset` is not a libx264 preset.                                                                           |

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
