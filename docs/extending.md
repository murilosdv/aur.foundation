[Home](../README.md) · [Documentation](./README.md)

# Standard, extend, override

Every `AddStandard…` call gives a service the same baseline. Nothing in it is final, and you never have to give it up to change one thing. Three layers, in this order:

1. **Standard**: what the call registers. Every service gets it.
2. **Extend**: what you add next to it. The standard stays; yours runs with it.
3. **Override**: when what you set matches something standard (the same key, the same name, the same value), yours wins. Everything you do not touch keeps its standard value.

```csharp
// Standard: one line
builder.AddStandardTelemetry(appSettings.AppInformation, appSettings.Telemetry);

// Extend and override: the same line, with a callback
builder.AddStandardTelemetry(appSettings.AppInformation, appSettings.Telemetry, otel => otel
    .WithTracing(t => t.AddSource("Acme.Billing"))                              // extend: one more source
    .ConfigureResource(r => r.AddAttributes([new("service.version", "2.0")]))   // override: the same key as a standard attribute
    .WithTracing(t => t.SetSampler(new AlwaysOnSampler())));                    // override: a provider has one sampler
```

A few things are **fixed**: removing them would break what the platform promises (personal data encrypted before export, health probes never traced, soft-deleted rows hidden). They are listed below so nothing is a surprise.

Two things that both claim **the same name** fail at startup instead of one silently winning, where the framework does so: two health checks, two rate limiting policies. Pick another name, or leave the standard one out.

## Package by package

Each row links to the guide with the examples.

### Telemetry

| | What |
|---|---|
| **Extend** | Sources and meters, instrumentation, processors (spans and logs), exporters, views, resource attributes, resource detectors, a filter or enrichment on the ASP.NET Core and HTTP client instrumentation, log filters and providers. |
| **Override** | The sampler (`SetSampler`). A resource attribute with a standard key. A standard metric, with a view (`Drop`, other buckets). The console logger's format, or the console logger itself (filter it out, add yours). |
| **Fixed** | The OTLP exporter, the privacy processor before every exporter, `/health/` and `ExcludedIncomingPaths`/`ExcludedOutgoingPaths` never traced (your filter is applied on top of them). |

[Telemetry: extending](./telemetry/README.md#extending)

### Health checks

| | What |
|---|---|
| **Extend** | Your readiness checks (critical or not) and liveness checks; conventions on any of the three endpoints (another authorization policy, a host); mapping them under a route group. |
| **Override** | The Postgres check: `critical` and `timeout`. An HTTP dependency check: its `HealthCheck` settings, or leave the section out and add your own. |
| **Fails** | Two checks with the same name. |
| **Fixed** | The three paths and what each runs (`live`: liveness checks; `ready`: critical readiness; `status`: all readiness, authenticated). |

[Health checks: your own checks](./aspnetcore/health-checks.md#your-own-checks)

### Request pipeline

| | What |
|---|---|
| **Extend** | Rate limiting, timeout and output cache policies in code, next to those of the settings. Your middleware before, after, or between any two steps. Exception handlers before the standard one. `CustomizeProblemDetails` (yours runs after the standard one, assigned or added). |
| **Override** | A timeout, output cache or CORS policy in code with the name of one from the settings replaces it. The 429 answer (`RateLimiterOptions.OnRejected`). Any step: write the pipeline out and put yours in its place. |
| **Fails** | A rate limiting policy in code with the name of one from the settings. |

[Request pipeline: extending](./aspnetcore/request-pipeline.md#extending)

### Authentication

| | What |
|---|---|
| **Extend** | More schemes next to JWT bearer and API keys; your JWT events (`OnTokenValidated` runs after the role mapping). |
| **Override** | Any JWT bearer option (`Configure<JwtBearerOptions>`). Which scheme the default one forwards to (`PolicySchemeOptions.ForwardDefaultSelector`). |
| **Fixed** | The role mapping, unless events come from `EventsType`. |

[Authentication: extending](./aspnetcore/authentication.md#extending)

### HTTP dependencies

| | What |
|---|---|
| **Extend** | Your own handlers (`AddHttpMessageHandler`): signing, tenant headers. |
| **Override** | Any value of the standard resilience (timeouts, retries, circuit breaker), per dependency. |
| **Fixed** | One resilience pipeline per client: tune it, do not stack another one on it (retries would multiply). |

[HTTP dependencies: changing the resilience](./aspnetcore/http-dependencies.md#changing-the-resilience)

### Entity Framework Core and Postgres

| | What |
|---|---|
| **Extend** | Interceptors, logging and any `DbContextOptionsBuilder` option (`configure`); Npgsql options, enums and plugins (`npgsql`). |
| **Override** | Query tracking (`configure: b => b.UseQueryTrackingBehavior(…)`), any Npgsql default such as the command timeout. |
| **Fixed** | The soft delete and timestamp interceptors, the snake case migrations history table. |

[PostgreSQL: registering the context](./entity-framework/postgres.md#registering-the-context)

### Features, OpenAPI, Scalar, serialization

Already built from small pieces you chain yourself, so extending and overriding is the framework's own: `AddFeaturesFrom(configure)` for your decorators ([features](./core/features.md)), methods on `OpenApiOptions` and `ScalarOptions` where the last call wins ([OpenAPI](./openapi/README.md), [Scalar](./openapi/scalar.md)), `Configure<JsonOptions>` after `ConfigureStandardSerializers` ([serialization](./core/serialization.md)).
