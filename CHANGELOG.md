[Home](./README.md)

# Changelog

All notable changes to this project will be documented in this file.

Read [the instructions file](./docs/instructions/changelog.md) to learn what and how to write here.

## [OpenApi.Scalar-1.0.0-preview.7] - 2026-12-17

### Changed

- `Scalar.AspNetCore.Microsoft` updated from 3.5.0 to 3.5.2.

---

## [AspNetCore-1.0.0-preview.9] - 2026-12-17

### Added

- `/health/ready` and `/health/status` answer with the service `version`, as `/health/live` already did.

---

## [EntityFrameworkCore.Postgres-1.0.0-preview.6] - 2026-12-15

### Added

- `AddStandardDbContext` takes an optional `npgsql` callback that configures the Npgsql provider: retries on failure, command timeout, the migrations assembly, enum mappings and plugins such as NodaTime.
- `AddPostgresHealthCheck` takes optional `critical` and `timeout`: a database the service can work without only degrades it when it fails.

### Fixed

- A database that answered `SELECT 1` with something else than 1 was reported Unhealthy whatever the failure status of the check; it now uses the check's failure status, as a connection failure already did.

---

## [AspNetCore-1.0.0-preview.8] - 2026-12-15

### Added

- `AddStandardHealthChecks` takes an optional callback with the health checks builder, and two helpers that set the tags and failure status for you: `AddReadinessCheck<T>(name, critical)` and `AddLivenessCheck<T>(name)`.
- `AddStandardAuthConfiguration` takes an optional callback with the `AuthenticationBuilder`, to add another scheme next to JWT bearer and the API keys.
- `AddStandardHttpDependency` takes an optional callback to change the standard resilience (timeouts, retries, circuit breaker) of one dependency.
- Every step of the request pipeline is public (`AddStandardRateLimiting`, `UseStandardSecurityHeaders`, …), to write the pipeline out and put your own middleware between two steps.
- The guides show how to extend each of these, and a new page, [Standard, extend, override](./docs/extending.md), says package by package what can be added, replaced or stays fixed.

### Changed

- `/health/live` runs the checks tagged `liveness` and answers 503 when one fails. Without any, it answers as before.
- `MapStandardHealthChecks` works on any `IEndpointRouteBuilder`, so a route group can move the endpoints under a prefix, and returns the three endpoints (`HealthCheckEndpoints`) instead of the application, to add conventions to one of them.
- The JWT role mapping wraps the `OnTokenValidated` event the application sets, instead of being replaced by it: roles are mapped before the application's handler runs.
- A `CustomizeProblemDetails` the application assigns no longer replaces the standard one: the `traceId` extension is still removed, then the application's delegate runs.

---

## [Telemetry-1.0.0-preview.7] - 2026-12-15

### Added

- `AddStandardTelemetry` takes an optional callback with a `TelemetryBuilder`, to add to the standard setup signal by signal: the resource (`ConfigureResource`), tracing sources, instrumentation, sampler and processors (`WithTracing`), more trace exporters (`WithTraceExporters`), metrics (`WithMetrics`) and logs (`WithLogging`). Each runs at a fixed point: a sampler set there replaces the standard one, processors run before the exporters, and added trace exporters only see data the privacy processor already protected.
- The guide shows how to add sources, instrumentation, samplers, processors, exporters, views and resource attributes, and how to reconfigure the console logger.

### Changed

- A `Filter` the application sets on the ASP.NET Core or HTTP client trace instrumentation no longer replaces the standard one: `/health/` and the excluded paths are still never traced, and the application's filter decides for the rest.

---

## [AspNetCore-1.0.0-preview.7] - 2026-12-14

### Changed

- `Microsoft.AspNetCore.Authentication.JwtBearer` updated from 11.0.0 to 11.0.1, `Microsoft.Extensions.Caching.Hybrid` and `Microsoft.Extensions.Http.Resilience` from 11.0.1 to 11.1.0.

### Security

