[Home](../../README.md) · [Documentation](../README.md)

# Telemetry

`Aurore.Foundation.Telemetry` sends **logs, metrics and traces over OTLP to one OpenTelemetry Collector**, which decides where the data goes next. The service knows one address; backends can change without touching the service.

```
dotnet add package Aurore.Foundation.Telemetry
```

```csharp
builder.AddStandardTelemetry(appSettings.AppInformation, appSettings.Telemetry);
```

It also registers a console logger so logs stay visible when the collector is unreachable: **single-line, with a time of day, in Development; JSON with UTC ISO-8601 timestamps and scopes elsewhere** (one JSON object per line, ready for a container log driver). The default logging providers are cleared first.

At startup the effective protocol, endpoint and sampling ratio are logged once, because OTLP export failures are silent (the SDK only reports them through its own diagnostics), so a wrong endpoint or protocol would otherwise go unnoticed.

## Settings

```json
"Telemetry": {
  "Otlp": { "Endpoint": "http://collector:4317", "Protocol": "Grpc", "Headers": "", "RequestTimeoutSeconds": 10 },
  "ResourceAttributes": { "deployment.region": "eu-west-1" },
  "Logging": { "IncludeScopes": true, "ParseStateValues": true, "BatchExport": { } },
  "Metrics": { "ExportToConsole": false, "ExportIntervalSeconds": 60, "ExportTimeoutSeconds": 30 },
  "Tracing": { "SamplingRatio": 1.0, "ExcludedIncomingPaths": [], "ExcludedOutgoingPaths": [], "ExportToConsole": false, "BatchExport": { } }
}
```

### `Otlp`: the collector

| Key | Default | Meaning |
|---|---|---|
| `Endpoint` | required | Base URL of the collector: `http://collector:4317` for gRPC or `http://collector:4318` for HTTP. Absolute; **a local address is refused in production**. |
| `Protocol` | required | `Grpc` or `HttpProtobuf` (any casing). |
| `Headers` | empty | Extra headers sent with every export, as comma-separated `key=value` pairs (for example an authentication token). **Secrets belong in environment variables or a secret store.** |
| `RequestTimeoutSeconds` | 10 | Timeout of each request to the collector. Greater than 0. |

- **gRPC** (port 4317) uses the endpoint as is.
- **HTTP/protobuf** (port 4318) needs the per-signal path (`/v1/traces`, `/v1/metrics`, `/v1/logs`). The SDK does not add it when the endpoint is set in code, so the package appends it: configure only the base URL.

### `ResourceAttributes`

Extra attributes attached to **everything** the service exports, such as the region. Name → value.

### `Logging`

| Key | Default | Meaning |
|---|---|---|
| `IncludeScopes` | `true` | Export log scopes (correlation id, user id, …) with each log record. |
| `ParseStateValues` | `true` | Export the structured values of the message as attributes. |
| `BatchExport` | see below | How log records are batched. |

### `Metrics`

| Key | Default | Meaning |
|---|---|---|
| `ExportToConsole` | `false` | Also write metrics to the console, useful without a collector. |
| `ExportIntervalSeconds` | 60 | Interval between two exports. Greater than 0. |
| `ExportTimeoutSeconds` | 30 | Maximum time an export may take. Greater than 0. |

### `Tracing`

| Key | Default | Meaning |
|---|---|---|
| `SamplingRatio` | 1.0 | Fraction of traces kept, 0 to 1: `1.0` keeps all, `0.1` keeps one in ten. **Head sampling**, decided when the trace starts and parent-based (a request keeps the decision of its caller). To keep errors and slow traces, leave it at 1.0 and sample in the Collector. |
| `ExcludedIncomingPaths` | `[]` | Path prefixes of incoming requests that are not traced. |
| `ExcludedOutgoingPaths` | `[]` | Path prefixes of outgoing HTTP calls that are not traced. |
| `ExportToConsole` | `false` | Also write spans to the console. |
| `BatchExport` | see below | How spans are batched. |

`/health/` is **never traced**, whatever is configured: probes are frequent and uninteresting.

### `BatchExport` (logs and traces)

| Key | Default | Meaning |
|---|---|---|
| `MaxQueueSize` | 2048 | Records buffered in memory; when full, new records are **dropped**. |
| `MaxExportBatchSize` | 512 | Most records sent per export. Not above `MaxQueueSize`. |
| `ScheduledDelaySeconds` | 5 | Delay between two exports. |
| `ExportTimeoutSeconds` | 30 | Maximum time an export may take before being cancelled. |

The defaults are the OpenTelemetry SDK's. All values must be greater than 0.

## What is collected

