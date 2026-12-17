[Home](../../README.md) · [Documentation](../README.md) · [ASP.NET Core](./README.md)

# Health checks

Three endpoints for three audiences: a process supervisor, a load balancer, an operator.

```csharp
services.AddStandardHealthChecks(appSettings.AppInformation, appSettings.HealthChecks, appSettings.HttpDependencies);   // registers the checks
app.MapStandardHealthChecks(appSettings.AppInformation);                                                              // maps the endpoints
```

## Endpoints

| Endpoint | Caller | Says |
|---|---|---|
| `/health/live` | Anonymous | The **process is up**: the component name in slug case (`InvoiceApi` → `invoice-api`), the version and a timestamp. Runs only the liveness checks (none by default, see below) and never a dependency, so it is safe for frequent probes. Use it for container liveness. |
| `/health/ready` | Anonymous | Whether the service **can take traffic**: only the *critical* checks, as a status without details. For load balancers and orchestrators. |
| `/health/status` | Authenticated | **Every** dependency with status, description, duration and tags. It reveals dependency names, so it needs a caller. |

`Healthy` and `Degraded` answer `200`; `Unhealthy` answers `503`. A **non-critical** dependency is registered with a Degraded failure status, so its failure never makes the service Unhealthy; a **critical** one does.

Responses are cached for `HealthChecks:CacheSeconds`, so a burst of probes does not become a burst of calls to the dependencies.

```json
"HealthChecks": { "CacheSeconds": 5 }
```

| Key | Default | Meaning |
|---|---|---|
| `CacheSeconds` | 5 | How long readiness and status answers are cached. `0` turns the cache off. |

### Answers

`/health/live`: `{ "name": "invoice-api", "version": "1.4.2", "timestamp": "…" }`.

`/health/ready` and `/health/status`: `{ "status": "Healthy", "version": "1.4.2", "totalDuration": "…", "timestamp": "…", "dependencies": [ { "name": "postgres", "status": "Healthy", "description": null, "duration": "…", "tags": ["readiness", "type-database", "critical"] } ] }`. `dependencies` is left out of `/ready`.

## What is checked