- `Microsoft.Bcl.Cryptography` is referenced directly at 11.0.1. JWT validation brought in 10.0.2, which has a known high severity vulnerability ([GHSA-jhxf-6qff-p2jg](https://github.com/advisories/GHSA-jhxf-6qff-p2jg)).

---

## [Telemetry-1.0.0-preview.6] - 2026-12-14

### Changed

- `OpenTelemetry.Exporter.Console`, `OpenTelemetry.Exporter.OpenTelemetryProtocol` and `OpenTelemetry.Extensions.Hosting` updated from the 1.22.0-rc.1 release candidate to the 1.22.0 release.

---

## [OpenApi-1.0.0-preview.5] - 2026-12-14

### Changed

- `Microsoft.AspNetCore.OpenApi` updated from 11.0.0 to 11.0.1.

---

## [OpenApi.Scalar-1.0.0-preview.6] - 2026-12-14

### Changed

- `Scalar.AspNetCore.Microsoft` updated from 3.4.3 to 3.5.0.

---

## [EntityFrameworkCore-1.0.0-preview.5] - 2026-12-14

### Changed

- `Microsoft.EntityFrameworkCore.Relational` updated from 11.0.0 to 11.0.1.

---

## [EntityFrameworkCore.Postgres-1.0.0-preview.5] - 2026-12-14

### Changed

- `Microsoft.EntityFrameworkCore`, `Microsoft.EntityFrameworkCore.Relational` and `Microsoft.Extensions.Diagnostics.HealthChecks` updated from 11.0.0 to 11.0.1.

---

## [AspNetCore-1.0.0-preview.6] - 2026-12-09

### Fixed

- Idempotency: when two requests with the same `Idempotency-Key` arrived together and the first one failed, the second answered an empty 200 without running the endpoint. It now runs the endpoint itself.

---

## [OpenApi.Scalar-1.0.0-preview.5] - 2026-12-06

### Added

- `WithStandardHttpClients()` shows code samples only for curl (the default), C# and JavaScript.
- `WithStandardAuthentication` adds an identity provider on plain HTTP (a development or QA one) to Scalar's trusted local origins, so signing in from the page works without HTTPS. An HTTPS provider is left as it was.

### Changed

- `Scalar.AspNetCore.Microsoft` updated from 3.2.0 to 3.4.3.

---

## [Telemetry-1.0.0-preview.5] - 2026-12-06

### Changed

- `OpenTelemetry.Exporter.Console`, `OpenTelemetry.Exporter.OpenTelemetryProtocol` and `OpenTelemetry.Extensions.Hosting` updated from 1.21.0 to 1.22.0-rc.1, a release candidate. Its breaking changes are in `Baggage`, which the package does not use: changes made in an awaited method no longer reach the caller's baggage.

---

## [OpenApi-1.0.0-preview.4] - 2026-11-30

### Removed

- `Aurore.Foundation.OpenApi.Swagger` is discontinued: 1.0.0-preview.3 is its last version. Use `Aurore.Foundation.OpenApi.Scalar` for the documentation UI; the OpenAPI documents are the same.

---

## [AspNetCore-1.0.0-preview.5] - 2026-11-24

### Added

- `AddStandardBearerToken(token)` sends a static token to an HTTP dependency as `Authorization: Bearer <token>`. The token can come with or without the `Bearer ` prefix, in any case, and the header always carries it exactly once. A missing, empty or prefix-only token fails at registration, naming the dependency.

---

## [OpenApi.Scalar-1.0.0-preview.4] - 2026-11-23

### Changed

- `Scalar.AspNetCore.Microsoft` updated from 3.1.1 to 3.2.0.

---

## [AspNetCore-1.0.0-preview.4] - 2026-11-22

### Changed

- Internal: the project file is organized in a fixed order (properties, framework reference, internals visible to, packages, project references, files, usings). No change in behavior or public API.

---

## [Core-1.0.0-preview.4] - 2026-11-22

### Changed

- Internal: the project file is organized in a fixed order (properties, framework reference, internals visible to, packages, project references, files, usings). No change in behavior or public API.

---

## [Telemetry-1.0.0-preview.4] - 2026-11-22

### Changed

- Internal: the project file is organized in a fixed order (properties, framework reference, internals visible to, packages, project references, files, usings). No change in behavior or public API.

---

## [EntityFrameworkCore-1.0.0-preview.4] - 2026-11-22

### Changed

- Internal: the project file is organized in a fixed order (properties, framework reference, internals visible to, packages, project references, files, usings). No change in behavior or public API.

---

## [EntityFrameworkCore.Postgres-1.0.0-preview.4] - 2026-11-22

### Changed

- Internal: the project file is organized in a fixed order (properties, framework reference, internals visible to, packages, project references, files, usings). No change in behavior or public API.

---

## [AspNetCore-1.0.0-preview.3] - 2026-11-22

### Added

- `RequireJwtBearerAuthentication()` and `RequireApiKeyAuthentication()` select one registered authentication scheme on an endpoint or a resource group, and compose with the role and scope helpers.

### Fixed

- A replayed idempotent response stops when the client has already gone away, instead of writing to a closed connection.
- Two endpoints with the same final name, set with `WithName` or the `Name` property, stop the application from starting. A `WithName` duplicate used to start fine and answer 500 on the first request, and a repeated `Name` property was rejected even when `WithName` made the names unique.
- Endpoints named by default or by the `Name` property now also carry the route name metadata, so link generation finds them.

### Changed

- Internal: a few loops written with LINQ, an unnecessary array and a null-forgiving operator removed, and the sort field is an interface. No change in behavior.
- The parameter of `UnexpectedExceptionHandler.TryHandleAsync` is named `httpContext`, as in `IExceptionHandler`.
- The default API version is no longer set explicitly: 1.0 is already the default. No change in behavior.
- Package metadata: a README of its own on nuget.org (with absolute links), a release notes link, the copyright line as in the license, and the symbol package pushed with it.
- NuGet versions of the dependencies moved to `Directory.Packages.props` (central package management); same versions, same package dependencies.

---

## [Core-1.0.0-preview.3] - 2026-11-22

### Changed

- Internal: a few loops written with LINQ, an unnecessary array and a null-forgiving operator removed, and the sort field is an interface. No change in behavior.
- The validator interfaces `IRequestValidator<T>` and `IFeatureValidator<T>` are contravariant (`in T`): a validator of a base type can be used where a validator of a derived type is expected. Registrations and resolution are not affected.
- Internal: the validator of the request pipeline settings has one method per section, instead of one long constructor. Same checks, same messages.
- Internal: the cancellation token is the last parameter of the feature pipeline entry, `Keyset` and the feature registration return their narrower types, and the dictionaries with a comparer use collection expressions. No change in behavior or public API.
- Package metadata: a README of its own on nuget.org (with absolute links), a release notes link, the copyright line as in the license, and the symbol package pushed with it.
- NuGet versions of the dependencies moved to `Directory.Packages.props` (central package management); same versions, same package dependencies.

---

## [OpenApi-1.0.0-preview.3] - 2026-11-22

### Changed

- Internal: a few loops written with LINQ, an unnecessary array and a null-forgiving operator removed, and the sort field is an interface. No change in behavior.
- Package metadata: a README of its own on nuget.org (with absolute links), a release notes link, the copyright line as in the license, and the symbol package pushed with it.
- NuGet versions of the dependencies moved to `Directory.Packages.props` (central package management); same versions, same package dependencies.

---

## [OpenApi.Scalar-1.0.0-preview.3] - 2026-11-22

### Changed

- Internal: a few loops written with LINQ, an unnecessary array and a null-forgiving operator removed, and the sort field is an interface. No change in behavior.
- Package metadata: a README of its own on nuget.org (with absolute links), a release notes link, the copyright line as in the license, and the symbol package pushed with it.
- NuGet versions of the dependencies moved to `Directory.Packages.props` (central package management); same versions, same package dependencies.

---

## [OpenApi.Swagger-1.0.0-preview.3] - 2026-11-22

### Changed

- Package metadata: a README of its own on nuget.org (with absolute links), a release notes link, the copyright line as in the license, and the symbol package pushed with it.
- NuGet versions of the dependencies moved to `Directory.Packages.props` (central package management); same versions, same package dependencies.

---

## [Telemetry-1.0.0-preview.3] - 2026-11-22

### Changed

- Internal: the startup line is written by a source-generated logger message, so its arguments are not evaluated when the level is off. No change in behavior.
- Package metadata: a README of its own on nuget.org (with absolute links), a release notes link, the copyright line as in the license, and the symbol package pushed with it.
- NuGet versions of the dependencies moved to `Directory.Packages.props` (central package management); same versions, same package dependencies.

---

## [EntityFrameworkCore-1.0.0-preview.3] - 2026-11-22

### Changed

- Internal: a few loops written with LINQ, an unnecessary array and a null-forgiving operator removed, and the sort field is an interface. No change in behavior.
- Internal: the unique violation answer shares one message array instead of creating one per field, and the map uses a collection expression. No change in behavior or public API.
- Package metadata: a README of its own on nuget.org (with absolute links), a release notes link, the copyright line as in the license, and the symbol package pushed with it.
- NuGet versions of the dependencies moved to `Directory.Packages.props` (central package management); same versions, same package dependencies.

---

## [EntityFrameworkCore.Postgres-1.0.0-preview.3] - 2026-11-22

### Changed

- Package metadata: a README of its own on nuget.org (with absolute links), a release notes link, the copyright line as in the license, and the symbol package pushed with it.
- NuGet versions of the dependencies moved to `Directory.Packages.props` (central package management); same versions, same package dependencies.

---

## [AspNetCore-1.0.0-preview.2] - 2026-11-18

### Fixed

- The route name, summary and description of a minimal endpoint now follow one order, the last one wins: the derived default, then the `Name`, `Summary` and `Description` properties, then `WithName`, `WithSummary` and `WithDescription` inside `Map`. Before, the property or the derived value always overwrote the calls made in `Map`.
- Two endpoints with the same name, set with `WithName` or the `Name` property, stop the application from starting. A `WithName` duplicate used to start fine and answer 500 on the first request.

### Changed

- Internal cleanup, no change in behavior or public API: conditions written as pattern matching, one-line blocks without braces and long signatures wrapped.

---

## [Core-1.0.0-preview.2] - 2026-11-18

### Changed

- Internal cleanup, no change in behavior or public API: conditions written as pattern matching, long signatures wrapped, the API key option validation written as a `switch` (same checks, same messages), and `SoftDeletableEntity` and `WithAttribute<T>` in files of their own, in the same namespaces.

---

## [OpenApi-1.0.0-preview.2] - 2026-11-18

### Changed

- Internal cleanup, no change in behavior or public API: conditions written as pattern matching and long signatures wrapped.

---

## [OpenApi.Scalar-1.0.0-preview.2] - 2026-11-18

### Changed

- Internal cleanup, no change in behavior or public API: long signatures wrapped.

---

## [OpenApi.Swagger-1.0.0-preview.2] - 2026-11-18

### Changed

- Internal cleanup, no change in behavior or public API: long signatures wrapped.

---

## [Telemetry-1.0.0-preview.2] - 2026-11-18

### Changed

- Internal cleanup, no change in behavior or public API: conditions written as pattern matching, long signatures wrapped and an empty block removed.

---

## [EntityFrameworkCore-1.0.0-preview.2] - 2026-11-18

### Changed

- Internal cleanup, no change in behavior or public API: conditions written as pattern matching and long signatures wrapped.

---

## [EntityFrameworkCore.Postgres-1.0.0-preview.2] - 2026-11-18

### Changed

- Internal cleanup, no change in behavior or public API: long signatures wrapped and `WithUniqueViolationAttribute` in a file of its own, in the same namespace.

---

## [Core-1.0.0-preview.1] - 2026-11-15

### Added

- Results and errors that map to HTTP, entities with timestamps and soft delete, features with opt-in decorators (telemetry, logging, validation), numbered and cursor pagination with a whitelist of sortable fields, and encryption of personal data in logs and traces. `FeatureOrder` names the places of the decorators, and applications can inherit it. `FieldLengths` and `Patterns` are shared constants for validators and columns. `PlatformNames` holds the names added to telemetry and requests and can change their prefix.

---

## [AspNetCore-1.0.0-preview.1] - 2026-11-15

### Added

- JWT bearer and API key authentication with provider-independent roles and scopes, the request pipeline (correlation id, idempotency, security headers, rate limiting), minimal endpoints with versions, health checks and HTTP dependencies with resilience and OAuth2 client credentials.

---

## [OpenApi-1.0.0-preview.1] - 2026-11-15

### Added

- OpenAPI documents without a UI: one per API version, document info, security schemes (bearer, API key, OpenID Connect, OAuth2) decided per endpoint, camel case query parameters and the documented correlation id and idempotency key headers.

---

## [OpenApi.Scalar-1.0.0-preview.1] - 2026-11-15

### Added

- The Scalar reference UI for those documents, with one entry per version and sign-in with PKCE.

---

## [OpenApi.Swagger-1.0.0-preview.1] - 2026-11-15

### Added

- Swagger UI for those documents, with one entry per version and sign-in with PKCE.

---

## [Telemetry-1.0.0-preview.1] - 2026-11-15

### Added

- OpenTelemetry logs, metrics and traces over OTLP.

---

## [EntityFrameworkCore-1.0.0-preview.1] - 2026-11-15

### Added

- Entity Framework Core support that knows no database: conventions (snake case, schema, soft delete filter), timestamp and soft delete interceptors, async paging and the errors and map of unique violations.

---

## [EntityFrameworkCore.Postgres-1.0.0-preview.1] - 2026-11-15

### Added

- The PostgreSQL provider: Npgsql registration, snake case history table, partial indexes, a decorator that answers unique violations with a conflict and a health check.

---