- **Resource** (on everything): `service.name` (the component, slug case), `service.namespace` (`domain.boundary`, slug case), `service.version` (the assembly version), `service.instance.id` (the machine name), `deployment.environment.name`, plus the platform attributes `aur.service.domain`, `aur.service.boundary`, `aur.service.maintainer` ([`PlatformNames`](../core/constants.md#platformnames)) and your `ResourceAttributes`.
- **Traces**: ASP.NET Core requests, outgoing HTTP calls, Npgsql commands, and the application's own spans: the source named by `AppInformation.ActivitySource`, which the [feature telemetry decorator](../core/features.md#telemetry) and `AppDiagnostics.StartActivity` use.
- **Metrics**: ASP.NET Core, HTTP client, .NET runtime, process and Npgsql.
- **Logs**: everything the host logs, with scopes.
- **Request fields** the pipeline puts on spans and in the log scope: `aur.correlation.id`, the user id, the client address and user agent. With [privacy](../core/privacy.md) on, the personal ones are encrypted: a trace processor re-protects the span tags when the span ends, before any exporter sees them.

## Extending

Everything above is the standard setup; nothing in it is final. Pass a third argument to `AddStandardTelemetry` and add what the service needs, signal by signal. You get the OpenTelemetry builders themselves, so every OpenTelemetry package and extension method works:

```csharp
builder.AddStandardTelemetry(appSettings.AppInformation, appSettings.Telemetry, otel => otel
    .ConfigureResource(resource => ...)     // attributes on every signal
    .WithTracing(tracing => ...)            // sources, instrumentation, sampler, processors
    .WithTraceExporters(tracing => ...)     // more trace exporters
    .WithMetrics(metrics => ...)            // meters, instrumentation, views, exporters
    .WithLogging(logging => ...));          // log processors and exporters
```

Each method can be called more than once, and each runs at a **fixed point** of the standard setup, so you never have to think about order:

| Method | Runs | So that |
|---|---|---|
| `ConfigureResource` | After the standard attributes | Your attributes are added; a key you set again wins. |
| `WithTracing` | After the standard sources, instrumentation and sampler; **before** the privacy processor and the exporters | `SetSampler` replaces the standard sampler. Your processors see every span before it is exported, and personal data they add is still encrypted. |
| `WithTraceExporters` | **After** the privacy processor | Your exporters only ever see protected data. |
| `WithMetrics` | After the standard meters and instrumentation, before the OTLP exporter | Meters, views and readers simply add. |
| `WithLogging` | Before the OTLP log exporter | Your processors enrich log records before they are exported. |

The span pipeline in order: standard sampler → **your sampler** → your processors (`WithTracing`) → privacy processor → OTLP exporter → console exporter (`ExportToConsole`) → **your exporters** (`WithTraceExporters`).

### Quick examples

One simple example of each; the sections below explain them.

```csharp
builder.AddStandardTelemetry(appSettings.AppInformation, appSettings.Telemetry, otel => otel
    // An attribute on everything the service exports (spans, metrics, logs)
    .ConfigureResource(r => r.AddAttributes([new("team", "payments")]))

    // An attribute on every span
    .WithTracing(t => t.AddProcessor(new SpanTagProcessor("deployment.slot", "blue")))

    // Your own spans and metrics
    .WithTracing(t => t.AddSource("Acme.Billing"))
    .WithMetrics(m => m.AddMeter("Acme.Billing"))

    // An instrumentation package (dotnet add package OpenTelemetry.Instrumentation.StackExchangeRedis)
    .WithTracing(t => t.AddRedisInstrumentation())

    // A sampler: keep 10% of the traces
    .WithTracing(t => t.SetSampler(new ParentBasedSampler(new TraceIdRatioBasedSampler(0.1))))

    // Another exporter next to the Collector
    .WithTraceExporters(t => t.AddOtlpExporter("vendor", o => o.Endpoint = new Uri("https://otlp.vendor.example:4317")))

    // A view: drop a metric you do not need
    .WithMetrics(m => m.AddView("http.client.open_connections", MetricStreamConfiguration.Drop))

    // Logs: also print what OpenTelemetry exports
    .WithLogging(l => l.AddConsoleExporter()));
```

```csharp
// The processor of the second example
public sealed class SpanTagProcessor(string key, string value) : BaseProcessor<Activity>
{
    public override void OnStart(Activity activity)
    {
        activity.SetTag(key, value);
    }
}

// Using your own source and meter
static readonly ActivitySource Source = new("Acme.Billing");
static readonly Counter<long> InvoicesIssued = new Meter("Acme.Billing").CreateCounter<long>("invoices.issued");

using var activity = Source.StartActivity("IssueInvoice");   // a span
activity?.SetTag("invoice.id", id);                          // an attribute on this span only
InvoicesIssued.Add(1, new KeyValuePair<string, object?>("channel", "web"));   // a metric, with an attribute
```

### Extend or override

The rule of the whole foundation ([standard, extend, override](../extending.md)): the standard setup stays, what you add runs with it, and what matches something standard replaces it.

| You | Effect | Example |
|---|---|---|
| Add a source, meter, instrumentation, processor, exporter or view | **Extends**: runs next to the standard ones | `.WithTracing(t => t.AddSource("Acme.Billing"))` |
| Add a resource attribute | **Extends** | `new("team", "payments")` |
| Add a resource attribute with a standard key | **Overrides** that attribute only | `new("service.version", "2.0")` |
| Set a sampler | **Overrides** the standard one (a provider has one sampler; combine rules inside yours) | `.SetSampler(new AlwaysOnSampler())` |
| Drop or reshape a standard metric with a view | **Overrides** that metric only | `.AddView("http.client.open_connections", MetricStreamConfiguration.Drop)` |
| Set a filter or enrichment on the ASP.NET Core or HTTP client instrumentation | **Extends**: the excluded paths and `/health/` still apply on top of your filter | `Configure<AspNetCoreTraceInstrumentationOptions>(o => o.Filter = …)` |
| Configure the console logger, or filter it out and add yours | **Overrides** the console output; the OpenTelemetry logs keep flowing | `builder.Logging.AddFilter<ConsoleLoggerProvider>(_ => false)` |

Fixed, whatever you configure: the OTLP exporter, the privacy processor before every exporter, and `/health/` never traced.

### Your own spans and metrics

The package listens to its own sources and meters only. Register yours, or their data is ignored:

```csharp
public static class BillingTelemetry
{
    public static readonly ActivitySource Source = new("Acme.Billing");
    public static readonly Meter Meter = new("Acme.Billing");
    public static readonly Counter<long> InvoicesIssued = Meter.CreateCounter<long>("invoices.issued");
}

builder.AddStandardTelemetry(appSettings.AppInformation, appSettings.Telemetry, otel => otel
    .WithTracing(t => t.AddSource(BillingTelemetry.Source.Name))
    .WithMetrics(m => m.AddMeter(BillingTelemetry.Meter.Name)));

using var activity = BillingTelemetry.Source.StartActivity("IssueInvoice");   // null when nobody listens
activity?.SetTag("invoice.id", id);
BillingTelemetry.InvoicesIssued.Add(1, new KeyValuePair<string, object?>("channel", "web"));
```

Spans on the application's main source need no registration: use `AppDiagnostics.StartActivity("name")` ([application](../core/application.md#appdiagnostics)). A wildcard registers a family: `AddSource("Acme.*")`.

### More instrumentation

Add the instrumentation package and call it on the signal it serves. Tracing and metrics are separate providers, so something you want on both is added on both:

```csharp
// dotnet add package OpenTelemetry.Instrumentation.StackExchangeRedis
otel.WithTracing(t => t.AddRedisInstrumentation());                 // tracing only

// A library that publishes its own ActivitySource and Meter needs no package: register its names.
otel
    .WithTracing(t => t.AddSource("Acme.Messaging"))                // tracing and metrics
    .WithMetrics(m => m.AddMeter("Acme.Messaging"));
```

The package of an instrumentation says which signals it covers and gives the method to call for each.

**The standard ASP.NET Core and HTTP client instrumentation** take their options with `Configure`. Set a filter or an enrichment as in any application: the excluded paths and `/health/` are applied on top of your filter, so you never lose them.

```csharp
builder.Services.Configure<AspNetCoreTraceInstrumentationOptions>(options =>
{
    options.EnrichWithHttpRequest = (activity, request) => activity.SetTag("tenant.id", request.Headers["X-Tenant"].ToString());
    options.Filter = context => context.Request.Path != "/internal/ping";   // /health/ and the excluded paths stay out too
});

builder.Services.Configure<HttpClientTraceInstrumentationOptions>(options =>
    options.FilterHttpRequestMessage = request => request.RequestUri?.Host != "metadata.internal");
```

### Sampler

The standard sampler keeps `Tracing:SamplingRatio` of the traces, parent-based. Set another one in `WithTracing` and it replaces the standard one:

```csharp
otel.WithTracing(t => t.SetSampler(new ParentBasedSampler(new TraceIdRatioBasedSampler(0.05))));   // fixed in code
otel.WithTracing(t => t.SetSampler(new AlwaysOnSampler()));                                         // keep everything
otel.WithTracing(t => t.SetSampler<TenantSampler>());                                               // your own, resolved from the services
```

A sampler of your own derives from `Sampler`:

```csharp
public sealed class TenantSampler : Sampler
{
    public override SamplingResult ShouldSample(in SamplingParameters parameters)
    {
        var premium = parameters.Tags?.Any(x => x is { Key: "tenant.tier", Value: "premium" }) ?? false;

        return new SamplingResult(premium ? SamplingDecision.RecordAndSample : SamplingDecision.Drop);
    }
}
```

Keep in mind that head sampling decides when the trace starts: to keep errors and slow traces, sample in the Collector instead.

### Processors

A processor sees every span when it starts and ends: to enrich, filter or count. Put it in `WithTracing`, so it runs before the exporters:

```csharp
public sealed class TenantProcessor(IHttpContextAccessor http) : BaseProcessor<Activity>
{
    public override void OnStart(Activity activity)
    {
        var tenant = http.HttpContext?.Request.Headers["X-Tenant"].ToString();

        if (string.IsNullOrEmpty(tenant) is false)
            activity.SetTag("tenant.id", tenant);
    }
}

builder.Services.AddHttpContextAccessor();
otel.WithTracing(t => t.AddProcessor<TenantProcessor>());   // resolved from the services
```

Logs have processors too, on `BaseProcessor<LogRecord>`, added with `WithLogging(l => l.AddProcessor(new MyLogProcessor()))`.

### Exporters

OTLP to the Collector stays the main route. Add more exporters next to it, for a second backend, a scrape endpoint or local debugging:

```csharp
// A second OTLP destination, with its own name so its options stay apart from the standard exporter's.
otel.WithTraceExporters(t => t.AddOtlpExporter("vendor", o =>
{
    o.Endpoint = new Uri("https://otlp.vendor.example:4317");
    o.Headers = $"api-key={vendorKey}";
}));

// Metrics scraped by Prometheus (dotnet add package OpenTelemetry.Exporter.Prometheus.AspNetCore, a prerelease).
otel.WithMetrics(m => m.AddPrometheusExporter());
app.MapPrometheusScrapingEndpoint();   // GET /metrics

// Log records on the console as OpenTelemetry sees them.
otel.WithLogging(l => l.AddConsoleExporter());
```

Trace exporters go in `WithTraceExporters`, never in `WithTracing`: there they would see personal data before it is encrypted. To write traces and metrics to the console, the `ExportToConsole` settings are enough.

### Views (metrics)

A view renames, drops or reshapes a metric before it is exported:

```csharp
otel.WithMetrics(m => m
    .AddView("http.client.open_connections", MetricStreamConfiguration.Drop)
    .AddView("invoices.amount", new ExplicitBucketHistogramConfiguration { Boundaries = [10, 50, 100, 500, 1000] }));
```

### Resource

`ResourceAttributes` in the settings covers fixed values. For values known only in code, or a resource detector:

```csharp
otel.ConfigureResource(r => r
    .AddAttributes([new("team", "payments"), new("cloud.region", Environment.GetEnvironmentVariable("REGION") ?? "local")])
    .AddDetector(new MyCloudDetector()));
```

### The console logger and log levels

The package clears the default logging providers and adds its console logger. Everything after `AddStandardTelemetry` on `builder.Logging` still applies:

```csharp
builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Warning);              // per category
builder.Services.Configure<JsonConsoleFormatterOptions>(o => o.IncludeScopes = false);     // reshape the JSON console
builder.Services.Configure<OpenTelemetryLoggerOptions>(o => o.IncludeFormattedMessage = false);
```

To replace the console logger, turn it off with a filter and add yours. Do not call `ClearProviders()` after `AddStandardTelemetry`: it would also remove the OpenTelemetry logger, and no log would reach the Collector.

```csharp
builder.Logging.AddFilter<ConsoleLoggerProvider>(_ => false);
builder.Logging.AddProvider(new MyLoggerProvider());
```

## Validation

`TelemetryOptionsValidator(isProduction)` checks the collector (absolute URL, no local address in production, a known protocol, positive timeout), the batch settings, `SamplingRatio` in 0..1 and the metric intervals.

## Troubleshooting

- **Nothing arrives:** read the startup line; check the protocol matches the port (gRPC 4317, HTTP 4318). Turn on `ExportToConsole` to see the signals without a collector.
- **Spans from my code are missing:** the source is not registered (see above), or `SamplingRatio` dropped the trace.
- **Logs lose records under load:** `MaxQueueSize` is full; raise it or shorten `ScheduledDelaySeconds`.
