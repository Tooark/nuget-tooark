# Tooark.Sanitizers

Library with three sanitizers for content that comes from outside the application: **HTML** with an allowlist,
**URLs** with a scheme allowlist, and the content of the
[**`@tooark/wysiwyg`**](https://www.npmjs.com/package/@tooark/wysiwyg) editor (the Tiptap JSON), with the same rules
the component applies in the browser.

HTML is not sanitized by hand-written code: the service wraps
[HtmlSanitizer](https://github.com/mganss/HtmlSanitizer), the de facto standard in .NET, because encodings, nested
tags and event attributes make the bypass surface too large. The URL and wysiwyg JSON rules are the package's own,
small and tested against the known bypasses.

📖 **Docs:** [Tooark.Sanitizers on the site](https://tooark.com/nuget-tooark/packages/tooark.sanitizers.html) · [All packages](https://tooark.com/nuget-tooark/) · [API reference](https://tooark.com/nuget-tooark/api/index.html)

🌍 **Languages:** 🇺🇸 **English (this file)** · [🇧🇷 Português](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Sanitizers/README.pt-BR.md)

---

## 📑 Contents

- [Overview](#-overview)
- [Installation](#-installation)
- [Configuration](#️-configuration)
- [Sanitizers](#-sanitizers)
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

| Service                    | Input                                | Output                                                | Typical use                                                 |
| -------------------------- | ------------------------------------ | ----------------------------------------------------- | ----------------------------------------------------------- |
| `IHtmlSanitizerService`    | HTML                                 | HTML with only what is allowed; empty for blank input | HTML from an external source: import, email, legacy         |
| `IUrlSanitizerService`     | URL                                  | Cleaned URL, or empty when rejected; `IsSafe`         | Link provided by the user: website, profile, social network |
| `IWysiwygSanitizerService` | Tiptap document (`JsonNode` or text) | New, sanitized document; null when not a document     | `@tooark/wysiwyg` content before saving                     |

- **Safe defaults**: the configuration section is optional, and the three sanitizers work without it.
- **Guards the configuration cannot turn off**: `javascript:`, `vbscript:` and `data:` are never allowed; in HTML,
  neither are `<script>`, `<object>`, `<embed>` nor event attributes (`onclick`...).
- **Safe mode on by default**: `<iframe>`, `srcdoc` and the form tags, which bring another site, a separate document
  or a form that sends data elsewhere into the page, can only be listed with `SafeMode` turned off; the form tags also
  leave the default list.
- **Fails at startup**: a configuration that tries to allow any of those, or that has a blank item in a list, stops
  the application from starting, checked at start with the final options, not on the first request.
- **No per-call state**: the services are singletons and safe for concurrent use.

---

## 🔧 Installation

```bash
dotnet add package Tooark.Sanitizers
```

The package runs on the base .NET runtime, without ASP.NET Core. It also comes with the `Tooark` aggregator, whose
`AddTooarkService` already registers the sanitizers.

---

## ⚙️ Configuration

### appsettings.json

Everything is optional. The example restricts HTML to a formatting set, accepts relative links and turns videos off
in the editor content:

```json
{
  "Sanitizers": {
    "Html": {
      "AllowedTags": ["p", "br", "strong", "em", "u", "a", "ul", "ol", "li"],
      "AllowedAttributes": ["href", "title"],
      "AllowedSchemes": ["https", "mailto"]
    },
    "Url": {
      "AllowedSchemes": ["https"],
      "AllowRelative": true
    },
    "Wysiwyg": {
      "AllowVideos": false
    }
  }
}
```

### Program.cs

```csharp
using Tooark.Sanitizers.Injections;

// Reads the Sanitizers section
builder.Services.AddTooarkSanitizers(builder.Configuration);

// Or without reading the configuration, only with adjustments in code
builder.Services.AddTooarkSanitizers(options => options.Url.AllowRelative = true);
```

With both configuration and code, the code adjustment applies on top of the section. Calling the registration more
than once does not duplicate the services: each call adds its reading to the options, in the order of registration.

The section is read at registration with the [strict
configuration](https://github.com/Tooark/nuget-tooark/blob/main/README.md#️-strict-configuration), on by default: an
unknown key in `Sanitizers` (a typo such as `AllowedTag`) fails there, with
`Options.Configuration.UnknownKey;Sanitizers;{key}`. The lists are checked when the application starts
(`ValidateOnStart`), with the final options, which the sanitizers receive: one that allows something unsafe keeps the
host from starting. Without a host, the failure comes on the first injection of the HTML or URL sanitizer. To get the
failure right after building the container, call `provider.GetService<IStartupValidator>()?.Validate()`.

### Where the options come from

The options add up from three places and are checked together when the application starts. The value checked at start
holds until the application restarts: a configuration reload after the start, such as an `appsettings.json` edited
while the application runs, reaches neither the options, not even through `IOptionsMonitor<T>`, nor the services, is
not checked and does not bring down the application.

**1. The section** (`appsettings.json` or another configuration source):

```csharp
builder.Services.AddTooarkSanitizers(builder.Configuration);
```

**2. The `Action` of the registration**, which runs after the section is read:

```csharp
builder.Services.AddTooarkSanitizers(builder.Configuration, options => options.Url.AllowRelative = true);
```

**3. A separate `services.Configure` or `PostConfigure`**, such as one from an application module that allows the
classes of its own theme:

```csharp
using Tooark.Sanitizers.Options;

builder.Services.AddTooarkSanitizers(builder.Configuration);

builder.Services.PostConfigure<SanitizerOptions>(options => options.Html.AllowedClasses = ["highlight", "notice"]);
```

A `services.Configure` registered before `AddTooarkSanitizers` runs before the section is read: a key that is also in
the section keeps the section's value. A `Configure` registered after it and a `PostConfigure` apply on top of it.

### HTML options — `Sanitizers:Html`

Each list provided is **everything that passes** in that group; a missing (null) list keeps the default in the
table. The list in `appsettings.json` is the whole list: it does not add to the default. Items are used without the
spaces at the ends. What is not accepted during sanitization is removed from the result, with no exception.

- **An empty list is not the default**: with `[]`, nothing passes in that group. In `appsettings.json`, `[]`, `""`
  and an empty environment variable also arrive as an empty list; to keep the default, leave the key out.
- **Layered sources merge by position**: a source on top of another (`appsettings.Production.json` over
  `appsettings.json`, an environment variable over both) does not remove the lower source's items with `[]` or an
  empty value, and a shorter list replaces only the first positions: `["strong"]` over `["p", "a"]` becomes
  `["strong", "a"]`. To empty or shorten a list in that case, change the lower source or use the
  `Action<SanitizerOptions>` of `AddTooarkSanitizers`.
- **A blank item has no meaning**: a list with an empty or whitespace-only item stops the application from starting,
  with `Options.Sanitizers.Html.ItemEmpty`.

| Property               | Type      | Default              | What it is for                                                                    |
| ---------------------- | --------- | -------------------- | --------------------------------------------------------------------------------- |
| `AllowedTags`          | string[]? | HtmlSanitizer's list | Tags that pass; the others go with their content                                  |
| `AllowedAttributes`    | string[]? | HtmlSanitizer's list | Attributes that pass; the others leave the tag, and the tag stays                 |
| `AllowedSchemes`       | string[]? | `http`, `https`      | Schemes accepted in the URLs of URL attributes (`href`, `src`...)                 |
| `AllowedCssProperties` | string[]? | HtmlSanitizer's list | CSS properties accepted in the `style` attribute                                  |
| `AllowedClasses`       | string[]? | `null`               | Classes accepted in `class`, or `["*"]` for any; without the list, `class` goes   |
| `KeepChildNodes`       | bool      | `false`              | Keeps the content of a removed tag, not only the tag                              |
| `SafeMode`             | bool      | `true`               | Refuses `iframe`, `srcdoc` and forms: they bring another site in or send data out |

- **`AllowedTags`**: without the option, text, heading, list, table and image tags pass, and, with `SafeMode` off,
  form tags too (`form`, `input`, `button`, `select`, `textarea`, `option` and `optgroup`). `script`, `iframe`, `style`
  and `svg` go. To accept formatting only, provide the list: with `["p", "br", "strong", "em", "a"]`, a `<form>` sent
  by the user leaves the result. With `[]`, no tag passes and only the text outside them stays: `a<p>b</p>c` becomes
  `ac`, and `abc` with `KeepChildNodes`. `iframe` and the form tags can only be listed with `SafeMode` turned off.
  `script`, `object`, `embed`, `applet`, `base`, `meta`, `link`, `frame` and `frameset` cannot be allowed, not even
  with `SafeMode` off, and stop the application from starting.
- **`AllowedAttributes`**: without the option, `href`, `src`, `alt`, `title`, `style` and `target` pass, among others;
  `class`, `id`, `contenteditable` and `data-*` go. In a list of your own, include `href` and `src` to keep links and
  images, and `style` for `AllowedCssProperties` to have an effect: with `["href"]`, `title` and `style` leave the
  tags. With `[]`, no attribute passes: `<a href="https://example.com">` becomes `<a>`. `class` follows
  `AllowedClasses`. `name` is always removed from `embed`, `form`, `iframe`, `img` and `object`, even when allowed,
  because browsers expose those names as properties of `document` and `window`, and a `<img name="getElementById">`
  would replace the page's function (DOM clobbering). `srcdoc` can only be listed with `SafeMode` turned off. Event
  attributes (`on*`) stop the application from starting, even with `SafeMode` off.
- **`AllowedSchemes`**: applies to `href`, `src`, `action`, `formaction`, `poster`, `cite` and the other URL
  attributes. A URL with another scheme loses the attribute, and the tag stays: with `["https", "mailto"]`,
  `<a href="http://example.com">` becomes `<a>`. In `srcset`, when it is in `AllowedAttributes`, each entry is
  checked on its own: an entry with another scheme leaves, the others stay, and the attribute goes only when no entry
  is left. The list provided replaces `http` and `https`; with `[]`, no scheme is accepted and only URLs without a
  scheme stay. A URL **without a scheme** is not checked and passes as is:
  `/a.png`, `uploads/b.png` and also `//other-site.com/c.png`, which the browser fetches from another host. The
  scheme is accepted with or without the colon and in any case. `javascript`, `vbscript` and `data` stop the
  application from starting.
- **`AllowedCssProperties`**: a declaration whose property is not in the list leaves the `style`, and the others
  stay: with `["color"]`, `style="color: red; font-weight: bold"` keeps only the color. With `[]`, no declaration
  passes and `style` leaves the tags. Values with `expression()` or with a `url()` whose scheme is not in
  `AllowedSchemes` go too. It only has an effect with `style` in `AllowedAttributes`, which already holds without
  that option. For user content, give a list of your own (see [Best Practices](#-best-practices), item 7).
- **`AllowedClasses`**: providing the classes allows the `class` attribute with only them, case-sensitively: with
  `["destaque"]`, `class="destaque other"` becomes `class="destaque"`, and a tag with no class from the list loses
  the attribute. With `["*"]`, `class` passes with any class, unchecked: the content can use any class of the page's
  CSS, including those that hide, overlay or imitate the page's own elements. `*` must be the only item; next to
  other classes it stops the application from starting. With `[]`, no class passes and `class` leaves the tags, even
  with `class` in `AllowedAttributes`. With `class` in `AllowedAttributes` and no list, every class passes, as with
  `["*"]`.
- **`KeepChildNodes`**: with `false`, `<p>a<custom><b>bold</b></custom>c</p>` becomes `<p>ac</p>`; with `true`, only
  the tag goes, and the content stays and goes through the same rules: `<p>a<b>bold</b>c</p>`. The text of a removed
  `<script>` also stays, as visible, escaped text that does not run: `a<script>alert(1)</script>b` becomes
  `aalert(1)b`.
- **`SafeMode`**: with `true`, `iframe`, `form`, `input`, `button`, `select`, `textarea`, `option` or `optgroup` in
  `AllowedTags`, or `srcdoc` in `AllowedAttributes`, stops the application from starting: the item is never dropped
  silently. Without those lists, the form tags leave the default list: a `<form>` sent by the user leaves the result
  with its content, or only the tag with `KeepChildNodes`. With `false`, the form tags return to the default list, and
  `iframe` and `srcdoc` can be listed and only pass when listed; the list provided replaces the whole default, so also
  include the tags the content uses. Blocked tags and event attributes stay refused.

  > **The risks of `iframe`.** An `<iframe src="https://...">` in HTML sent by a user opens another site inside your
  > page, with your page's address and look:
  >
  > - **phishing**: a fake login screen, served by the attacker's site, shows up inside a trusted page and receives
  >   whatever the user types;
  > - **clickjacking**: a transparent or disguised frame over one of the page's buttons captures the user's click for
  >   the other site;
  > - **external content**: the framed site changes what it shows at any time, without going through the sanitizer
  >   again, and receives the IP and browser of every visitor;
  > - **separate document**: `srcdoc` draws a whole document inside the frame, with the page's origin and outside its
  >   layout and CSS, which makes it easier to forge a complete screen. The `srcdoc` content goes through the same
  >   sanitizer rules.
  >
  > Only the scheme of `src` is checked, by `AllowedSchemes`; the host is not. When you turn safe mode off, allow
  > `iframe` only for content from trusted authors and limit the accepted hosts with the `frame-src` directive of the
  > Content-Security-Policy of the page that shows the content.
  >
  > **The risks of forms.** A `<form action="https://...">` with a password field and a button imitates the page's
  > login screen and sends whatever the user types to the attacker's site: only the scheme of `action` is checked.
  > Turn safe mode off only for content from trusted authors and limit the destinations with the Content-Security-Policy
  > `form-action` directive.

### URL options — `Sanitizers:Url`

They apply only to `IUrlSanitizerService`: the URL attributes of HTML follow `Sanitizers:Html:AllowedSchemes`, and
the URLs in wysiwyg content follow the component's fixed rule.

| Property           | Type      | Default         | What it is for                                                        |
| ------------------ | --------- | --------------- | --------------------------------------------------------------------- |
| `AllowedSchemes`   | string[]? | `http`, `https` | Schemes accepted in an absolute URL, such as `mailto` and `tel`       |
| `AllowRelative`    | bool      | `false`         | Accepts a relative URL prefixed with `/`, `#`, `?`, `./` or `../`     |
| `AllowCredentials` | bool      | `false`         | Accepts a user and password in the URL (`https://user:password@host`) |

- **`AllowedSchemes`**: an absolute URL with another scheme is rejected (`Sanitize` returns empty text and `IsSafe`,
  `false`); with the default, `mailto:` and `tel:` are rejected. The list provided replaces `http` and `https`: with
  `["https", "mailto"]`, `http://example.com` becomes rejected. Same rules as the HTML lists: a missing (null) list
  keeps `http` and `https`; with `[]` (also `[]`, `""` or an empty environment variable in configuration) no scheme
  is accepted, every absolute URL is rejected and only relative URLs pass, with `AllowRelative`; a blank item stops
  the application from starting, with `Options.Sanitizers.Url.ItemEmpty`. `javascript`, `vbscript` and `data` stop
  the application from starting.
- **`AllowRelative`**: with `true`, the relative URL passes as is. A path without a prefix (`uploads/x.png`) is still
  rejected. A URL starting with `//` or `/\` (`//other-site.com/x`) also counts as relative and passes, even though
  the browser takes it to another host (with a user and password before the host, only with `AllowCredentials`): do
  not use the option to make sure a link stays on your own site.
- **`AllowCredentials`**: with `false`, a URL with anything before the host's `@` is rejected, including
  `https://bank.com@scam.com`, which leads to `scam.com` while showing another name. The same holds for a URL relative
  to the scheme accepted by `AllowRelative` (`//bank.com@scam.com`, and `/\` or `///` instead of `//`, which the
  browser reads the same way). In `mailto:`, what comes before the `@` is the address, and the URL passes. With
  `true`, the URL passes as is, with the credentials.

### Wysiwyg options — `Sanitizers:Wysiwyg`

| Property      | Type | Default | What it is for                   |
| ------------- | ---- | ------- | -------------------------------- |
| `AllowImages` | bool | `true`  | Keeps the document's image nodes |
| `AllowVideos` | bool | `true`  | Keeps the document's video nodes |

- **`AllowImages`** and **`AllowVideos`**: with `true`, the media stays when its `src` is accepted by the
  component's rule, and goes entirely when it is not; a `poster` with a rejected URL goes on its own. With `false`,
  every image (or every video) leaves the document, even with an accepted URL, and the rest of the content stays.
  Turn them off when the editor toolbar has no `media` group: otherwise, JSON built outside the editor can still
  bring an image pointing to a tracking server.

The other wysiwyg rules are the component's and are not configurable: the content accepted on the server must be the
same the editor and the viewer accept.

---

## 🧹 Sanitizers

### HTML — `IHtmlSanitizerService`

`Sanitize(html)` returns the fragment with only the allowed tags, attributes, schemes and CSS. Null or blank input
becomes empty text. Scripts, event attributes, `javascript:` in any spelling (uppercase, entities, a tab in the
middle) and `expression()` in CSS do not survive.

The work an input can cause has a limit, so that a small HTML made for it does not take the memory or the stack of the
process. The limit covers the memory of the parsing, the stack and the size of the resulting tree; the memory and the
tree grow with the size of the input, and common HTML stays far below them. HTML past the limit is sanitized again:

1. without the formatting tags (`b`, `i`, `em`, `font` and the like);
2. if it still does not fit, also without style sheets, links, preformatted blocks and `iframe`;
3. if it still does not fit, the result is empty text.

In the first two cases the text stays. No exception is thrown and nothing tells the application: when input that is not
blank comes back empty, treat it as refused content. Some long repetitions that add nothing to the HTML come out
shorter, also inside text and attribute values.

CSS has a limit of its own, because it costs much more to read than HTML. A `style` that repeats too much leaves the
element, and a style sheet in the same case comes out empty; the tags, the text and the other styles stay. When the CSS
of the whole document passes the limit, the styles from that point on also leave. Common HTML stays below it.

### URL — `IUrlSanitizerService`

`Sanitize(url)` returns the cleaned URL when it is accepted, or empty text when it is not; `IsSafe(url)` answers the
same as a boolean. The first three rules are those of `isSafeUrl` in `@tooark/wysiwyg`, so a URL has the same
destination in the browser and on the server; the fourth is the package's own:

1. control characters and whitespace are removed from the **whole** URL, because the browser ignores them and
   `java\tscript:` becomes `javascript:`;
2. relative is a URL that starts with `/`, `#`, `?`, `./` or `../`, and it only passes with `AllowRelative`;
3. absolute needs a scheme from the list;
4. a user and password in the URL are rejected unless `AllowCredentials`, also in a URL relative to the scheme
   (`//bank.com@scam.com`, in any spelling the browser reads as `//`, such as `/\` or `///`). In `mailto`, what comes
   before the `@` is the address, not a credential.

The returned URL is the cleaned one, **not normalized**: what the browser will interpret is exactly what was
validated.

### `@tooark/wysiwyg` content — `IWysiwygSanitizerService`

The component never works with HTML: the content is the Tiptap JSON, and it sanitizes it in the browser with
`sanitizeWysiwygContent`. But the JSON that reaches the API may not have gone through the editor: a hand-made request
sends whatever it wants. The service applies the same rules on the server and **rebuilds** the document with only
what the allowlist knows. Unknown keys and attributes are not copied.

Accepted nodes and marks, those of the `@tooark/wysiwyg` 1.4 schema:

| Node                                                                         | Attributes                                          |
| ---------------------------------------------------------------------------- | --------------------------------------------------- |
| `doc`, `blockquote`, `bulletList`, `listItem`, `hardBreak`, `horizontalRule` | —                                                   |
| `paragraph`                                                                  | `textAlign`                                         |
| `heading`                                                                    | `level` (1 to 4), `textAlign`                       |
| `text`                                                                       | the text, not empty, and the marks                  |
| `orderedList`                                                                | `start` (integer), `type` (`1`, `a`, `A`, `i`, `I`) |
| `codeBlock`                                                                  | `language`                                          |
| `image`                                                                      | `src` (required), `alt`, `title`, `width`, `height` |
| `video`                                                                      | `src` (required), `poster`, `title`                 |

| Mark                                            | Attributes                                  |
| ----------------------------------------------- | ------------------------------------------- |
| `bold`, `italic`, `underline`, `strike`, `code` | —                                           |
| `link`                                          | `href` (required), `target`, `rel`, `title` |
| `textStyle`                                     | `color`, `backgroundColor`                  |
| `highlight`                                     | `color`                                     |

The rules:

- **a node or mark outside the schema** is dropped; a node goes with its children;
- **URLs** (`href`, `src`, `poster`) follow the URL rule above with `http`, `https`, `mailto`, `tel` and prefixed
  relative URLs, as in the component. A user and password in the URL are always rejected, as with
  `AllowCredentials` set to `false` (the option does not apply here): `https://bank.com@scam.com` goes to `scam.com`.
  A rejected link leaves the mark and the text stays; a rejected image or video leaves the document; a rejected
  `poster` leaves alone;
- **colors** only in hex, a CSS name or `rgb()`/`hsl()` without `;`, in ASCII. Others (`oklch()`, `var()`) are
  dropped, as in the component;
- **`textAlign`** only in `left`, `center`, `right` and `justify`; the heading **`level`** becomes an integer between
  1 and 4, and 1 when it is not an integer;
- **`target`** only in `_blank`, `_self`, `_parent` and `_top`; **`rel`** only with up to five words made of ASCII
  letters; **`language`** only with up to 32 ASCII letters, digits, `_`, `+`, `#`, `.` or `-`; **`width`** and
  **`height`** only as a positive number up to 100000, or as text with a number in ASCII digits optionally followed by
  `px` or `%`. Another value, also one with a line break at the end, drops the attribute, and the node or mark stays;
- **an empty text node** is dropped, because ProseMirror rejects it and the whole document would no longer open;
- **a document that loses all its blocks** becomes the component's empty document (one paragraph);
- **nesting** beyond 64 levels is cut.

`Sanitize(JsonNode)` returns a new `JsonObject`; `Sanitize(string)` returns the JSON as text, with accents readable
and `<`, `>`, `&` and quotes escaped, so it stays safe if embedded in a page. Null input, invalid JSON or a root that
is not `doc` return null.

> **Component version.** The schema follows `@tooark/wysiwyg` 1.4. A new node or attribute in the component needs a
> new version of this package; until then, the server removes it.

---

## 📝 Usage Examples

### Saving the editor content

`<ark-wysiwyg-editor>` emits the JSON in the `ark-wysiwyg-change` event. The API sanitizes it before saving, and the
same JSON goes back to `<ark-wysiwyg-viewer>`:

```csharp
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc;
using Tooark.Sanitizers.Interfaces;

public sealed record SaveArticleDto(string Title, JsonObject Content);

[ApiController]
[Route("articles")]
public sealed class ArticleController(IWysiwygSanitizerService wysiwyg) : ControllerBase
{
  [HttpPost]
  public IActionResult Save([FromBody] SaveArticleDto dto)
  {
    // Null when the JSON is not an editor document
    var content = wysiwyg.Sanitize(dto.Content);

    if (content is null)
    {
      return BadRequest();
    }

    // Save content.ToJsonString(): it is what the viewer gets back
    return Ok();
  }
}
```

### Link provided by the user

```csharp
using Tooark.Sanitizers.Interfaces;

public sealed class ProfileService(IUrlSanitizerService urls)
{
  // Empty text when the link is rejected
  public string ProfileWebsite(string? website) => urls.Sanitize(website);
}
```

```csharp
urls.Sanitize("https://tooark.com");       // "https://tooark.com"
urls.Sanitize(" java\tscript:alert(1)");   // ""
urls.Sanitize("data:text/html,<script>");  // ""
urls.IsSafe("https://bank.com@scam.com");  // false
```

### HTML from an external source

```csharp
using Tooark.Sanitizers.Interfaces;

public sealed class ImportService(IHtmlSanitizerService html)
{
  public string Clean(string importedContent) => html.Sanitize(importedContent);
}
```

```csharp
html.Sanitize("<p onclick=\"alert(1)\">Hello <script>alert(1)</script></p>"); // "<p>Hello </p>"
html.Sanitize("<a href=\"javascript:alert(1)\">link</a>");                    // "<a>link</a>"
```

### Without dependency injection

The services have a public constructor, for tools and tests:

```csharp
using Microsoft.Extensions.Options;
using Tooark.Sanitizers;
using Tooark.Sanitizers.Options;

var options = Options.Create(new SanitizerOptions());
var wysiwyg = new WysiwygSanitizerService(options);
```

---

## 📋 Dependencies

| Package                                                                                                                                         | Version | Description                                 |
| ----------------------------------------------------------------------------------------------------------------------------------------------- | ------- | ------------------------------------------- |
| [`Tooark.Exceptions`](https://www.nuget.org/packages/Tooark.Exceptions)                                                                         | 5.x     | Exceptions (`InternalServerErrorException`) |
| [`HtmlSanitizer`](https://www.nuget.org/packages/HtmlSanitizer)                                                                                 | 11.x    | HTML sanitization, on top of AngleSharp     |
| [`AngleSharp`](https://www.nuget.org/packages/AngleSharp)                                                                                       | 1.x     | HTML parsing, with the work limit           |
| [`AngleSharp.Css`](https://www.nuget.org/packages/AngleSharp.Css)                                                                               | 1.x     | CSS parsing, with the work limit            |
| [`Microsoft.Extensions.Options.ConfigurationExtensions`](https://www.nuget.org/packages/Microsoft.Extensions.Options.ConfigurationExtensions)   | 10.x    | Reading the options from configuration      |
| [`Microsoft.Extensions.DependencyInjection.Abstractions`](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection.Abstractions) | 10.x    | Container registration                      |

---

## 🎯 Best Practices

1. **Sanitize on input and keep encoding on output** — sanitizing before saving does not replace context encoding
   when displaying (Razor, `textContent`, quoted attributes).
2. **Sanitize the editor JSON on the server** — the component sanitizes in the browser, but the API receives whatever
   any client sends.
3. **List only what the content needs** — shrink the HTML tag list instead of widening it.
4. **Turn off the media the application does not use** — without the `media` group in the editor, `AllowImages` and
   `AllowVideos` set to `false` prevent an image pointing to a tracking server.
5. **Do not use the URL sanitizer to validate redirects** — with `AllowRelative`, `//other.com` passes as relative, as
   in the component, and leads to another host. For a `returnUrl`, use ASP.NET Core's `Url.IsLocalUrl`.
6. **Keep `SafeMode` on for user content** — turn it off only for trusted content that needs frames or forms, and
   limit the destinations with the CSP `frame-src` and `form-action`.
7. **Limit the CSS of user content** — the default list accepts `position`, `z-index` and `opacity`: an element of the
   sanitized HTML can cover the page, even invisible, and take the clicks. The fix of the default list comes in 5.2.0,
   planned for January 3, 2027. Until then, allow only the formatting you use:

   ```json
   {
     "Sanitizers": {
       "Html": {
         "AllowedCssProperties": ["color", "background-color", "font-weight", "font-style", "text-align"]
       }
     }
   }
   ```

8. **Limit the size of the input** — the work limit is proportional to the input, so a large HTML still costs in
   proportion to its size.

---

## ⚠️ Error Codes and Solutions

The errors are configuration errors: `InternalServerErrorException` thrown **when the application starts**, with the
final options, or, without a host, on the first injection of the sanitizer; **at registration**
(`AddTooarkSanitizers`), an unknown key in the section; and when creating the service without dependency injection.
Sanitization itself does not throw: what is not accepted is removed.

| Message                                                       | Description                                                | Solution                                                                        |
| ------------------------------------------------------------- | ---------------------------------------------------------- | ------------------------------------------------------------------------------- |
| `Options.Sanitizers.SchemeNotAllowed;{scheme}`                | `javascript`, `vbscript` or `data` in a scheme list        | Remove the scheme; it runs code or embeds content                               |
| `Options.Sanitizers.SchemeInvalid;{scheme}`                   | Scheme with invalid syntax                                 | Use letters, digits, `+`, `-` or `.`, starting with a letter                    |
| `Options.Sanitizers.Html.TagNotAllowed;{tag}`                 | Blocked tag in `AllowedTags`                               | Remove the tag; it runs code or loads external content                          |
| `Options.Sanitizers.Html.AttributeNotAllowed;{name}`          | Event attribute (`on*`) in `AllowedAttributes`             | Remove the attribute; it runs code on any tag                                   |
| `Options.Sanitizers.Html.TagRequiresSafeModeOff;{tag}`        | `iframe` or a form tag in `AllowedTags` with `SafeMode` on | Remove the tag, or set `SafeMode` to `false` after weighing the risks           |
| `Options.Sanitizers.Html.AttributeRequiresSafeModeOff;{name}` | `srcdoc` in `AllowedAttributes` with `SafeMode` on         | Remove the attribute, or set `SafeMode` to `false` after weighing the risks     |
| `Options.Sanitizers.Html.ClassWildcardNotAlone`               | `*` next to other classes in `AllowedClasses`              | Keep only `["*"]` to accept any class, or list only the classes                 |
| `Options.Sanitizers.Html.ItemEmpty;{option}`                  | Empty or whitespace-only item in one of the HTML lists     | Remove the item; to keep the default, leave the key out; for no items, use `[]` |
| `Options.Sanitizers.Url.ItemEmpty;AllowedSchemes`             | Empty or whitespace-only item in `Url:AllowedSchemes`      | Remove the item; to keep the default, leave the key out; for no items, use `[]` |
| `Options.Configuration.UnknownKey;Sanitizers;{key}`           | Unknown key in `Sanitizers`, with strict configuration on  | Fix the key name, or remove it from the section                                 |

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
