# Tooark.Media.Video

Library that turns one uploaded video into streaming renditions by calling the ffmpeg and ffprobe the application installs: probe with container and codec allowlists and limits, HLS with CMAF segments and MP4 per resolution in H.264 and AAC (HDR tone mapped to SDR, plus an optional HEVC HDR series), and a WebP poster.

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
- [HDR](#-hdr)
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

- **H.264 and AAC:** the video and audio codecs every browser and device decodes in hardware. A video recorded in HDR
  (PQ or HLG, as iPhones and most recent Android phones record) has its tones converted to SDR, so the colors do not
  come out washed out.
- **HDR series, optional:** with `HdrOutput`, an HDR video also comes out in HEVC (H.265) 10-bit with its PQ or HLG, in
  the same HLS, and the player picks the series it can play (see [HDR](#-hdr)).
- **MP4 per resolution:** one file per rendition, with the index at the start, for download or a plain `<video>` tag.
- **HLS with CMAF segments:** a master playlist that lists the renditions, and per rendition a playlist and short fMP4
  segments. The player picks the rendition by the available bandwidth and switches in the middle of the video. Safari
  plays HLS natively; browsers without native HLS use a JavaScript player such as hls.js.
- **A poster:** the frame shown before playback, in WebP or JPEG.

| Piece                 | What it does                                                                                             |
| --------------------- | -------------------------------------------------------------------------------------------------------- |
| `IVideoProcessor`     | `EnsureAvailableAsync` checks FFmpeg; `ProbeAsync` analyzes a video; `ProcessAsync` makes the renditions |
| `VideoProcessRequest` | Resolutions, outputs (HLS, MP4) and poster of one processing                                             |
| `VideoInfo`           | What the probe found: container, duration, displayed size, rotation, codecs, dynamic range, frame rate   |
| `VideoProcessResult`  | The renditions, the HLS master playlist, the poster and every file written, with its content type        |
| `VideoProgress`       | Stage and percentage, reported while ffmpeg encodes                                                      |
| `MediaVideoOptions`   | Options of the `Media:Video` section: binaries, limits, containers, codecs, encoding, HDR, startup check |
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

FFmpeg is installed apart, with `ffmpeg` and `ffprobe` in the `PATH` or at the paths in the options. The build needs:

- the `libx264` and `aac` encoders;
- the `zscale` and `tonemap` filters, which convert an HDR video to SDR (`zscale` comes from the zimg library);
- the `libx265` encoder, only with `HdrOutput`;
- the `libwebp` encoder, only for the WebP poster.

The FFmpeg packages of Debian, Ubuntu and Alpine have all of them, and so does the gyan.dev build on Windows; on macOS,
the regular Homebrew `ffmpeg` lacks zimg and WebP (see below). The package was tested with FFmpeg 9.0.2 and 8.0.1; the
repository runs its FFmpeg tests only with FFmpeg 6.1 or newer. To check a build:
`ffmpeg -hide_banner -filters | grep -E "zscale|tonemap"` and `ffmpeg -hide_banner -encoders | grep -E "libx264|libx265|libwebp"`.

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
brew install ffmpeg-full
```

The regular `ffmpeg` formula has no zimg (the `zscale` filter) nor WebP; `ffmpeg-full` has both, and `libx265`. It is
installed outside the `PATH` (keg-only): set `FFmpegPath` and `FFprobePath` to `$(brew --prefix ffmpeg-full)/bin/ffmpeg`
and `.../ffprobe`, or add that folder to the `PATH`.

With `CheckOnStartup` on (the default), a missing binary, encoder or filter stops the application at startup, with
`Media.Video.BinaryNotFound`, `Media.Video.EncoderNotAvailable` or `Media.Video.FilterNotAvailable`. With it off, or in
an application without the generic host, the check runs on first use.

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
      "AllowedVideoCodecs": [
        "h264",
        "hevc",
        "vp8",
        "vp9",
        "av1",
        "mpeg4",
        "prores"
      ],
      "AllowedAudioCodecs": [
        "aac",
        "mp3",
        "opus",
        "vorbis",
        "flac",
        "alac",
        "ac3",
        "eac3",
        "pcm"
      ],
      "TimeoutSeconds": 7200,
      "ProbeTimeoutSeconds": 30,
      "Threads": 0,
      "SegmentDurationSeconds": 6,
      "Preset": "veryfast",
      "Crf": 23,
      "MaxFrameRate": 60,
      "HdrOutput": false,
      "HdrSdrFallback": true,
      "HdrCrf": 28,
      "CheckOnStartup": true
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

The section is read at registration with the
[strict configuration](https://github.com/Tooark/nuget-tooark/blob/main/README.md#️-strict-configuration): an unknown
key fails there. The `Action` is applied over the section. The values are checked when the application starts
(`ValidateOnStart`), with the final options, without running FFmpeg: a value out of range stops the application from
starting with `Options.Media.Video.ValueInvalid;{key};{minimum};{maximum}`. Without a host, the failure comes on the
first injection of the service. To get the failure right after building the container, call
`provider.GetService<IStartupValidator>()?.Validate()`. Only the first registration sets the options of the service:
the second call only checks its own section. `CheckOnStartup` also comes from the final options.

The limits of the ranges are public constants of `MediaVideoOptions`, for an application that checks its own settings
against them: `MaximumInputBytes`, `MaximumDurationSeconds`, `MaximumDimension`, `MaximumTimeoutSeconds`,
`MaximumProbeTimeoutSeconds`, `MaximumThreads`, `MaximumSegmentDurationSeconds`, `MinimumCrf`, `MaximumCrf` and
`MaximumFrameRate`.

### Where the options come from

The options add up from three places and are checked together when the application starts. The value checked at start
holds until the application restarts: a configuration reload after the start, such as an `appsettings.json` edited
while the application runs, reaches neither the options, not even through `IOptionsMonitor<T>`, nor the services, is
not checked and does not bring down the application.

**1. The section** (`appsettings.json` or another configuration source):

```csharp
builder.Services.AddTooarkMediaVideo(builder.Configuration);
```

**2. The `Action` of the registration**, which runs after the section is read:

```csharp
builder.Services.AddTooarkMediaVideo(builder.Configuration, options => options.MaxDurationSeconds = 600);
```

**3. A separate `services.Configure` or `PostConfigure`**, such as one from an application module:

```csharp
using Tooark.Media.Video.Options;

builder.Services.AddTooarkMediaVideo(builder.Configuration);

builder.Services.PostConfigure<MediaVideoOptions>(options => options.CheckOnStartup = false);
```

A `services.Configure` registered before `AddTooarkMediaVideo` runs before the section is read: a key that is also in
the section keeps the section's value. A `Configure` registered after it and a `PostConfigure` apply on top of it.

### Options — `Media:Video`

| Option                   | Default                     | What it does                                                              |
| ------------------------ | --------------------------- | ------------------------------------------------------------------------- |
| `FFmpegPath`             | none: `ffmpeg` in `PATH`    | Full path of the ffmpeg executable                                        |
| `FFprobePath`            | none: `ffprobe` in `PATH`   | Full path of the ffprobe executable                                       |
| `MaxInputBytes`          | `4294967296` (4 GiB)        | Largest video, from 1 byte to 1 TiB, checked by the file size             |
| `MaxDurationSeconds`     | `1800` (30 minutes)         | Longest video, from 1 to 86400 seconds, checked in the probe              |
| `MaxWidth`               | `4096`                      | Largest displayed width, from 1 to 16384 pixels, checked in the probe     |
| `MaxHeight`              | `4096`                      | Largest displayed height, from 1 to 16384 pixels, checked in the probe    |
| `AllowedContainers`      | `mp4`, `mov`, `webm`, `mkv` | Accepted containers, by content                                           |
| `AllowedVideoCodecs`     | the seven supported         | Accepted video codecs, and the only video decoders that open the file     |
| `AllowedAudioCodecs`     | the nine supported          | Accepted audio codecs, and the only audio decoders that open the file     |
| `TimeoutSeconds`         | `7200` (2 hours)            | Longest run of each ffmpeg process, from 1 to 172800 seconds              |
| `ProbeTimeoutSeconds`    | `30`                        | Longest probe, from 1 to 3600 seconds                                     |
| `Threads`                | `0` (ffmpeg decides)        | ffmpeg threads, from 0 to 64                                              |
| `SegmentDurationSeconds` | `6`                         | HLS segment length and keyframe interval, from 1 to 30 seconds            |
| `Preset`                 | `veryfast`                  | libx264 preset (and libx265 in the HDR series), `ultrafast` to `veryslow` |
| `Crf`                    | `23`                        | libx264 constant quality, from 16 to 35                                   |
| `MaxFrameRate`           | `60`                        | Highest frame rate of the renditions, from 1 to 240                       |
| `HdrOutput`              | `false`                     | Also delivers an HDR video in an HEVC 10-bit series                       |
| `HdrSdrFallback`         | `true`                      | Keeps the SDR series next to the HDR one                                  |
| `HdrCrf`                 | `28`                        | libx265 constant quality of the HDR series, from 16 to 35                 |
| `CheckOnStartup`         | `true`                      | Checks FFmpeg when the host starts                                        |

What each option changes in practice:

- **`FFmpegPath` and `FFprobePath`:** without them, the first `ffmpeg` and `ffprobe` of the `PATH` are used, resolved to
  the full path once. A relative path fails at startup with `Options.Media.Video.PathInvalid`; a path that does not exist
  fails with `Media.Video.BinaryNotFound` when the host starts (`CheckOnStartup`), or on first use.
- **`MaxInputBytes`:** checked by the file size before any process, with `File.SizeExceeded;{limit}` (413). 4 GiB cover
  about 25 minutes of 4K at 30 fps recorded in HEVC by an iPhone (about 170 MB per minute, according to Apple), and much
  more in 1080p.
- **`MaxDurationSeconds`:** checked in the duration the container declares, before encoding, which is the expensive step
  (`Media.Video.DurationExceeded`, 422). The declared duration comes from the file and can lie: the output is also cut at
  it, and without a declared duration (WebM recorded by a browser) at this limit.
- **`MaxWidth` and `MaxHeight`:** checked on the displayed size, after the rotation and the pixel aspect ratio (a
  1440×1080 video with 4:3 pixels counts, and comes out, as 1920×1080). 4096 fits phone 4K (3840×2160 landscape or 2160×3840
  portrait) and cinema 4K (`Media.Video.DimensionsExceeded`, 422).
- **`AllowedContainers`:** the container is the real one, recognized by the bytes: an AVI or an HLS playlist named
  `video.mp4` is refused with `Media.Video.FormatNotAllowed` (415) before FFmpeg runs. The given list replaces the
  default; names are case-insensitive. A name outside the four fails at startup with
  `Options.Media.Video.ContainerNotSupported`, and an empty list with `Options.Media.Video.ContainersRequired`.
- **`AllowedVideoCodecs` and `AllowedAudioCodecs`:** inside an accepted container, a video can still be in any codec
  FFmpeg knows, and each decoder is more native code reading a file from outside. Only the decoders of these codecs open
  the file, in the probe too (`-codec_whitelist`): a video or audio in another codec is refused with
  `Media.Video.CodecNotAllowed;{codec}` (415) before encoding. The probe opens **every stream** of the file, not only the
  video and audio that become renditions, so a subtitle track, an embedded cover picture or a second audio track in a
  codec outside the lists also refuses the file, with the decoder name (`srt`, `mov_text`, `png`). A data track with no
  decoder, such as the timecode of cameras, does not count. Supported video: `h264`, `hevc`, `vp8`, `vp9`, `av1`,
  `mpeg4` and `prores`; audio: `aac`, `mp3`, `opus`, `vorbis`, `flac`, `alac`, `ac3`, `eac3` and `pcm` (uncompressed,
  integer or floating point). The given list replaces the default; names are case-insensitive. A name outside the
  supported ones fails at startup with `Options.Media.Video.CodecNotSupported`, and an empty list with
  `Options.Media.Video.CodecsRequired`. A video without audio passes with any list; the accepted audio becomes AAC.
- **`TimeoutSeconds`:** past it, the ffmpeg process is stopped with its children and the processing fails with
  `Media.Video.Timeout` (504), deleting what was written. A child process that keeps the output open does not hold the
  work beyond the limit. It applies to each run: with the HDR series, the SDR and the
  HDR encodings have the limit each. Two hours cover 30 minutes of 1080p video in H.264 with room to spare; the HDR
  series and a 4K original take much longer (in the measurement of the [HDR](#-hdr) section, 30 minutes of 4K would
  take about 96 minutes in the HDR run, on 12 threads). Measure on the worker machine and raise it together with
  `MaxDurationSeconds`.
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
  much faster than `medium`, with slightly larger files, which suits a worker processing user uploads. The name is
  case-insensitive (`VeryFast` means `veryfast`), and a name outside the list fails at startup with
  `Options.Media.Video.PresetNotSupported`.
- **`Crf`:** lower is better and larger; about every 6 points double or halve the size. At 23 the loss does not show on a
  phone. The bitrate also has a cap per resolution, so the HLS never goes above the bandwidth its playlist declares.
- **`MaxFrameRate`:** a video with more frames, like the 240 fps slow motion of a phone, comes out at 60: above that the
  file grows and many devices do not play the H.264. A video with fewer frames keeps its own.
- **`HdrOutput`:** off, an HDR video comes out only in SDR H.264, with the tones converted: it plays on any screen. On,
  it also comes out in an HDR series (`1080p-hdr`, `720p-hdr`, ...) in HEVC Main 10, encoded in its own ffmpeg run that
  takes about twice the SDR one, and FFmpeg needs `libx265`. An SDR video comes out only in SDR, since it has no HDR
  to deliver. Details in [HDR](#-hdr).
- **`HdrSdrFallback`:** on, the HDR video comes out in both series, and a player that does not play HEVC in HDR (a
  browser on a computer without HEVC hardware decoding, for example) gets the SDR one. Off, only the HDR series comes
  out, and that player gets no video. Without `HdrOutput`, it has no effect.
- **`HdrCrf`:** like `Crf`, lower is better and larger. HEVC reaches the same quality with fewer bits, and 28 in libx265
  is close to 23 in libx264. The HDR series uses the same `Preset` and the same bitrate cap per resolution.
- **`CheckOnStartup`:** the registration adds a hosted service (`IHostedService`) that, with the option on in the
  final options, calls `EnsureAvailableAsync` when the host starts: without the full FFmpeg (binaries, encoders,
  filters, and `libx265` with `HdrOutput`), the application does not start. Every application that registers the
  package needs that FFmpeg, an API that only calls `ProbeAsync` included. Turn it off in an application that
  registers the package but does not process videos, in the section, in the `Action` or in a separate `Configure`; the
  check then runs on first use.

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

- **`EnsureAvailableAsync`** resolves `ffmpeg` and `ffprobe`, runs them once and checks the `libx264` and `aac`
  encoders, the `zscale` and `tonemap` filters and, with `HdrOutput`, the `libx265` encoder. With `CheckOnStartup`, it
  runs when the host starts; otherwise on first use. Call it in a health check if you want. Only success is remembered:
  FFmpeg installed after a failure is found on the next call. `libwebp`, for the WebP poster, is checked by
  `ProcessAsync`, only when that poster is requested.
- **`ProbeAsync`** checks the path, the size, the container by its bytes and, after ffprobe, the codecs, the video
  stream, the dimensions and the duration, and reports the dynamic range (`Sdr`, `Pq` or `Hlg`). It takes less than a
  second.
- **`ProcessAsync`** takes local file paths (download the upload to a temporary file first) and writes into an
  **empty or new** output folder. Both paths are checked before the video is opened and before ffmpeg runs, so a wrong
  output folder fails right away; the folder is only created after the probe, and a refused video leaves none behind. On
  failure, timeout or cancellation, ffmpeg is stopped with its children and everything written to the folder is deleted:
  no half-done rendition is ever left looking complete.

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
- **One decode per series:** the renditions of a series come from one ffmpeg process that decodes the original once
  (the HDR series has its own process); the HLS is then packaged by copying the MP4s, in seconds. With `Mp4 = false`, the
  MP4s are written to a work folder (`.tooark-work`, inside the output folder) and deleted after packaging. If the
  folder cannot be deleted (a file in use by an antivirus, for example), the result is delivered anyway and the folder
  stays: skip it when publishing the output.
- **Bitrate cap:** CRF with a ceiling of about 0.1 bit per pixel per frame at 30 fps (6.2 Mbit/s in 1080p, 2.8 in 720p,
  1.2 in 480p, 0.7 in 360p), following the frame rate from 0.5× (15 fps or less) to 1.5× (45 fps or more). AAC stereo
  at 128 kbit/s.
- **Poster position:** without a declared duration (WebM recorded by a browser), the default is the start of the video,
  and a position past the real end also falls back to the start, instead of an empty poster.

### Progress

`IProgress<VideoProgress>` receives the stage (`Encoding`, `Packaging`, `Poster`, `Completed`) and, while encoding, the
percentage of the duration and the position. Without a declared duration, the percentage is null. With both series
(`HdrOutput` and `HdrSdrFallback`), each run takes half of the percentage: the SDR one goes from 0 to 50, and the HDR
one from 50 to 100. Within a run, the percentage never goes back. Progress is informative: an exception thrown by `Report` is ignored and does not stop the
processing.

---

## 📁 Output

```text
<output>/
├── 1080p.mp4                  (Mp4 = true)
├── 720p.mp4
├── poster.webp                (Poster = WebP)
└── hls/                       (Hls = true)
    ├── master.m3u8            master playlist: one entry per rendition, with bandwidth, resolution, codecs and VIDEO-RANGE
    ├── 1080p/
    │   ├── index.m3u8         rendition playlist (VOD)
    │   ├── init_0.mp4         initialization segment (CMAF)
    │   ├── segment_00000.m4s
    │   └── segment_00001.m4s
    └── 720p/
        └── ...
```

The initialization segment is numbered by the position of the rendition, from the largest (`init_0.mp4`, `init_1.mp4`,
...), the SDR series first and then the HDR one; with a single rendition it is `init.mp4`. With the HDR series, the
renditions `1080p-hdr.mp4` and `hls/1080p-hdr/` and so on come next to the SDR ones (alone, with `HdrSdrFallback` off).

`VideoProcessResult.Renditions` lists the SDR series first and then the HDR one; each rendition has `DynamicRange`
(`Sdr`, `Pq` or `Hlg`) and `VideoCodec` (`h264` or `hevc`).

`VideoProcessResult.Files` lists every file with its path relative to the folder (with `/`), its content type and its
length, ready to upload the whole folder under a prefix. `MimeType` carries the same value as `ContentType`, with the
name the variants of `Tooark.Media.Image` use:

| Extension | Content type                    |
| --------- | ------------------------------- |
| `.m3u8`   | `application/vnd.apple.mpegurl` |
| `.m4s`    | `video/iso.segment`             |
| `.mp4`    | `video/mp4`                     |
| `.webp`   | `image/webp`                    |
| `.jpg`    | `image/jpeg`                    |

The playlists reference the segments by relative paths, so the folder works from any prefix or domain.

---

## 🌈 HDR

Most recent phones record in HDR by default: iPhones in HLG (with Dolby Vision on top), many Android phones in HLG or
PQ (HDR10). `VideoInfo.DynamicRange` tells which one, by the transfer the video declares.

- **Always: tones converted to SDR.** H.264 at 8 bits would show the PQ or HLG signal as if it were BT.709, with the
  colors washed out. The `zscale` filter takes the video to linear light with the transfer, primaries, matrix and range of
  the original, changes the primaries to BT.709, `tonemap` compresses the highlights with the Hable curve, and the video
  comes back to BT.709 at 8 bits, tagged as BT.709. The video is first scaled to the largest rendition, so a 4K original
  does not go through the floating-point step at 4K: in a measurement on a 12-thread machine, 10 seconds of 4K HLG into
  four renditions took 16 seconds with the conversion and 12 without. The poster is converted the same way.
- **With `HdrOutput`: an HDR series.** The HDR video also comes out in HEVC Main 10 (`libx265`), with the `hvc1` tag that
  Safari and Apple devices need, the PQ or HLG transfer and the BT.2020 colors of the original, the main tier, and
  keyframes at the same instants as the SDR series, so both have segments that start together. In the tests with FFmpeg
  9.0.2, the HDR10 metadata of the original (mastering display, content light level) went along to the HDR series;
  Dolby Vision does not: what comes out is its HDR base. In the same measurement, the HDR series took about twice the SDR one; the two series in the same
  ffmpeg process took longer than the sum, which is why each has its own run.
- **The master playlist tells the player which series it can play.** FFmpeg writes no `CODECS` for HEVC nor any
  `VIDEO-RANGE`; the package adds `VIDEO-RANGE=SDR`, `PQ` or `HLG` to every rendition and the `CODECS` of the HEVC
  renditions, read from the MP4 itself (`hvc1.2.4.L123.90,mp4a.40.2`). A player that does not decode HEVC skips those
  renditions; Apple devices with an HDR screen pick the HDR series.
- **Where HDR plays:** Safari on macOS and iOS, the Android and iOS apps with HEVC, and Chrome and Edge on computers
  with HEVC hardware decoding. A player without HEVC plays the SDR series, with `HdrSdrFallback` (the default).

---

## 🔒 Security

FFmpeg decodes untrusted content in native code and has a long history of vulnerabilities in its demuxers and decoders.
Its documentation also describes features that read other files or the network from inside a media file (HLS playlists,
concat lists, image sequences, network protocols). The package narrows what a crafted upload can reach:

| Measure                              | Effect                                                                                                                                              |
| ------------------------------------ | --------------------------------------------------------------------------------------------------------------------------------------------------- |
| Container confirmed by the bytes     | Only MP4, MOV, WebM and MKV reach FFmpeg; a playlist, concat list, AVI or image named `video.mp4` is refused before                                 |
| Forced demuxer                       | `-f mov` or `-f matroska` with `-format_whitelist`: ffmpeg never probes the format nor opens another demuxer                                        |
| Decoders of the accepted codecs only | `-codec_whitelist` on every input: no other decoder opens the file, not even in the probe; a stream in another codec refuses the file (415)         |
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
    // FFmpeg was already checked when the host started (CheckOnStartup)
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

// info.Duration, info.Width, info.Height, info.VideoCodec, info.DynamicRange: refused here when out of the limits or
// in a codec outside the lists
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
<video
  id="player"
  controls
  poster="https://cdn.example.com/videos/123/poster.webp"
></video>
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
- **H.264, HEVC and AAC are covered by patents** licensed through pools; HEVC, used only by the HDR series, has more
  than one pool. Whether a license is needed depends on the use and the jurisdiction; check with your legal team.
- `libx265`, needed only with `HdrOutput`, is GPL like `libx264`.

This section describes the licenses; it is not legal advice. Tooark itself is BSD-3-Clause.

---

## 📋 Dependencies

- [`Tooark.Exceptions`](https://www.nuget.org/packages/Tooark.Exceptions) 5.x
- [`Tooark.Utils`](https://www.nuget.org/packages/Tooark.Utils) 5.x (container recognition by the bytes)
- [`Microsoft.Extensions.Hosting.Abstractions`](https://www.nuget.org/packages/Microsoft.Extensions.Hosting.Abstractions) (the startup check)
- [`Microsoft.Extensions.Options.ConfigurationExtensions`](https://www.nuget.org/packages/Microsoft.Extensions.Options.ConfigurationExtensions)
- FFmpeg (`ffmpeg` and `ffprobe`), installed by the application, with `libx264`, `aac`, `zscale` and `tonemap`; with
  `HdrOutput`, `libx265`; for the WebP poster, `libwebp`

---

## 🎯 Best Practices

- Process in a worker; use `ProbeAsync` before queueing, and keep `CheckOnStartup` on where videos are processed.
- Give each job its own temporary folder, and delete it at the end, success or not.
- Upload the files with the content type of the result, and cache them for a long time at the CDN.
- Size `TimeoutSeconds` and the worker CPU for the longest video accepted, and use `Threads` when one machine runs
  several jobs. With `HdrOutput`, count on the HDR run too.
- Retry a job that fails with a 5xx (`Media.Video.Timeout` included) a limited number of times, and refuse the file
  on a 4xx.
- Keep FFmpeg updated and the worker isolated.

---

## ⚠️ Error Codes and Solutions

| Key                                         | Exception (status)                    | Cause and solution                                                                                                                      |
| ------------------------------------------- | ------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------- |
| `File.SizeExceeded;{limit}`                 | `PayloadTooLargeException` (413)      | The video is larger than `MaxInputBytes`.                                                                                               |
| `Media.Video.Empty`                         | `BadRequestException` (400)           | The file is empty.                                                                                                                      |
| `Media.Video.FormatNotAllowed;{format}`     | `UnsupportedMediaTypeException` (415) | The real format is not an accepted container.                                                                                           |
| `Media.Video.CodecNotAllowed;{codec}`       | `UnsupportedMediaTypeException` (415) | A stream of the file (video, audio, subtitle, cover picture) is in a codec outside the lists; the message has the codec or the decoder. |
| `Media.Video.Invalid`                       | `UnprocessableEntityException` (422)  | ffprobe could not read the file; the stderr tail is in `InnerException`.                                                                |
| `Media.Video.NoVideoStream`                 | `UnprocessableEntityException` (422)  | The file has no video stream (an audio file, for example).                                                                              |
| `Media.Video.DimensionsExceeded`            | `UnprocessableEntityException` (422)  | Displayed width or height above `MaxWidth` or `MaxHeight`.                                                                              |
| `Media.Video.DurationExceeded`              | `UnprocessableEntityException` (422)  | Declared duration above `MaxDurationSeconds`.                                                                                           |
| `Media.Video.Timeout;{seconds}`             | `GatewayTimeoutException` (504)       | ffmpeg or ffprobe took longer than the limit and was stopped; the output was deleted.                                                   |
| `Media.Video.ProcessingFailed`              | `InternalServerErrorException` (500)  | ffmpeg failed (encoding, HLS or poster, disk full, for example), or the master playlist could not be completed; see `InnerException`.   |
| `Media.Video.BinaryNotFound;{binary}`       | `InternalServerErrorException` (500)  | ffmpeg or ffprobe was not found or does not run: install FFmpeg or set the paths.                                                       |
| `Media.Video.EncoderNotAvailable;{encoder}` | `InternalServerErrorException` (500)  | The installed FFmpeg lacks `libx264`, `aac`, `libx265` (with `HdrOutput`) or `libwebp`: install a full build, or use the JPEG poster.   |
| `Media.Video.FilterNotAvailable;{filter}`   | `InternalServerErrorException` (500)  | The installed FFmpeg lacks `zscale` or `tonemap`: install a build with zimg.                                                            |
| `Media.Video.InputNotFound`                 | `InternalServerErrorException` (500)  | The input path does not exist.                                                                                                          |
| `Media.Video.PathInvalid`                   | `InternalServerErrorException` (500)  | A path is relative, has control characters, or the output path is a file.                                                               |
| `Media.Video.OutputDirectoryNotEmpty`       | `InternalServerErrorException` (500)  | The output folder already has content: use a new or empty folder.                                                                       |
| `Media.Video.OutputRequired`                | `BadRequestException` (400)           | The request turned off both HLS and MP4.                                                                                                |
| `Media.Video.Resolution*`                   | `BadRequestException` (400)           | No resolution, more than 8, or one out of 144 to 4320.                                                                                  |
| `Media.Video.PosterInvalid`                 | `BadRequestException` (400)           | Poster format not supported or negative position.                                                                                       |
| `Options.Media.Video.ValueInvalid`          | `InternalServerErrorException` (500)  | An option is out of range; the message has the key and the range.                                                                       |
| `Options.Media.Video.PathInvalid`           | `InternalServerErrorException` (500)  | `FFmpegPath` or `FFprobePath` is not a full path.                                                                                       |
| `Options.Media.Video.ContainerNotSupported` | `InternalServerErrorException` (500)  | `AllowedContainers` has a name outside `mp4`, `mov`, `webm` and `mkv`.                                                                  |
| `Options.Media.Video.ContainersRequired`    | `InternalServerErrorException` (500)  | `AllowedContainers` is empty.                                                                                                           |
| `Options.Media.Video.CodecNotSupported`     | `InternalServerErrorException` (500)  | `AllowedVideoCodecs` or `AllowedAudioCodecs` has a name outside the supported ones.                                                     |
| `Options.Media.Video.CodecsRequired`        | `InternalServerErrorException` (500)  | `AllowedVideoCodecs` or `AllowedAudioCodecs` is empty; the message has the option.                                                      |
| `Options.Media.Video.PresetNotSupported`    | `InternalServerErrorException` (500)  | `Preset` is not one of the presets of libx264 and libx265.                                                                              |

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