| Check | Added by | Critical |
|---|---|---|
| Each HTTP dependency that has a `HealthCheck` section | `AddStandardHealthChecks` ([HTTP dependencies](./http-dependencies.md)) | Per its `Critical` flag |
| PostgreSQL (`SELECT 1`) | `services.AddPostgresHealthCheck(options)` ([Postgres](../entity-framework/postgres.md#health-check)) | Yes |

## Your own checks

Write a standard `IHealthCheck` and add it in the fourth argument of `AddStandardHealthChecks`. Two helpers set the tags and the failure status for you, so a check lands on the right endpoint and fails the right way:

```csharp
services.AddStandardHealthChecks(appSettings.AppInformation, appSettings.HealthChecks, appSettings.HttpDependencies, checks => checks
    .AddReadinessCheck<LedgerCheck>("ledger")                                                   // critical: /ready answers 503 when it fails
    .AddReadinessCheck<SearchIndexCheck>("search", critical: false, TimeSpan.FromSeconds(3))    // non-critical: the service is only Degraded
    .AddReadinessCheck<BlobStoreCheck>("blobs", critical: true, timeout: null, "type-storage")  // extra tags show in /status
    .AddLivenessCheck<WorkerLoopCheck>("worker-loop"));                                         // /live answers 503 when it fails
```

```csharp
public sealed class LedgerCheck(LedgerClient ledger) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        return await ledger.PingAsync(cancellationToken)
            ? HealthCheckResult.Healthy()
            : new HealthCheckResult(context.Registration.FailureStatus, "The ledger does not answer.");
    }
}
```

Answer `context.Registration.FailureStatus` on failure, not `Unhealthy`: that is what makes a non-critical check only degrade the service. The check is resolved from the services on every run, so it can take any service in its constructor.

| Helper | Runs on | Fails as |
|---|---|---|
| `AddReadinessCheck<T>(name)` | `/ready` and `/status` | Unhealthy (503) |
| `AddReadinessCheck<T>(name, critical: false)` | `/status` | Degraded (200) |
| `AddLivenessCheck<T>(name)` | `/live` | Unhealthy (503) |

**Liveness is for what a restart fixes**: a deadlock, a background loop that stopped. Never a dependency: when the database is down, every instance would fail liveness and be restarted at the same time, which does not bring the database back. Dependencies belong to readiness, which takes the instance out of the load balancer instead. Without a liveness check, `/health/live` answers 200 as long as the process runs.

Any other `AddCheck` of the framework works too; the endpoints only look at the tags below. A lambda returns its own status, so a non-critical one answers `Degraded` itself:

```csharp
checks.AddCheck(
    "disk",
    () => FreeDiskPercent() > 10 ? HealthCheckResult.Healthy() : HealthCheckResult.Degraded("Less than 10% of the disk is free."),
    tags: [HealthCheckProperties.Tags.Readiness, HealthCheckProperties.Tags.NonCritical]);
```

## Changing the endpoints

`MapStandardHealthChecks` returns the three endpoints, to add conventions to one of them, and maps on a route group to move them all:

```csharp
var health = app.MapStandardHealthChecks(appSettings.AppInformation);
health.Status.RequireAuthorization("operators");          // on top of the authentication it already needs
health.Readiness.RequireHost("*:8081");                   // only on the internal port

app.MapGroup("/internal").MapStandardHealthChecks(appSettings.AppInformation);   // /internal/health/live, …
```

## Extend or override

The rule of the whole foundation ([standard, extend, override](../extending.md)): the standard checks stay, yours run with them, and what you set on a standard one replaces its default.

| You | Effect | Example |
|---|---|---|
| Add a readiness or liveness check | **Extends** | `checks.AddReadinessCheck<LedgerCheck>("ledger")` |
| Add a convention to an endpoint | **Extends** what it already requires | `health.Status.RequireAuthorization("operators")` |
| Map on a route group | **Extends**: the group's prefix and conventions apply | `app.MapGroup("/internal").MapStandardHealthChecks(…)` |
| Make the Postgres check non-critical, or give it more time | **Overrides** its defaults | `AddPostgresHealthCheck(postgres, critical: false, timeout: TimeSpan.FromSeconds(10))` |
| Change an HTTP dependency check | **Overrides** it through its `HealthCheck` settings (`Critical`, `TimeoutSeconds`, `ReadinessEndpoint`) | `"HealthCheck": { "Critical": true, "TimeoutSeconds": 10 }` |
| Replace a standard check with yours | Leave the standard one out (do not call `AddPostgresHealthCheck`, or remove the dependency's `HealthCheck` section), then add yours | `checks.AddReadinessCheck<MyPostgresCheck>("postgres")` |
| Add a check with a name already used | **Fails** when the health checks are first resolved: two checks cannot share a name | |

Fixed: the three paths and what each runs. `live` runs the liveness checks, `ready` the critical readiness checks, `status` every readiness check for an authenticated caller.

## Tags

`HealthCheckProperties.Tags`:

| Tag | Effect |
|---|---|
| `liveness` | Run by `/health/live`, and only there. |
| `readiness` | Included in `/health/status` (and in `/health/ready` when also critical). |
| `critical` | A failure makes the service Unhealthy. |
| `non-critical` | A failure only degrades the service. |
| `type-database`, `type-httpservice` | Describe the kind of dependency. |

## Probing a dependency

A dependency's check calls its `ReadinessEndpoint` (default `/health/ready`, the same convention) with an `AUR-HealthCheck-Client` header carrying this service's component name in slug case, and expects a success status. Any other status, a timeout (`TimeoutSeconds`, default 5) or a connection failure gives the check's failure status.

## In a container

```yaml
healthcheck:
  test: ["CMD", "curl", "-f", "http://localhost:8080/health/live"]
```

Use `/health/ready` for the load balancer, so a pod whose database is down stops receiving traffic without being killed.
