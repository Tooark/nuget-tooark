# Tooark.Observability

Observability library for .NET applications, providing a simplified integration with **OpenTelemetry** to collect **traces**, **metrics** and **logs**, configured through `appsettings.json` with sensible defaults.

📖 **Docs:** [Tooark.Observability on the site](https://tooark.com/nuget-tooark/packages/tooark.observability.html) · [All packages](https://tooark.com/nuget-tooark/) · [API reference](https://tooark.com/nuget-tooark/api/index.html)

🌍 **Languages:** 🇺🇸 **English (this file)** · [🇧🇷 Português](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Observability/README.pt-BR.md)

---

## 📑 Contents

- [Package Contents](#-package-contents)
- [Installation](#-installation)
- [Configuration](#️-configuration)
- [Configuration Options](#-configuration-options)
- [Default Behavior](#-default-behavior)
- [Collector Integration](#-collector-integration)
- [Serverless Environments](#-serverless-environments)
- [Usage Examples](#-usage-examples)
- [Dependencies](#-dependencies)
- [Important Notes](#️-important-notes)
- [Contributing](#-contributing)
- [Help & Security](#-help--security)
- [Support](#-support)
- [License](#-license)

---

## 📦 Package Contents

### Configuration Classes (Options)

| Class                      | Description                                                                  |
| -------------------------- | ---------------------------------------------------------------------------- |
| `ObservabilityOptions`     | Main Observability settings                                                  |
| `TracingOptions`           | Tracing settings                                                             |
| `MetricsOptions`           | Metrics settings                                                             |
| `LoggingOptions`           | Logging settings                                                             |
| `OtlpOptions`              | OTLP exporter settings                                                       |
| `OtlpBatchOptions`         | Batch processor settings (OTLP)                                              |
| `OtlpOverrideOptions`      | Per-signal OTLP overrides (Tracing/Metrics/Logging), inherit from the global |
| `OtlpBatchOverrideOptions` | Per-signal Batch overrides, inherit from the global                          |
| `DataSensitiveOptions`     | Sensitive data sanitization settings for Tracing                             |

### Enumerations

| Enum             | Description                              |
| ---------------- | ---------------------------------------- |
| `EProtocolOtlp`  | OTLP communication protocol (grpc, http) |
| `EProcessorType` | Export processor type (batch, simple)    |

### Dependency Injection Extensions

| Method                     | Description                                            |
| -------------------------- | ------------------------------------------------------ |
| `AddTooarkOpenTelemetry()` | Configures OpenTelemetry with traces, metrics and logs |
| `AddTooarkObservability()` | Alias of `AddTooarkOpenTelemetry()`                    |

Both receive an `IConfiguration` and an optional `Action<ObservabilityOptions>`, and produce exactly the same
registration — `AddTooarkObservability` delegates to `AddTooarkOpenTelemetry`. Use whichever reads better in
your `Program.cs`.

### Instrumentation

| Class                   | Description                                                                                                     |
| ----------------------- | --------------------------------------------------------------------------------------------------------------- |
| `TooarkInstrumentation` | Singleton with the `ActivitySource` and the `Meter` already registered, for the application's spans and metrics |

Registered by `AddTooarkOpenTelemetry` even when `Enabled = false` (a source without a listener is a no-op), so
injecting it never fails. It also exposes the resolved `ServiceName` and `ServiceVersion`. See
[Creating Custom Traces](#creating-custom-traces).

---

## 🔧 Installation

```bash
dotnet add package Tooark.Observability
```

The package also comes with the `Tooark` aggregator: `AddTooarkService(configuration)` calls
`AddTooarkObservability(configuration)` when the configuration has an `Observability` section, so there is no need
to call it again. Only the first registration counts: a second one checks its configuration and registers nothing,
so the instrumentation and the exporters are never doubled. To pass a `configure` action in an application that uses
the aggregator, call `AddTooarkObservability(configuration, configure)` before `AddTooarkService`.

---

## ⚙️ Configuration

### appsettings.json - Full Configuration

Example with **every option available** in the package:

```json
{
  "Observability": {
    "Enabled": true,
    "ServiceName": "MyService",
    "ServiceVersion": "1.0.0",
    "ServiceInstanceId": "instance-001",
    "UseConsoleExporterInDevelopment": true,
    "AllowSensitiveData": false,
    "ResourceAttributes": {
      "cloud.provider": "aws",
      "cloud.region": "us-east-1",
      "k8s.cluster.name": "cluster-a",
      "tenant.id": "tenant-123"
    },
    "Tracing": {
      "Enabled": true,
      "SamplingRatio": 1.0,
      "Otlp": {
        "Endpoint": "http://localhost:4318",
        "Protocol": "http"
      },
      "IgnorePathPrefix": "/api",
      "IgnorePaths": ["/status"],
      "ActivitySourceName": "Tooark",
      "AdditionalSources": ["MyActivitySource", "OtherSource"],
      "DataSensitive": {
        "HideQueryParameters": true,
        "HideHeaders": true,
        "SensitiveRequestHeaders": ["x-tenant-secret"]
      }
    },
    "Metrics": {
      "Enabled": true,
      "ExportIntervalMilliseconds": 60000,
      "RuntimeMetricsEnabled": true,
      "ProcessMetricsEnabled": true,
      "MeterName": "Tooark",
      "AdditionalMeters": ["MyMeter", "OtherMeter"],
      "Otlp": {
        "Headers": "api-key=your-api-key,tenant-id=metrics-tenant"
      }
    },
    "Logging": {
      "Enabled": true,
      "IncludeFormattedMessage": true,
      "IncludeScopes": true,
      "ParseStateValues": true,
      "Otlp": {
        "Endpoint": "http://localhost:4320"
      }
    },
    "Otlp": {
      "Enabled": true,
      "Endpoint": "http://localhost:4317",
      "Protocol": "grpc",
      "ExportProcessorType": "batch",
      "ServerlessOptimized": false,
      "Headers": "api-key=your-api-key,tenant-id=tenant-123",
      "Batch": {
        "MaxQueueSize": 2048,
        "MaxExportBatchSize": 512,
        "ScheduledDelayMilliseconds": 5000,
        "ExporterTimeoutMilliseconds": 10000
      }
    }
  }
}
```

The `IgnorePaths` and `SensitiveRequestHeaders` lists of the example **add to** the default lists: `"/status"` is
ignored along with `/health`, `/metrics` and the others, all under the `/api` prefix of `IgnorePathPrefix`
(`/api/status`, `/api/health`), and `x-tenant-secret` is marked along with `authorization`, `cookie` and the others.
See [Configuration Options](#-configuration-options).

### Per-signal OTLP override

The settings in `Observability:Otlp` work as the base for `Tracing`, `Metrics` and `Logging`.

If you define `Tracing:Otlp`, `Metrics:Otlp` or `Logging:Otlp`, only the fields provided for that signal override the global OTLP. The others keep being inherited from the main block.

Since the overrides use nullable fields (`OtlpOverrideOptions`), any provided value is applied — including values equal to the defaults. For instance, `"Tracing": { "Otlp": { "Enabled": false } }` disables OTLP for tracing only, even with the global OTLP enabled.

`Headers` is a single field: a signal that provides it replaces the whole global list, without merging. That is why, in the full example above, the metrics `Headers` repeat the `api-key` of the global list.

Example: here `Tracing` reuses `Enabled`, `Headers`, `Batch` and the other fields of the global OTLP, changing only `Endpoint` and `Protocol`.

```json
{
  "Observability": {
    "Otlp": {
      "Enabled": true,
      "Endpoint": "http://localhost:4317",
      "Headers": "api-key=global-key"
    },
    "Tracing": {
      "Otlp": {
        "Endpoint": "http://localhost:4318",
        "Protocol": "http"
      }
    }
  }
}
```

### appsettings.json - Minimal Configuration

For most cases, a minimal configuration is enough to enable **tracing**, **metrics** and **logging** exported through **OTLP**:

```json
{
  "Observability": {
    "ServiceName": "MyService",
    "Otlp": {
      "Enabled": true,
      "Endpoint": "http://localhost:4317"
    }
  }
}
```

or with a custom header:

```json
{
  "Observability": {
    "ServiceName": "MyService",
    "Otlp": {
      "Enabled": true,
      "Endpoint": "http://localhost:4317",
      "Headers": "api-key=your-api-key"
    }
  }
}
```

### appsettings.json - Serverless Configuration

For serverless environments (AWS ECS, GCP Cloud Run, Azure Container Apps) with scale-to-zero:

```json
{
  "Observability": {
    "ServiceName": "MyService",
    "Otlp": {
      "Enabled": true,
      "Endpoint": "http://otel-collector:4317",
      "ServerlessOptimized": true
    }
  }
}
```

For AWS Lambda, GCP Cloud Functions or Azure Functions (immediate export):

```json
{
  "Observability": {
    "ServiceName": "MyService",
    "Otlp": {
      "Enabled": true,
      "Endpoint": "http://otel-collector:4317",
      "ExportProcessorType": "simple"
    }
  }
}
```

### Program.cs

```csharp
using Tooark.Observability.Injections;

var builder = WebApplication.CreateBuilder(args);

// Adds OpenTelemetry with the appsettings.json settings
builder.Services.AddTooarkOpenTelemetry(builder.Configuration);

var app = builder.Build();

app.Run();
```

### Programmatic Configuration

You can also configure programmatically or combine with `appsettings.json`:

```csharp
using Tooark.Observability.Injections;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddTooarkOpenTelemetry(builder.Configuration, options =>
{
    // Overrides the appsettings.json settings
    options.ServiceName = "MyCustomService";
    options.Tracing.SamplingRatio = 0.5; // half of the traces that start in this application

    // Adds custom sources/meters
    options.Tracing.AdditionalSources = ["MyActivitySource"];
    options.Metrics.AdditionalMeters = ["MyMeter"];

    // Advanced configuration through callbacks
    options.ConfigureTracing = builder =>
    {
        // Add extra instrumentations
        // builder.AddSqlClientInstrumentation();
    };

    options.ConfigureMetrics = builder =>
    {
        // Extra metrics configuration
    };

    options.ConfigureLogging = loggerOptions =>
    {
        // Extra logging configuration
    };

    options.ConfigureResource = resource =>
    {
        // Resource detectors from the OpenTelemetry contrib packages (optional, see Default Behavior)
        // resource.AddContainerDetector();
    };
});

var app = builder.Build();

app.Run();
```

### Where the options come from

The options add up from three places and are checked together when the application starts.

**1. The section** (`appsettings.json` or another configuration source):

```csharp
builder.Services.AddTooarkOpenTelemetry(builder.Configuration);
```

**2. The `Action` of the registration**, which applies on top of the section:

```csharp
builder.Services.AddTooarkOpenTelemetry(builder.Configuration, options => options.Tracing.SamplingRatio = 0.5);
```

**3. A separate `services.Configure` or `PostConfigure`**, such as one from an application module:

```csharp
using Tooark.Observability.Options;

builder.Services.AddTooarkOpenTelemetry(builder.Configuration);

builder.Services.PostConfigure<ObservabilityOptions>(options =>
{
    options.Tracing.SamplingRatio = 0.1;
    options.Tracing.IgnorePaths = [.. options.Tracing.IgnorePaths, "/internal"];
});
```

Here the `Action` of the registration runs as a `PostConfigure`, after every `services.Configure`: it wins over a
separate `Configure`, registered before or after it. A `Configure` registered before `AddTooarkOpenTelemetry` runs
before the section is read: a key that is also in the section keeps the section's value. A `Configure` registered
after it applies on top of the section, and a `PostConfigure` registered after it applies on top of the `Action`.

**What a separate `Configure` can set.** Traces and metrics read from the final options when OpenTelemetry builds the
providers:

- the OTLP exporter settings (`Endpoint`, `Protocol`, `Headers`, `ExportProcessorType`, `Batch` and
  `ServerlessOptimized`), in the `Otlp` of `Tracing` and `Metrics` and, with the OTLP of the logs off
  (`Logging.Otlp.Enabled: false`), in the global `Otlp`: the logs inherit the global `Otlp` and use the options of the
  registration;
- `Metrics.ExportIntervalMilliseconds`;
- `Tracing.SamplingRatio`;
- `Tracing.IgnorePathPrefix`, `Tracing.IgnorePaths`, `Tracing.DataSensitive` and `AllowSensitiveData`.

**What is decided at registration.** These options come from the section and the `Action`. Changed in a separate
`Configure`, or in a configuration source added after the registration, they stop the application from starting with
`Options.Observability.RegistrationOnly;{option}`, such as
`Options.Observability.RegistrationOnly;Tracing.AdditionalSources`: the registration already decided with the previous
value.

- the keys that decide what is registered: `Enabled`, `Otlp.Enabled`, the `Enabled` and `Otlp.Enabled` of each signal,
  `UseConsoleExporterInDevelopment`, `Metrics.RuntimeMetricsEnabled` and `Metrics.ProcessMetricsEnabled`;
- the resource: `ServiceName`, `ServiceVersion`, `ServiceInstanceId`, `ResourceAttributes` and `ConfigureResource`;
- the sources and meters: `Tracing.ActivitySourceName`, `Tracing.AdditionalSources`, `Metrics.MeterName` and
  `Metrics.AdditionalMeters`;
- `ConfigureTracing` and `ConfigureMetrics`, which run on the builder at registration itself;
- everything the logs use: `Logging.IncludeFormattedMessage`, `Logging.IncludeScopes`, `Logging.ParseStateValues`,
  `ConfigureLogging` and, with the logs exported by OTLP, the exporter settings that apply to them (those of the
  global `Otlp` and of `Logging.Otlp`).

The logs are built together with the `ILoggerFactory`, which the host creates before anything else. Reading the final
options there would hang the application when a separate `Configure` depends on logging, such as a vault client that
receives an `ILogger`. So, with the logs exported by OTLP, an `Otlp.Headers` set separately stops the application from
starting with `Options.Observability.RegistrationOnly;Otlp.Headers`. For the collector credential, the recommended
path is the `Tooark.Secrets` configuration source (`builder.Configuration.AddTooarkSecretsAws()`, for example), added
before the registration: the value reaches the section and applies to the three signals. Without an endpoint at
registration, the logs fail with `Options.Observability.RegistrationOnly;Otlp.Endpoint` when the `ILoggerFactory` is
created.

```csharp
using Tooark.Observability.Injections;
using Tooark.Secrets.Aws.Injections;

var builder = WebApplication.CreateBuilder(args);

// ✅ The vault source before the registration. With "Secrets": { "SecretsPrefix": "arkuest/prod" }, the secret
// "arkuest/prod/Observability/Otlp/Headers" (for example, "x-api-key=...") becomes the key Observability:Otlp:Headers
builder.Configuration.AddTooarkSecretsAws();
builder.Services.AddTooarkOpenTelemetry(builder.Configuration);

// ❌ The source after the registration: the logs were already built without the credential, and the application does
// not start, with Options.Observability.RegistrationOnly;Otlp.Headers
// builder.Services.AddTooarkOpenTelemetry(builder.Configuration);
// builder.Configuration.AddTooarkSecretsAws();
```

The `Observability__Otlp__Headers` environment variable also reaches the section before the registration, because the
host reads the environment variables when it builds the configuration.

The final OTLP endpoint and headers are checked when the application starts (`ValidateOnStart`). Without a host, as in
a console application that builds the `ServiceProvider` itself, the failure comes when the provider of the signal is
built. To get the failure right after building the container, call
`provider.GetService<IStartupValidator>()?.Validate()`. The value checked holds until the application restarts: a
reload of the section does not reach `IOptions<ObservabilityOptions>`, `IOptionsMonitor<ObservabilityOptions>` or the
providers, and it is not checked. On 5.0.0 `IOptionsMonitor<ObservabilityOptions>` followed the reload, without
reaching the providers already built.

---

## 📊 Configuration Options

Each table gives the Tooark default and what the option is for; below it, the practical effect of the options that
need more explanation. Lists (`IgnorePaths`, `SensitiveRequestHeaders`, `AdditionalSources`, `AdditionalMeters`)
given in `appsettings.json` **add to** the defaults, they do not replace them. To replace a whole list, assign the
array through the overload with `Action<ObservabilityOptions>`.

The `Observability` section is read with the
[strict configuration](https://github.com/Tooark/nuget-tooark/blob/main/README.md#️-strict-configuration), at
registration and even with `Enabled: false`: a key the package does not know, such as
`"Tracing": { "SampligRatio": 0.1 }`, stops the application from starting with
`Options.Configuration.UnknownKey;Observability;SampligRatio` (`InternalServerErrorException`).
`"Tooark": { "StrictConfiguration": false }` turns the check off.

### ObservabilityOptions

| Property                          | Type                      | Default | What it is for                                                                          |
| --------------------------------- | ------------------------- | ------- | --------------------------------------------------------------------------------------- |
| `Enabled`                         | bool                      | `true`  | Turns OpenTelemetry on in the application; with `false`, no signal is collected         |
| `ServiceName`                     | string?                   | `null`  | Service name (`service.name`); resolution order in the Resource section                 |
| `ServiceVersion`                  | string?                   | `null`  | Service version (`service.version`); resolution order in the Resource section           |
| `ServiceInstanceId`               | string?                   | `null`  | Replica identifier (`service.instance.id`); resolution order in the Resource section    |
| `ResourceAttributes`              | Dictionary<string,string> | `{}`    | Extra Resource attributes (cloud, region, cluster), added to `OTEL_RESOURCE_ATTRIBUTES` |
| `AllowSensitiveData`              | bool                      | `false` | Turns off the span sanitization done by Tooark                                          |
| `UseConsoleExporterInDevelopment` | bool                      | `true`  | In development, writes to the console the signals that do not go to OTLP                |
| `Tracing`                         | TracingOptions            | (new)   | Tracing settings                                                                        |
| `Metrics`                         | MetricsOptions            | (new)   | Metrics settings                                                                        |
| `Logging`                         | LoggingOptions            | (new)   | Logging settings                                                                        |
| `Otlp`                            | OtlpOptions               | (new)   | OTLP exporter shared by the three signals                                               |

- **`Enabled`**: with `false`, no trace, metrics or logs provider is registered, whatever the other options say.
  `TooarkInstrumentation` stays registered, so code that creates spans and metrics through it works with nothing
  collected.
- **`AllowSensitiveData`**: with `true`, the `Tracing.DataSensitive` options stop applying: the query string stays in
  spans and sensitive headers are not marked. Query values are still masked by the OpenTelemetry instrumentation
  itself (`?token=Redacted`), unless the application turns that masking off through the
  `OTEL_DOTNET_EXPERIMENTAL_ASPNETCORE_DISABLE_URL_QUERY_REDACTION` and
  `OTEL_DOTNET_EXPERIMENTAL_HTTPCLIENT_DISABLE_URL_QUERY_REDACTION` variables. It does not affect logs, which Tooark
  never sanitizes.
- **`UseConsoleExporterInDevelopment`**: applies when the environment (`ASPNETCORE_ENVIRONMENT` or
  `DOTNET_ENVIRONMENT`) is `Development` or `Dev`, signal by signal: a signal with OTLP off goes to the console, and
  one with OTLP on does not. In other environments, nothing is written to the console.

After registration, the container's `IOptions<ObservabilityOptions>` carries the resolved values: `ServiceName`,
`ServiceVersion`, `Tracing.ActivitySourceName` and `Metrics.MeterName` are no longer `null` or the bare default
when they were inferred.

Besides the options bindable from `appsettings.json`, `ObservabilityOptions` exposes four callbacks that can only
be set programmatically, through the overload with `Action<ObservabilityOptions>`. Each one runs after the Tooark
configuration:

| Callback            | Type                                  | Use                                                                |
| ------------------- | ------------------------------------- | ------------------------------------------------------------------ |
| `ConfigureTracing`  | `Action<TracerProviderBuilder>?`      | Extra trace instrumentations, processors and exporters             |
| `ConfigureMetrics`  | `Action<MeterProviderBuilder>?`       | Extra metrics instrumentations, views and readers                  |
| `ConfigureLogging`  | `Action<OpenTelemetryLoggerOptions>?` | Extra log processors and exporters                                 |
| `ConfigureResource` | `Action<ResourceBuilder>?`            | Resource detectors (cloud, container); runs last, after the others |

### TracingOptions

| Property             | Type                 | Default                   | What it is for                                                                                                             |
| -------------------- | -------------------- | ------------------------- | -------------------------------------------------------------------------------------------------------------------------- |
| `Enabled`            | bool                 | `true`                    | Turns tracing on; metrics and logs are not affected                                                                        |
| `SamplingRatio`      | double               | `1.0`                     | Fraction of **new** traces that is recorded (0.0 to 1.0)                                                                   |
| `IgnorePathPrefix`   | string?              | `null`                    | Base path put before each `IgnorePaths` item                                                                               |
| `IgnorePaths`        | string[]             | probes, telemetry, robots | Paths of incoming requests that produce no span                                                                            |
| `ActivitySourceName` | string               | `Tooark`                  | Main ActivitySource; left at the default, it becomes the service name, with `Tooark` as fallback and always registered too |
| `AdditionalSources`  | string[]             | `[]`                      | Other ActivitySources collected; a span from an unregistered source is not recorded                                        |
| `DataSensitive`      | DataSensitiveOptions | (defaults)                | Query string and sensitive headers in spans                                                                                |
| `Otlp`               | OtlpOverrideOptions? | `null`                    | OTLP settings for traces only                                                                                              |

- **`SamplingRatio`**: decides only the traces that start in this application. A request that arrives with a
  `traceparent` follows the caller's decision: if the caller recorded, this application records; if it did not, this
  one does not either, whatever the ratio. With `0.25`, about one in four new traces is recorded, chosen by TraceId;
  with `0.0`, no new trace is recorded, but those that arrive marked as recorded still are. Out-of-range values
  become `0.0` or `1.0`.
- **`IgnorePaths`**: takes infrastructure calls out of tracing, since they are frequent and say nothing about how
  the application is used. Applies only to requests received by ASP.NET Core; metrics and logs of those requests
  remain. Matching is **by whole segment**, case-insensitive: `/health` ignores `/health`, `/health/` and
  `/health/live`, but not `/healthcare`. Blank entries are discarded. Default:
  - health probes: `/health`, `/healthz`, `/livez`, `/ready`, `/readyz`, `/alive` and `/ping`;
  - telemetry collection: `/metrics`, `/traces` and `/logs`;
  - files requested by browsers and robots: `/favicon.ico` and `/robots.txt`.

  If the application has a business route with one of these names (`/logs`, for example), replace the whole list
  in code: through `appsettings.json` items only add up.

- **`IgnorePathPrefix`**: for applications published under a base path. With `"/api"`, the `/health` item ignores
  `/api/health`, and `/health` without the prefix is traced again. `"api/"` and `"/api"` have the same effect.

### DataSensitiveOptions (Tracing)

| Property                  | Type     | Default                        | What it is for                                                        |
| ------------------------- | -------- | ------------------------------ | --------------------------------------------------------------------- |
| `HideQueryParameters`     | bool     | `true`                         | Removes the query string (names and values) from span attributes      |
| `HideHeaders`             | bool     | `true`                         | Marks in spans that sensitive headers were present, without the value |
| `SensitiveRequestHeaders` | string[] | credentials and tokens (below) | Request headers treated as sensitive by `HideHeaders`                 |

All three apply to spans of incoming requests (ASP.NET Core) and outgoing ones (HttpClient). They do not apply to
logs or metrics.

- **`HideQueryParameters`**: with `true`, the `url.query` attribute leaves the spans of incoming requests and the
  query leaves `url.full` in outgoing ones; the legacy `http.target`, when present with a query, is rewritten with the
  path only (`/api/users?token=xxx` → `/api/users`). With `false`, the query stays, with the parameter names and the
  values masked by the OpenTelemetry instrumentation (see `AllowSensitiveData`).
- **`HideHeaders`**: with `true`, for each listed header present in the request, the span gets
  `http.request.header.{name}` with the value `[REDACTED]`, so the trace shows the call carried a credential without
  exposing it. With `false`, nothing is recorded about those headers. Tooark never copies a header value into a span.
- **`SensitiveRequestHeaders`**: compared case-insensitively. Only request headers are checked; response headers,
  such as `set-cookie`, are not. Default:
  - `authorization`, `proxy-authorization` and `cookie`;
  - `x-api-key`, `api-key` and `apikey`;
  - `x-auth-token` and `x-access-token`;
  - `x-csrf-token` and `x-xsrf-token` (anti-forgery tokens);
  - `x-functions-key` and `ocp-apim-subscription-key` (Azure Functions and API Management);
  - `x-ms-token-aad-access-token` and `x-ms-token-aad-id-token` (Azure App Service authentication) and `x-azure-access-token`;
  - `x-amz-security-token`, `x-amzn-oidc-accesstoken` and `x-amzn-oidc-data` (AWS and Application Load Balancer authentication);
  - `x-goog-api-key`, `x-goog-iap-jwt-assertion` and `x-google-oauth-access-token` (Google Cloud and Identity-Aware Proxy);
  - `x-vault-token` (HashiCorp Vault, used by `Tooark.Secrets.Vault`).

### MetricsOptions

| Property                     | Type                 | Default  | What it is for                                                                                                    |
| ---------------------------- | -------------------- | -------- | ----------------------------------------------------------------------------------------------------------------- |
| `Enabled`                    | bool                 | `true`   | Turns metrics collection on; traces and logs are not affected                                                     |
| `ExportIntervalMilliseconds` | int?                 | `null`   | Interval between OTLP sends: 60000, or 5000 with `ServerlessOptimized`                                            |
| `RuntimeMetricsEnabled`      | bool                 | `true`   | .NET runtime metrics: garbage collections, managed memory, thread pool, JIT, exceptions and locks                 |
| `ProcessMetricsEnabled`      | bool                 | `true`   | Process metrics as seen by the operating system: CPU, memory and threads                                          |
| `MeterName`                  | string               | `Tooark` | Main Meter; left at the default, it becomes the service name, with `Tooark` as fallback and always registered too |
| `AdditionalMeters`           | string[]             | `[]`     | Other Meters collected; a metric from an unregistered Meter is not collected                                      |
| `Otlp`                       | OtlpOverrideOptions? | `null`   | OTLP settings for metrics only                                                                                    |

- **`ExportIntervalMilliseconds`**: at each interval, the accumulated value of each metric is read and sent. Shorter
  keeps dashboards closer to real time and reduces what is lost on an unannounced shutdown, with more sends. Values
  less than or equal to zero apply the default. The `Otlp:Batch` options do not apply to metrics.
- **`RuntimeMetricsEnabled`** and **`ProcessMetricsEnabled`**: turn off to reduce the number of series in the
  backend, for example when the platform (Kubernetes, ECS, Cloud Run) already measures the container.

### LoggingOptions

| Property                  | Type                 | Default | What it is for                                                      |
| ------------------------- | -------------------- | ------- | ------------------------------------------------------------------- |
| `Enabled`                 | bool                 | `true`  | Sends `ILogger` logs through OpenTelemetry, with TraceId and SpanId |
| `IncludeFormattedMessage` | bool                 | `true`  | Log body with the message already built, values in the text         |
| `IncludeScopes`           | bool                 | `true`  | Includes in logs the values of scopes opened with `BeginScope`      |
| `ParseStateValues`        | bool                 | `true`  | `LogRecord.State` always null, values only in the attributes        |
| `Otlp`                    | OtlpOverrideOptions? | `null`  | OTLP settings for logs only                                         |

- **`Enabled`**: OpenTelemetry joins as one more `ILogger` provider; the other providers remain. The level filters of
  the `Logging` section apply either way.
- **`IncludeFormattedMessage`**: for `logger.LogInformation("Order {OrderId} from customer {Customer}", 7, "Ana")`,
  with `true` the body is `Order 7 from customer Ana` and the template goes in the `{OriginalFormat}` attribute; with
  `false`, the body is the template. Either way `OrderId` and `Customer` go as attributes: turning it off does not hide
  sensitive data. Turn it off when the log tool groups by body.
- **`IncludeScopes`**: every log of a request carries `RequestId`, `RequestPath`, `ConnectionId`, `TraceId`, `SpanId`,
  `ParentId` and the application scopes, to filter all logs of a request or an order. It increases the size of each
  log. Over OTLP, a plain-text scope (`BeginScope("order 7")`) is not sent: use key/value pairs, with keys that do not
  repeat across nested scopes.
- **`ParseStateValues`**: the exported attributes are the same with both values. With `false`, `LogRecord.State`
  holds the object passed to `ILogger`. Change it only if a processor of yours reads `LogRecord.State`.

Log content does not go through the `DataSensitiveOptions` sanitization: do not log secrets in messages or scopes.

### OtlpOptions

| Property              | Type             | Default    | What it is for                                                 |
| --------------------- | ---------------- | ---------- | -------------------------------------------------------------- |
| `Enabled`             | bool             | `false`    | Turns on sending traces, metrics and logs to an OTLP collector |
| `Endpoint`            | string?          | `null`     | Collector address; required with `Enabled`                     |
| `Protocol`            | EProtocolOtlp    | `grpc`     | `grpc` (port 4317) or `http` (port 4318, protobuf body)        |
| `ExportProcessorType` | EProcessorType   | `batch`    | `batch` (queue and background send) or `simple` (item by item) |
| `ServerlessOptimized` | bool             | `false`    | Sends more often, to lose less on an abrupt shutdown           |
| `Headers`             | string?          | `null`     | Headers of each send, usually the provider credential          |
| `Batch`               | OtlpBatchOptions | (defaults) | Queue, batch and timeout of the batch send                     |

- **`Endpoint`**: this value is what counts; Tooark does not read the `OTEL_EXPORTER_OTLP_ENDPOINT` variable. A
  missing address, or one that is not an absolute URL, stops the application from starting
  (`Options.Otlp.Endpoint.Invalid`), checked at start with the final options. The logs use the address of the
  registration: without it, they fail with `Options.Observability.RegistrationOnly;Otlp.Endpoint` (see [Where the
  options come from](#where-the-options-come-from)).
- **`ExportProcessorType`**: with `batch`, the application request does not wait for the send. With `simple`, each
  span or log is sent as soon as it ends, on the thread that ended it, which waits for the collector's response: it is
  for debugging and makes requests slower in production. Applies to traces and logs; metrics follow their own
  interval.
- **`ServerlessOptimized`**: for platforms that stop or freeze the instance without waiting for the send. The values
  applied are in [Serverless Environments](#-serverless-environments).
- **`Headers`**: format `key1=value1,key2=value2`. Each pair is split at the first `=`, so the value may contain `=`,
  like Base64 padding (`Authorization=Basic dXNlcjpzZW5oYQ==`). Names accept letters, digits, `.`, `_` and `-`; a pair
  without a name or a value, or with a line break, stops the application from starting. Keep the value in a secret
  store or an environment variable.

**HTTP protocol and the signal path.** With `"Protocol": "http"`, each signal is sent to its own path: `/v1/traces`, `/v1/metrics` and `/v1/logs`. Give only the collector address (`http://otel-collector:4318`) or the provider base URL (`https://.../otlp`), in the global OTLP or in a signal's: the package appends the path. An address that already ends in one of those paths is used as is. With gRPC the address is never changed.

`http/protobuf`, as OpenTelemetry writes it, is accepted as `http`. A value that does not exist in `Protocol` or `ExportProcessorType` stops the application from starting, with `Invalid.Parameter;{value}`.

### OtlpBatchOptions

They apply to traces and logs with `ExportProcessorType` `batch`. Spans and logs go into an in-memory queue, and a
background thread sends them in batches.

| Property                      | Type | Default | What it is for                                                                  |
| ----------------------------- | ---- | ------- | ------------------------------------------------------------------------------- |
| `MaxQueueSize`                | int  | `2048`  | How many items can wait in the queue; with the queue full, new ones are dropped |
| `MaxExportBatchSize`          | int  | `512`   | How many items go, at most, in each send (capped at `MaxQueueSize`)             |
| `ScheduledDelayMilliseconds`  | int  | `5000`  | Interval between two sends; the queue also goes out when it holds a full batch  |
| `ExporterTimeoutMilliseconds` | int  | `10000` | Maximum time of each send to the collector                                      |

- **`MaxQueueSize`**: the queue fills up when the collector is slow or down. New items are dropped until there is
  room; the application neither waits nor fails. Increase it to absorb peaks, at the cost of more memory.
- **`ScheduledDelayMilliseconds`**: shorter makes data show up sooner in the backend and reduces what is lost on an
  abrupt shutdown, with more sends. Zero or a negative value applies the default, since the batch processor needs at
  least 1 millisecond.
- **`ExporterTimeoutMilliseconds`**: once this time passes, the send is canceled and counts as a failure, and the items
  of that batch are not sent again. The time includes building the batch and waiting for the collector's response.
  Increase it for a distant or slow collector; decrease it so the send thread is not stuck when the collector does not
  answer.

Values less than or equal to zero apply the default. With `ServerlessOptimized`, the fields not given follow the
serverless values.

### OtlpOverrideOptions and OtlpBatchOverrideOptions

Used in `Tracing:Otlp`, `Metrics:Otlp` and `Logging:Otlp`. They have the same fields as `OtlpOptions` and `OtlpBatchOptions`, but all nullable: fields not provided (`null`) inherit the value of the global OTLP; provided fields override the global one, even when equal to the defaults (e.g. `Enabled: false` disables OTLP for that signal only).

---

## 🎯 Default Behavior

### Resource (Service Identification)

OpenTelemetry uses the Resource to identify the origin of the telemetry data. Each value comes from the first
source in the row that is filled in; empty or whitespace-only values fall through to the next one:

| Attribute                     | Source                                                                                                                                                          |
| ----------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `service.name`                | `ServiceName` → `OTEL_SERVICE_NAME` → entry assembly name → `"unknown_service"`                                                                                 |
| `service.version`             | `ServiceVersion` → `service.version` in `OTEL_RESOURCE_ATTRIBUTES` → `AssemblyInformationalVersion` without `+commit` → `AssemblyVersion` → `"unknown_version"` |
| `service.instance.id`         | `ServiceInstanceId` → `OTEL_SERVICE_INSTANCE_ID` → `Guid.NewGuid()`                                                                                             |
| `deployment.environment.name` | `ASPNETCORE_ENVIRONMENT` → `DOTNET_ENVIRONMENT` (from `IConfiguration`, then from the process environment) → `"unknown_environment"`                            |
| `deployment.environment`      | Same value as above (legacy key, kept for compatibility)                                                                                                        |
| `host.name`                   | `Environment.MachineName`                                                                                                                                       |
| `process.pid`                 | `Environment.ProcessId`, as a number                                                                                                                            |
| `process.runtime.*`           | .NET runtime information                                                                                                                                        |

The informational version is the `<Version>` of the project (`2.3.0`, `2.3.0-beta.1`); the `+<commit>` suffix
the SDK appends is dropped. Without a `<Version>`, the SDK default yields `1.0.0`.

> **Changed in 4.8.0**: `service.version` was read from the four-part `AssemblyVersion` (`2.3.0.0`) and now
> comes from the informational version (`2.3.0`); `process.pid` was a string and is now a number; and
> `OTEL_SERVICE_NAME` was overridden by the assembly name and now wins over it. Review dashboard filters that
> depend on the old values.

#### Attributes from the environment (`OTEL_*`)

The Resource variables `OTEL_SERVICE_NAME`, `OTEL_SERVICE_INSTANCE_ID` and `OTEL_RESOURCE_ATTRIBUTES` are honored
without any code. `OTEL_RESOURCE_ATTRIBUTES` takes a comma-separated
`key=value` list and puts every pair into the Resource of traces, metrics and logs:

```bash
OTEL_SERVICE_NAME=orders-api
OTEL_RESOURCE_ATTRIBUTES=cloud.provider=aws,cloud.region=us-east-1,k8s.cluster.name=cluster-a,tenant.id=tenant-123
```

When the same key is also present in `Observability:ResourceAttributes`, the `appsettings.json` value wins.
Prefer the keys of the [OpenTelemetry semantic conventions](https://opentelemetry.io/docs/specs/semconv/resource/)
(`cloud.provider`, `cloud.region`, `k8s.cluster.name`): backends recognize them, unlike free-form keys. A value
that changes per request, such as a tenant in a multi-tenant deployment, is not a Resource attribute — put it on
the span or in Baggage.

#### Resource detectors (`ConfigureResource`)

Automatic detection of cloud, container and host metadata lives in the OpenTelemetry **contrib** packages
(`OpenTelemetry.Resources.AWS`, `.Azure`, `.Gcp`, `.Container`, `.Host`, `.Process`). They query the cloud
metadata service at startup, and some are still in beta, so they are **not** dependencies of
`Tooark.Observability`. Install only the ones you want and plug them in through the `ConfigureResource`
callback, which runs last, after the Tooark attributes and `ResourceAttributes`:

```csharp
// dotnet add package OpenTelemetry.Resources.AWS
// dotnet add package OpenTelemetry.Resources.Container
builder.Services.AddTooarkOpenTelemetry(builder.Configuration, options =>
{
    options.ConfigureResource = resource => resource
        .AddAWSECSDetector()       // OpenTelemetry.Resources.AWS
        .AddContainerDetector();   // OpenTelemetry.Resources.Container
});
```

The callback is optional: Tooark works the same without it and does not depend on those packages. The
detector method names vary between versions of the contrib packages, so check the version you install. Tooark
does not guarantee that the attributes added by third-party detectors are applied — that depends on the package
version and on the environment the application runs in (a detector outside its cloud adds nothing).

### Tracing

When enabled (`Tracing.Enabled = true`):

- **Sources**: the `ActivitySource` named by `ActivitySourceName` (the service name when the default is kept)
  plus `Tooark`, always registered, plus `AdditionalSources`. A span from a source that is not registered is
  discarded silently.
- **ASP.NET Core Instrumentation**: automatically captures traces of incoming HTTP requests
- **HTTP Client Instrumentation**: captures traces of outgoing HTTP requests (HttpClient)
- **Ignored paths**: incoming requests in `IgnorePaths` produce no span. Matching is by whole segment: `/health`
  ignores `/health/live`, but not `/healthcare`. The default list is under `TracingOptions`.
- **RecordException**: exceptions are automatically recorded on the spans
- **Sampling**: `SamplingRatio` decides the fraction of traces that start in this application; a request that
  arrives with a `traceparent` follows the caller's decision.

### Sensitive Data Sanitization

When `AllowSensitiveData = false` (default):

- **Query string**: removed from the attributes of the current semantic conventions — `url.query` (ASP.NET Core) and `url.full` (HttpClient); the legacy `http.target` attribute is rewritten when present with a query (e.g. `/api/users?token=xxx` → `/api/users`)
- **Sensitive headers**: the span gets `http.request.header.{name}` with `[REDACTED]` for each listed header present in the request; the value is never copied

With `AllowSensitiveData = true`, the `Tracing.DataSensitive` options stop applying. Sanitization applies to spans only: log content is not masked.

### Metrics

When enabled (`Metrics.Enabled = true`):

- **Meters**: the `Meter` named by `MeterName` (the service name when the default is kept) plus `Tooark`,
  always registered, plus `AdditionalMeters`. A measurement from a meter that is not registered is discarded
  silently.
- **ASP.NET Core Instrumentation**: metrics of incoming HTTP requests
- **HTTP Client Instrumentation**: metrics of outgoing HTTP calls
- **Runtime Instrumentation**: .NET runtime metrics (GC, threads, etc.) when `RuntimeMetricsEnabled = true`
- **Process Instrumentation**: process metrics (CPU, memory) when `ProcessMetricsEnabled = true`
- **Export interval**: metrics are exported through OTLP every `ExportIntervalMilliseconds` (default: 60s; 5s when the effective OTLP has `ServerlessOptimized` enabled)

### Logging

When enabled (`Logging.Enabled = true`):

- Integrates with `Microsoft.Extensions.Logging`
- Exports logs through OTLP together with traces and metrics
- Automatically correlates logs with traces (TraceId/SpanId)

### Exporters

| Exporter    | Activation                                                                                       | Type |
| ----------- | ------------------------------------------------------------------------------------------------ | ---- |
| **OTLP**    | `Otlp.Enabled = true` + `Otlp.Endpoint` configured, global or per signal                         | Push |
| **Console** | `Development` or `Dev` environment + `UseConsoleExporterInDevelopment` + OTLP of that signal off | Push |

> **Note**: This package **does not expose HTTP endpoints** for metrics collection (such as Prometheus' `/metrics`). It uses the **push** model through OTLP only.

---

## 🔌 Collector Integration

### OpenTelemetry Collector (gRPC)

```json
{
  "Observability": {
    "ServiceName": "MyService",
    "Otlp": {
      "Enabled": true,
      "Endpoint": "http://otel-collector:4317",
      "Protocol": "grpc"
    }
  }
}
```

### OpenTelemetry Collector (HTTP)

```json
{
  "Observability": {
    "ServiceName": "MyService",
    "Otlp": {
      "Enabled": true,
      "Endpoint": "http://otel-collector:4318",
      "Protocol": "http"
    }
  }
}
```

### Jaeger

```json
{
  "Observability": {
    "ServiceName": "MyService",
    "Otlp": {
      "Enabled": true,
      "Endpoint": "http://jaeger:4317",
      "Protocol": "grpc"
    }
  }
}
```

### Grafana Cloud / Tempo

```json
{
  "Observability": {
    "ServiceName": "MyService",
    "Otlp": {
      "Enabled": true,
      "Endpoint": "https://otlp-gateway-prod-us-central-0.grafana.net/otlp",
      "Protocol": "http",
      "Headers": "Authorization=Basic <base64-encoded-credentials>"
    }
  }
}
```

### Azure Monitor / Application Insights

For Azure Monitor, use the `Azure.Monitor.OpenTelemetry.Exporter` package and configure it through the callback:

```csharp
builder.Services.AddTooarkOpenTelemetry(builder.Configuration, options =>
{
    options.ConfigureTracing = builder =>
    {
        builder.AddAzureMonitorTraceExporter(o =>
        {
            o.ConnectionString = "<connection-string>";
        });
    };

    options.ConfigureMetrics = builder =>
    {
        builder.AddAzureMonitorMetricExporter(o =>
        {
            o.ConnectionString = "<connection-string>";
        });
    };
});
```

---

## 🚀 Serverless Environments

Serverless containers can be shut down at any time (scale-to-zero), causing **telemetry data loss** if the shutdown happens before the buffer is flushed.

### ServerlessOptimized

Automatically tunes the batch settings to minimize data loss:

| Parameter                              | Default Value | Serverless Value | Impact                                 |
| -------------------------------------- | ------------- | ---------------- | -------------------------------------- |
| `ScheduledDelayMilliseconds`           | 5000ms        | 1000ms           | Flush every second                     |
| `MaxExportBatchSize`                   | 512           | 128              | Smaller batches, more frequent exports |
| `MaxQueueSize`                         | 2048          | 512              | Less data at risk of loss              |
| `Metrics.ExportIntervalMilliseconds`\* | 60000ms       | 5000ms           | Metrics exported more often            |

\* Metrics use a periodic reader (not the Batch processor); the serverless interval is only applied when `Metrics.ExportIntervalMilliseconds` was not provided.

The serverless values are applied only to the batch fields **not customized**: any value explicitly set by the user is kept, even when equal to the standard default.

### Recommendations by Environment

| Scenario                              | Recommended Configuration              |
| ------------------------------------- | -------------------------------------- |
| Traditional servers (VMs, bare metal) | Default (`ServerlessOptimized: false`) |
| Kubernetes with persistent pods       | Default (`ServerlessOptimized: false`) |
| AWS ECS (Fargate or EC2)              | `ServerlessOptimized: true`            |
| GCP Cloud Run                         | `ServerlessOptimized: true`            |
| Azure Container Apps                  | `ServerlessOptimized: true`            |
| AWS Lambda                            | `ExportProcessorType: simple`          |
| GCP Cloud Functions                   | `ExportProcessorType: simple`          |
| Azure Functions                       | `ExportProcessorType: simple`          |

### Graceful Shutdown

The OpenTelemetry SDK does a `ForceFlush` automatically during shutdown. Configure enough time:

- **AWS ECS**: `stopTimeout` in the task definition (default: 30s)
- **GCP Cloud Run**: `terminationGracePeriodSeconds` (default: 10s)
- **Kubernetes**: `terminationGracePeriodSeconds` in the Pod spec

---

## 📝 Usage Examples

### Full Example with an API

```csharp
using Tooark.Observability.Injections;

var builder = WebApplication.CreateBuilder(args);

// Configures services
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Configures OpenTelemetry
builder.Services.AddTooarkOpenTelemetry(builder.Configuration);

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseAuthorization();
app.MapControllers();

app.Run();
```

With `appsettings.json`:

```json
{
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft.AspNetCore": "Warning"
    }
  },
  "Observability": {
    "ServiceName": "MyAPI",
    "ServiceVersion": "1.0.0",
    "Otlp": {
      "Enabled": true,
      "Endpoint": "http://otel-collector:4317"
    }
  }
}
```

### Creating Custom Traces

Inject `TooarkInstrumentation`: its `ActivitySource` is already registered under the resolved name (the
service name, `orders-api` for instance), so the spans show up in the backend under the service, not under
`Tooark`, and the application never repeats the string:

```csharp
using System.Diagnostics;
using Tooark.Observability;

public class OrderService
{
    private readonly ActivitySource _activitySource;

    public OrderService(TooarkInstrumentation telemetry)
    {
        _activitySource = telemetry.ActivitySource;   // name: "orders-api"
    }

    public async Task ProcessOrder(int orderId)
    {
        using var activity = _activitySource.StartActivity("ProcessOrder");
        activity?.SetTag("order.id", orderId);

        try
        {
            // Processing logic...
            activity?.SetTag("order.status", "success");
        }
        catch (Exception ex)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            activity?.AddException(ex);
            throw;
        }
    }
}
```

A static `new ActivitySource("Tooark")`, as in earlier versions, keeps working: the `Tooark` source is always
registered. A static source with any other name has to be listed in `Tracing.AdditionalSources`, or its spans
are discarded without any error.

### Creating Custom Metrics

The same singleton exposes the `Meter`, registered under the resolved `MeterName`:

```csharp
using System.Diagnostics;
using System.Diagnostics.Metrics;
using Tooark.Observability;

public class OrderService
{
    private readonly Counter<long> _ordersProcessed;
    private readonly Histogram<double> _processingTime;

    public OrderService(TooarkInstrumentation telemetry)
    {
        _ordersProcessed = telemetry.Meter.CreateCounter<long>("orders.processed");
        _processingTime = telemetry.Meter.CreateHistogram<double>("orders.time_ms");
    }

    public async Task ProcessOrder(int orderId)
    {
        var sw = Stopwatch.StartNew();

        // Processing logic...

        sw.Stop();
        _ordersProcessed.Add(1, new KeyValuePair<string, object?>("type", "new"));
        _processingTime.Record(sw.ElapsedMilliseconds);
    }
}
```

Instruments are created once per meter name, so keep them in fields of a singleton or create them in the
constructor, as above, instead of on every call. A static `new Meter("Tooark")` keeps working as well.

---

## 📋 Dependencies

| Package                                                                 | Version     | Description                            |
| ----------------------------------------------------------------------- | ----------- | -------------------------------------- |
| [`Tooark.Exceptions`](https://www.nuget.org/packages/Tooark.Exceptions) | 5.x         | Custom exceptions                      |
| `Microsoft.AspNetCore.App` (framework reference)                        | 10.x        | ASP.NET Core shared framework          |
| `OpenTelemetry`                                                         | 1.21.x      | OpenTelemetry base SDK                 |
| `OpenTelemetry.Exporter.Console`                                        | 1.21.x      | Console exporter (development)         |
| `OpenTelemetry.Exporter.OpenTelemetryProtocol`                          | 1.21.x      | OTLP exporter (gRPC/HTTP)              |
| `OpenTelemetry.Extensions.Hosting`                                      | 1.21.x      | Integration with the .NET Host         |
| `OpenTelemetry.Instrumentation.AspNetCore`                              | 1.21.x      | Automatic ASP.NET Core instrumentation |
| `OpenTelemetry.Instrumentation.Http`                                    | 1.21.x      | Automatic HttpClient instrumentation   |
| `OpenTelemetry.Instrumentation.Process`                                 | 1.21.0-rc.1 | Automatic Process instrumentation      |
| `OpenTelemetry.Instrumentation.Runtime`                                 | 1.21.x      | .NET runtime metrics                   |

> `OpenTelemetry.Instrumentation.Process` is only published as a pre-release (`rc`) by the OpenTelemetry
> project. This package pins it to the `rc` that matches the OpenTelemetry line in use, which is why NuGet
> shows a pre-release dependency on a stable package (warning `NU5104`). It is the only pre-release dependency
> in the Tooark family.

---

## ⚠️ Important Notes

1. **Lifecycle managed by the host**: OpenTelemetry is registered through `services.AddOpenTelemetry()`, ensuring proper management of `TracerProvider`, `MeterProvider` and graceful shutdown.

2. **No silent break**: If no exporter is configured, the application keeps working normally, just without exporting telemetry.

3. **Console Exporter in Development**: in the `Development` or `Dev` environment, with `UseConsoleExporterInDevelopment = true`, each signal whose OTLP is off is written to the console.

4. **No /metrics endpoint**: This package uses the **push** model (OTLP). It does not expose HTTP endpoints for Prometheus-style scraping.

5. **ResourceAttributes normalization**: Keys are normalized automatically: `lowercase`, spaces → `.`, invalid characters → `_`. The pairs in `OTEL_RESOURCE_ATTRIBUTES` are also applied; on the same key, `appsettings.json` wins.

6. **Callbacks for customization**: Use `ConfigureTracing`, `ConfigureMetrics` and `ConfigureLogging` to add instrumentations or advanced settings, and `ConfigureResource` for the resource detectors of the contrib packages.

7. **Source and meter names**: with `ActivitySourceName` and `MeterName` left at the default, the main source and meter take the service name, and `Tooark` stays registered as well. `TooarkInstrumentation` hands both to the application already registered.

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
