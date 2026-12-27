# Tooark.Utils

Library of general utility functions that help development, including methods for handling strings, files, languages and localized lists.

📖 **Docs:** [Tooark.Utils on the site](https://tooark.com/nuget-tooark/packages/tooark.utils.html) · [All packages](https://tooark.com/nuget-tooark/) · [API reference](https://tooark.com/nuget-tooark/api/index.html)

🌍 **Languages:** 🇺🇸 **English (this file)** · [🇧🇷 Português](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Utils/README.pt-BR.md)

---

## 📑 Contents

- [Installation](#-installation)
- [Utilities](#-utilities)
  - [FileConvert](#1-file-conversion-and-extension-extraction)
  - [FileValid](#2-file-validation)
  - [FileSignature](#3-file-signature)
  - [GenerateString](#4-string-generation)
  - [GetInfo](#5-information-lookup)
  - [Language](#6-languages)
  - [Normalize](#7-normalization)
  - [UtilErrorMessages](#8-error-messages)
- [Usage Examples](#-usage-examples)
- [Dependencies](#-dependencies)
- [Contributing](#-contributing)
- [Help & Security](#-help--security)
- [Support](#-support)
- [License](#-license)

---

## 🔧 Installation

```bash
dotnet add package Tooark.Utils
```

---

## 🧰 Utilities

The available utilities are:

### 1. File Conversion and Extension Extraction

**Purpose:**
File conversion and extension extraction.

**Methods:**

- `ToMemoryStream(string? stringFile, long maxBytes = 0)`: Converts a base64 string to a `MemoryStream`.
- `CopyToMemoryStream(Stream? stream, long maxBytes = 0)`: Copies the content of a `Stream` to a `MemoryStream`.
- `CopyToMemoryStreamAsync(Stream? stream, long maxBytes = 0, CancellationToken cancellationToken = default)`: Copies the content of a `Stream` to a `MemoryStream` asynchronously.
- `Extension(string? stringFile)`: Extracts the file extension from a base64 string.
- `ExtensionFromFileName(string? fileName)`: Extracts the extension from the file name.

`CopyToMemoryStream`, `CopyToMemoryStreamAsync` and `ExtensionFromFileName` exist since v4.11.0.

**Constant:**

- `DefaultMaxBytes`: Default maximum size of the converted content. 5242880 bytes (5MB).

The error message key for the limit is in [`UtilErrorMessages`](#8-error-messages).

**Behavior:**

- Copying a `Stream` starts at the **current position** of the source and takes the binary content up to the end. The source is not closed: whoever opened the stream disposes it. The returned `MemoryStream` is already positioned at the start.
- The conversion returns `null` when the stream is null, is empty or has already been read to the end, and when the string does not contain valid base64.
- **Size limit**: above `maxBytes` a `PayloadTooLargeException` (HTTP 413) is thrown, with the message `File.SizeExceeded;{limit}`. A non-positive value applies `DefaultMaxBytes`; the absolute ceiling is `int.MaxValue`, which is what a `MemoryStream` holds. For a string, the limit is checked from the length of the base64 part, **before** reserving memory. For a `Stream` that reports its length, the excess is also refused before any allocation; for the others, such as a request body, the limit is checked block by block during the copy.
- The string must carry the `;base64,` marker, and the content is read right after it. A stray `base64,` elsewhere is not accepted.
- The extension extracted from a base64 string comes from the declared type in the `data:type/extension;base64,content` format, and the type may carry parameters (`data:image/png;charset=utf-8;base64,...`).
- The extension extracted from a file name is what comes after the last dot. Whatever comes before a directory separator is discarded.
- **The extension is validated**: only ASCII letters and digits pass, with at most ten characters. Anything else results in `null`. Since the extension comes from what the client declared — the file name or the data URL type — without that validation the return value could carry a directory separator, markup or text of arbitrary length into whoever consumes it. MIME types that have no extension form, such as `image/svg+xml` and `application/vnd.ms-excel`, result in `null`.
- The extension is always returned in uppercase and without the leading dot. It reflects what was **declared**, not the actual file content.

**Methods with `IFormFile`:**

The three `FileConvert` methods that took an `IFormFile` **were removed in v5**, together with the package dependency on `Microsoft.AspNetCore.Http` 2.x: `IFormFile` is an ASP.NET Core type, and the package only referenced ASP.NET Core because of them. They were obsolete since v4.11.0, which brought the replacements. The versions that take a string (`ToMemoryStream(string?)` and `Extension(string?)`) remain.

| Removed                                                    | With `IFormFile` (`Tooark.AspNetCore.Files`) | Without `IFormFile`               |
| ---------------------------------------------------------- | -------------------------------------------- | --------------------------------- |
| `ToMemoryStream(IFormFile?, long)`                         | `file.ToMemoryStream()`                      | `CopyToMemoryStream(stream)`      |
| `ToMemoryStreamAsync(IFormFile?, long, CancellationToken)` | `file.ToMemoryStreamAsync()`                 | `CopyToMemoryStreamAsync(stream)` |
| `Extension(IFormFile?)`                                    | `file.GetExtension()`                        | `ExtensionFromFileName(name)`     |

In an ASP.NET Core application, use the `IFormFile` extensions of [`Tooark.AspNetCore`](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.AspNetCore), which apply the same rules. Outside one, use the versions that take a `Stream` and a file name.

[**Usage Example**](#file-conversion-and-extension-extraction)

### 2. File Validation

**Purpose:**
File validity checks.

**Methods:**

- `IsImageFile(string? fileName, long length, long maxBytes = 0)`: Checks, by name and size, whether the file is a valid image.
- `IsDocumentFile(string? fileName, long length, long maxBytes = 0)`: Checks, by name and size, whether the file is a valid document.
- `IsVideoFile(string? fileName, long length, long maxBytes = 0)`: Checks, by name and size, whether the file is a valid video.
- `IsCustomFile(string? fileName, long length, long maxBytes = 0, string[]? permittedExtensions = null)`: Checks, by name and size, whether the file is valid for custom extensions.
- `IsImageFile(string? fileName, Stream content, long maxBytes = 0)`: Checks, by name, size and **content**, whether the file is a valid image.
- `IsDocumentFile(string? fileName, Stream content, long maxBytes = 0)`: Checks, by name, size and content, whether the file is a valid document.
- `IsVideoFile(string? fileName, Stream content, long maxBytes = 0)`: Checks, by name, size and content, whether the file is a valid video.
- `IsCustomFile(string? fileName, Stream content, IReadOnlyCollection<EFileFormat> permittedFormats, long maxBytes = 0)`: Checks, by name, size and content, whether the file is one of the given formats.

The four with `length` exist since v4.11.0; the four with `Stream`, since v5. `fileName` is the name of the file, where the extension comes from, `length` is its size in bytes, `content` is its content and `maxBytes` is the maximum size accepted.

**Behavior:**

- The versions with `length` consider the **size** and the **extension declared in the file name**. They do not inspect the content: a `photo.jpg` that is an HTML page passes them.
- The versions with `Stream` also check the **content** by its signature ([`FileSignature`](#3-file-signature)): the real format has to be one of the category, and the extension of the name has to be one of that format. An image has to be JPEG, PNG, GIF, BMP or WebP; a document, PDF, ZIP (the container of `.DOCX`, `.XLSX` and `.PPTX`), Compound File (the one of `.DOC`, `.XLS` and `.PPT`) or plain text (`.TXT`, `.CSV`, `.LOG`); a video, AVI, MP4, MPEG or ASF (the container of `.WMV`). A PNG named `photo.jpg`, an SVG named `photo.png` and a text that starts as HTML named `notes.txt` are refused. Use these when the file comes from someone you do not trust.
- With `Stream`, the size is what is left from the current position, and the stream goes back to that position after the check. The stream must allow reading and seeking (`ArgumentException` otherwise; a null stream throws `ArgumentNullException`): copy a request body first with `FileConvert.CopyToMemoryStream`, which also limits the size. The signature confirms the format, not that the file is intact or safe to open.
- `IsCustomFile` with `Stream` checks only the given formats: the extension of the name has to be one of the detected format, and there is no category list. An empty `permittedFormats` refuses every file, a null one throws `ArgumentNullException`, and `EFileFormat.Unknown` in the list has no effect.
- The image extensions are `.JPG`, `.JPEG`, `.PNG`, `.GIF`, `.BMP` and `.WEBP`; the document ones, `.TXT`, `.CSV`, `.LOG`, `.PDF`, `.DOC`, `.DOCX`, `.XLS`, `.XLSX`, `.PPT` and `.PPTX`; the video ones, `.AVI`, `.MP4`, `.MPG`, `.MPEG` and `.WMV`.
- `.SVG` is not in the image list since v5: it is XML that can carry script. To accept it, pass the list to `IsCustomFile`, with `.svg` and the other accepted extensions.
- The default maximum size is 5242880 bytes (5MB), applied when `maxBytes` is zero or negative. A file with a zero or negative `length` is invalid.
- Custom extensions are compared case-insensitively and may be given **with or without the leading dot**: `"pdf"` and `".PDF"` have the same effect.
- If `permittedExtensions` is null, empty or contains only blank entries, every image, document and video extension is accepted.

**Methods with `IFormFile`:**

The four `FileValid` methods that took an `IFormFile` **were removed in v5**, for the same reason as the [`FileConvert` methods](#1-file-conversion-and-extension-extraction). They were obsolete since v4.11.0.

| Removed                                 | With `IFormFile` (`Tooark.AspNetCore.Files`) | Without `IFormFile`            |
| --------------------------------------- | -------------------------------------------- | ------------------------------ |
| `IsImage(IFormFile?, long)`             | `file.IsImage()`                             | `IsImageFile(name, length)`    |
| `IsDocument(IFormFile?, long)`          | `file.IsDocument()`                          | `IsDocumentFile(name, length)` |
| `IsVideo(IFormFile?, long)`             | `file.IsVideo()`                             | `IsVideoFile(name, length)`    |
| `IsCustom(IFormFile?, long, string[]?)` | `file.IsCustom()`                            | `IsCustomFile(name, length)`   |

The maximum size parameter, called `fileSize` in the removed methods, is called `maxBytes` in the replacements: whoever passes it by name (`fileSize: ...`) has to rename it when migrating.

To check the content of an `IFormFile`, `Tooark.AspNetCore.Files` has `IsImageContent()`, `IsDocumentContent()`, `IsVideoContent()` and `IsCustomContent(formats)`, which apply the versions with `Stream` to the uploaded content.

[**Usage Example**](#file-validation)

### 3. File Signature

**Purpose:**
Recognizes the real format of a file by the first bytes of its content (the signature, or "magic bytes"), without
trusting the name or the declared type.

**Methods:**

- `Detect(ReadOnlySpan<byte> header)`: Recognizes the format from the start of the content.
- `Detect(Stream stream)` / `DetectAsync(Stream stream, CancellationToken cancellationToken = default)`: Recognizes the format from the first bytes of a stream, without consuming it.
- `GetMimeType(EFileFormat format)`: The MIME type of the format, such as `image/jpeg`, for the `Content-Type` of whoever serves the file. `null` for `Unknown`.
- `GetExtension(EFileFormat format)`: The usual extension of the format, in lowercase and with the leading dot, such as `.jpg`, to name the stored file by its real format. For `Zip` and `CompoundFile`, which hold several document types, it is the container one (`.zip` and `.cfb`). `null` for `Unknown`.
- `MatchesExtension(EFileFormat format, string? fileName)`: Whether the extension of the name is one used by the format, case-insensitively.

**Behavior:**

- **Why:** the extension and the `Content-Type` come from whoever sends the file and can be anything. A `photo.jpg` can be an SVG with script, an HTML page or a PDF, and a decoder that guesses the format from the content (ImageMagick, FFmpeg, a browser without `X-Content-Type-Options: nosniff`) interprets what the bytes are, not what the name says. Checking the signature before decoding closes that door.
- Only the first 512 bytes (`FileSignature.HeaderLength`) are read. The stream versions start at the current position and put the stream back there, so the caller keeps reading from the same point; the stream must allow reading and seeking (`ArgumentException` otherwise).
- The result is an `EFileFormat` (`Tooark.Utils.Enums`), or `EFileFormat.Unknown` when no signature matches or the content is empty.
- The ISO containers are told apart by the brands of the `ftyp` box: HEIC (HEIF with HEVC, the iPhone photos), generic HEIF, AVIF, MP4, QuickTime and 3GPP. The RIFF container is WebP or AVI; the EBML header is WebM or Matroska, by its DocType.
- HTML is recognized by the same markers browsers use (`<!DOCTYPE html`, `<html`, `<script`, `<iframe`, among others), and SVG by the `<svg` element at the start, after an XML prolog, a comment or a doctype, within the first 512 bytes, or by the SVG doctype alone; a comment at the start without `<svg` is HTML, as browsers read it. Both are checked before plain text, also in UTF-16 with the byte order mark.
- Plain text is content without the null byte and without control characters other than tab, vertical tab, line breaks and form feed, in any 8-bit encoding (including the Windows-1252 of the CSVs Excel exports), or starting with the UTF-16 byte order mark. The escape character (ESC, `0x1B`) is a control character: a `.log` or `.txt` with terminal color sequences (ANSI) in the first 512 bytes is not plain text, comes out as `Unknown` and is refused where only text is accepted.
- The signature confirms the format, not that the file is intact or safe: a truncated JPEG is still `Jpeg`, and only the decoder finds the defect.

| Group                        | Formats                                                                  |
| ---------------------------- | ------------------------------------------------------------------------ |
| Images                       | `Jpeg`, `Png`, `Gif`, `WebP`, `Bmp`, `Tiff`, `Heic`, `Heif`, `Avif`      |
| Documents and active content | `Pdf`, `PostScript`, `Svg`, `Xml`, `Html`, `Zip`, `CompoundFile`, `Text` |
| Video                        | `Mp4`, `QuickTime`, `ThreeGpp`, `WebM`, `Matroska`, `Avi`, `Mpeg`, `Asf` |

[**Usage Example**](#file-signature)

### 4. String Generation

**Purpose:**
Generation of strings by specific and random criteria.

**Methods:**

- `Sequential(int number)`: Converts an integer into its equivalent alphabetic representation.
- `Password(int len = 12, bool upper = true, bool lower = true, bool number = true, bool special = true, bool similarity = false)`: Generates a string with specific criteria.
- `Hexadecimal(int sizeToken = 128)`: Generates a random hexadecimal string.
- `GuidCode()`: Generates a Guid string without hyphens, in uppercase, with 32 characters.

> **Changed in v5:** `Token(int length = 256)` of the 4.x line was removed. It only generated the text, with no
> hash or verification. Use `SecureToken.Create()` from `Tooark.Securities`, which comes with `Hash` and
> constant-time `Verify`.

**Behavior:**

- `Sequential` returns **uppercase letters**, and an empty string when the number is not positive.
- `Password` uses a cryptographic generator and guarantees at least one character of each enabled type. Lengths below 8 are raised to 8, and if every type is disabled, all of them are re-enabled.
- With `similarity` set to `false` (the default), `Password` leaves out the characters that look alike (`I`, `O`, `l` and `0`) and uses the reduced special set `@#$%&*_`. With `true`, it uses the full sets, with the special characters `@#$%&*!()[]{},.;<>:_-|`.
- `Hexadecimal` returns **exactly** the requested size, in uppercase, including odd sizes. Values below 2 are raised to 2.

[**Usage Example**](#string-generation)

### 5. Information Lookup

**Purpose:**
Retrieval of localized information from a list of objects. The list type must have the `LanguageCode` property and the property being looked up.

**Methods:**

- `Name<T>(IList<T>? list, string? languageCode = null)`: Gets the localized name from a list of objects.
- `Title<T>(IList<T>? list, string? languageCode = null)`: Gets the localized title from a list of objects.
- `Description<T>(IList<T>? list, string? languageCode = null)`: Gets the localized description from a list of objects.
- `Keywords<T>(IList<T>? list, string? languageCode = null)`: Gets the localized keywords from a list of objects.
- `Custom<T>(IList<T>? list, string property, string? languageCode = null)`: Gets a localized value of a property from a list of objects.

**Behavior:**

- When `languageCode` is not provided, the **current language** is used.
- The lookup tries the requested language, then the application's default language, and finally the first item of the list.
- The `LanguageCode` comparison is exact and case-sensitive: `pt-br` does not match an item with `pt-BR`.
- A null or empty list, and a property with a null value, result in an empty string.
- Properties that are not `string` are converted with `ToString()`.
- If `LanguageCode` or the requested property does not exist on the type, or the `property` of `Custom` is blank, a `GetInfoException` is thrown, with the message `NotFound.Property;{name}` (`null` as the name when it is blank). The type is checked before the list, so this happens even with a null or empty list.

[**Usage Example**](#information-lookup)

### 6. Languages

**Purpose:**
Language management.

**Members:**

- `Default`: The default language code used by the application. Default "en-US".
- `Current`: The current language code of the execution environment.
- `CurrentCulture`: The current culture of the execution environment.
- `SetCulture(string? culture)`: Sets the current culture using the culture name in the `xx-XX` format.
- `SetCulture(CultureInfo? culture)`: Sets the current culture using a `CultureInfo` object.
- `Instance`: The `ILanguage` implementation in use, replaceable in tests. Rejects null with `ArgumentNullException`.

The `Tooark.Utils.Interfaces.ILanguage` interface exposes `DefaultLanguage`, `CurrentLanguage`, `CurrentCultureInfo`, `SetCultureInfo(string?)` and `SetCultureInfo(CultureInfo?)`.

**Behavior:**

- The current language follows the culture of the **execution flow** (`CultureInfo.CurrentCulture`), not a process-wide global state. In a web application, each request sees only its own culture.
- The culture name is accepted case-insensitively: `"pt-br"` is normalized to `"pt-BR"`.
- A null or blank name, one outside the `xx-XX` format (two letters, a hyphen, two letters), one that .NET does not recognize (`CultureNotFoundException`) and a null `CultureInfo` result in the application's default culture. Whether a well-formed name that is not a real culture, such as `jp-JP`, is recognized depends on the culture data of the runtime: with ICU it is accepted as is.
- `SetCulture` also sets `CultureInfo.CurrentUICulture`.
- Without ICU, in invariant mode, as in the Alpine and chiseled images of .NET, only the invariant culture is accepted by default: `SetCulture` applies it for any name, `Current` is empty, and the messages come out in English. The README of [Tooark.Extensions](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Extensions/README.md#️-configuration) says how to have the translations in those images.

[**Usage Example**](#languages)

### 7. Normalization

**Purpose:**
String normalization. Removes spaces and punctuation, converts to uppercase and transliterates special characters.

**Methods:**

- `Value(string? value)`: Normalizes a value by removing spaces, converting to uppercase and replacing special characters.

**Behavior:**

- Only the ASCII letters `A` to `Z` and the digits `0` to `9` remain. Accents are removed (`á` becomes `A`), some symbols and letters are transliterated (`&` → `AND`, `@` → `AT`, `$` → `DOLLAR`, `€` → `EURO`, `£` → `POUND`, `¥` → `YEN`, `©` → `C`, `®` → `R`, `™` → `TM`, `º` → `O`, `ª` → `A`, `ß` → `SS`, `æ` → `AE`, `œ` → `OE`, `ø` → `O`, `đ` and `ð` → `D`, `ł` → `L`, `þ` → `TH`), and any other character is dropped.
- A null value results in an empty string.

[**Usage Example**](#normalization)

### 8. Error Messages

**Purpose:**
Translation keys of the error messages generated by the package itself, in `Tooark.Utils.Messages.UtilErrorMessages`.

**Constants:**

- `FileSizeExceeded`: `"File.SizeExceeded"`. Emitted by `FileConvert` when the content exceeds the limit, in the `File.SizeExceeded;{limit}` format.

The translations ship with the [Tooark.Extensions](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.Extensions) resources.

---

## 📝 Usage Examples

### File Conversion and Extension Extraction

```csharp
using Tooark.Utils;
using Tooark.Exceptions;

var base64String = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAABQ...";

// Default 5MB limit
MemoryStream? memoryStream = FileConvert.ToMemoryStream(base64String);

// From a Stream: the copy starts at the current position, and whoever opened the source disposes it
using var report = File.OpenRead("report.pdf");
MemoryStream? fromStream = FileConvert.CopyToMemoryStream(report);

// Custom limit, in bytes, in the asynchronous version
await using var video = File.OpenRead("video.mp4");
MemoryStream? large = await FileConvert.CopyToMemoryStreamAsync(video, 20 * 1024 * 1024, cancellationToken);

string? extension = FileConvert.Extension(base64String); // PNG
string? extensionFromName = FileConvert.ExtensionFromFileName("report.pdf"); // PDF

// Above the limit, the error is explicit and already carries the HTTP 413 status
try
{
  using var spreadsheet = File.OpenRead("spreadsheet.xlsx");
  FileConvert.CopyToMemoryStream(spreadsheet, 1024);
}
catch (PayloadTooLargeException ex)
{
  // ex.Message         -> "File.SizeExceeded;1024"
  // ex.GetStatusCode() -> HttpStatusCode.RequestEntityTooLarge
}
```

### File Validation

```csharp
using Tooark.Utils;
using Tooark.Utils.Enums;

// The name and the size come from wherever the file is: disk, storage, message
var photo = new FileInfo("photo.png");

bool isImage = FileValid.IsImageFile(photo.Name, photo.Length);
bool isDocument = FileValid.IsDocumentFile("contract.pdf", 2097152, 10485760); // 2MB, with a 10MB limit
bool isVideo = FileValid.IsVideoFile("lesson.mp4", 4194304);

// With or without the leading dot, the result is the same
bool isCustom = FileValid.IsCustomFile("data.csv", 1024, permittedExtensions: ["txt", ".csv"]);

// With the content: the format is confirmed by the bytes, and the name must have one of its extensions
using var stream = File.OpenRead("photo.png");

bool isRealImage = FileValid.IsImageFile("photo.png", stream);
bool isPhoto = FileValid.IsCustomFile("IMG_0001.HEIC", stream, [EFileFormat.Heic, EFileFormat.Avif]);
```

### File Signature

```csharp
using Tooark.Utils;
using Tooark.Utils.Enums;

// A request body has no seek: copy it first, with a size limit (10MB here)
using var content = await FileConvert.CopyToMemoryStreamAsync(request.Body, 10485760);

var format = FileSignature.Detect(content!);

if (format is not (EFileFormat.Jpeg or EFileFormat.Png or EFileFormat.WebP))
{
  // Refuse: the content is not one of the accepted images, whatever the name says
}

// Name and serve the file by its real format, not by the name that was sent
var key = $"uploads/{Guid.NewGuid():N}{FileSignature.GetExtension(format)}"; // .jpg, .png or .webp
var contentType = FileSignature.GetMimeType(format);                        // image/jpeg, image/png or image/webp
```

### String Generation

```csharp
using Tooark.Utils;

string sequential = GenerateString.Sequential(27); // AA
string password = GenerateString.Password(); // aB3@dE1#fG2$
string onlyLetters = GenerateString.Password(16, number: false, special: false);
string hex = GenerateString.Hexadecimal(); // 1A2B3C4D5E6F...
string guid = GenerateString.GuidCode(); // 1A2B3C4D5E6F7A8B9C0D1E2F3A4B5C6D
```

### Information Lookup

```csharp
using Tooark.Utils;

// The type must have the LanguageCode property
var list = new List<MyObject> { /* ... */ };

string name = GetInfo.Name(list);
string title = GetInfo.Title(list);
string description = GetInfo.Description(list);
string keywords = GetInfo.Keywords(list);

// Explicit language and custom property
string customValue = GetInfo.Custom(list, "CustomProperty", "pt-BR");
```

### Languages

```csharp
using Tooark.Utils;
using System.Globalization;

Language.SetCulture("pt-BR");

string current = Language.Current; // pt-BR
string defaultLanguage = Language.Default; // en-US
CultureInfo currentCulture = Language.CurrentCulture; // pt-BR

// Accepts the name case-insensitively
Language.SetCulture("es-es"); // es-ES

// An invalid name falls back to the default culture
Language.SetCulture("pt"); // en-US
```

### Normalization

```csharp
using Tooark.Utils;

string normalizedValue = Normalize.Value("Olá Mundo!"); // OLAMUNDO
string withSymbols = Normalize.Value("R&D 100$"); // RANDD100DOLLAR
```

---

## 📋 Dependencies

- [`Tooark.Exceptions`](https://www.nuget.org/packages/Tooark.Exceptions)
- [`Tooark.Validations`](https://www.nuget.org/packages/Tooark.Validations)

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
