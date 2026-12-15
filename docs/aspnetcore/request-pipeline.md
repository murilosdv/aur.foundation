[Home](../../README.md) · [Documentation](../README.md) · [ASP.NET Core](./README.md)

# Request pipeline

Everything a request passes through before it reaches an endpoint, registered in three steps. **Authentication stays in the application, in the middle**, because the rate limiter must know the user.

```csharp
builder.AddStandardRequestPipeline(appSettings.RequestPipeline);   // registers everything

app.UseStandardRequestPipeline(appSettings.RequestPipeline);       // 1 forwarded headers, 2 request context, 3 exception handler,
                                                                   // 4 security headers, 5 compression, 6 CORS
app.UseAuthentication().UseAuthorization();                        // the application
app.UseStandardEndpointPolicies();                                 // 7 request user, 8 rate limiter, 9 timeouts, 10 output cache
```

Every option is documented in [request pipeline settings](./request-pipeline-settings.md). This page explains what each step does.

## 1. Forwarded headers

Behind a reverse proxy or load balancer the connection comes from the proxy, not from the client. `X-Forwarded-For`, `X-Forwarded-Proto` and `X-Forwarded-Host` carry the truth, but **only a trusted proxy may be believed**. List yours in `ForwardedHeaders:KnownProxies` (addresses) or `KnownNetworks` (CIDR, for example the Docker network `172.18.0.0/16`). Empty trusts only loopback, which is right for local development and wrong for production: the client address and scheme would be those of the proxy.

## 2. Request context

`RequestContext` is filled **once per request and cannot be overwritten**. Inject it anywhere. It carries:

| Value | Source |
|---|---|
| Correlation id | The `Correlation-Id` header, else `X-Request-ID`, else the trace id. A value must be 12 to 64 letters, digits, `.`, `_` or `-`; anything else is ignored. |
| Trace id, span id | The current activity. |
| Idempotency key | The `Idempotency-Key` header: 12 to 128 characters of the same set. **An invalid key is refused with 400**, not ignored. |
| Client address, user agent, host | The request (after forwarded headers). |
| User id | After authentication, by the request user step. |

The middleware also:

- **echoes the correlation id** on the response (`Correlation-Id`);
- **tags the span** (`aur.correlation.id`);
- **opens a log scope** with the correlation id and request fields, so every log line of the request carries them;
- passes the correlation id on to upstream calls made through [HTTP dependencies](./http-dependencies.md).

With [privacy](../core/privacy.md) on, personal values (client address, user agent, user id) are encrypted in the log scope and span; the context itself keeps the real ones.

This step runs **before** the exception handler, so even a failure carries the correlation id.

## 3. Errors

An unhandled exception becomes a `500` problem **without its message**, with the correlation id. Expected outcomes are returned as results, not thrown ([results and errors](../core/results-and-errors.md)).

| Situation | Answer | Logged as |
|---|---|---|
| Any unexpected exception | `500` problem, generic text | Error |
| A malformed request (bad JSON, bad parameter) | The status the framework chose (usually 400) | Warning |
| The caller disconnected before the response | `499` (the nginx convention) | Debug |
| An empty `401`, `403`, `404` or `405` | A problem body is added | |

The response never contains exception details.

## 4. Security headers

On every response: `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer`. In **production only**: HSTS and the `Content-Security-Policy` from `SecurityHeaders:ContentSecurityPolicy` (default `default-src 'none'; frame-ancestors 'none'`). Outside production they are left off so the API documentation UI can load.

## 5. Response compression

On by default, including over HTTPS (fine for bearer-token APIs; BREACH and CRIME mostly matter for cookie auth mixed with attacker-controlled input). Turn it off when a reverse proxy already compresses.

## 6. CORS

Optional. **Without policies nothing is registered** and browsers are limited to same-origin calls. Add policies only when a browser app calls the service directly from another origin. A policy named `default` (any casing) becomes the default policy; the others are named policies.

Startup refuses: an origin that is not `scheme://host[:port]` (no path, no trailing slash); `*` together with credentials; `*` in production; a local origin in production; two `default` policies.

## 7. Request user

After authentication: puts the user id into the request context, the log scope and the current span (encrypted when privacy is on; the span tag is protected again on export).

## 8. Rate limiting

**Named policies only; there is no global limiter.** An endpoint or a whole group opts in:

```csharp
group.RequireRateLimiting("standard");
```

Each caller gets its own **fixed window**: partitioned by the authenticated user id, or the client IP for anonymous requests. Over the limit the answer is `429 Too Many Requests` with a problem body. **Limits are per instance:** with N instances the effective limit is N times higher.

## 9. Timeouts

`Timeouts:DefaultSeconds` applies to every endpoint unless it names a policy or opts out:

```csharp
endpoint.WithRequestTimeout("long-running");
endpoint.DisableRequestTimeout();
```

A timeout only **cancels `HttpContext.RequestAborted`**. Your endpoint must pass that token on (declare a `CancellationToken` handler parameter and give it to EF Core, `HttpClient`, …) or the work continues. Timeouts are not enforced while a debugger is attached.

## 10. Output cache

**Nothing is cached unless an endpoint opts in** with a named policy:

```csharp
endpoint.CacheOutput("short");
```

The cache is **shared by all callers** unless the policy varies by a header: add `Authorization` to `VaryByHeader` when the response depends on who is asking.

## Kestrel limits

`KestrelLimits` sets the web server's limits (connections, header count, header timeout, keep-alive, body size). The defaults are Kestrel's own, listed so they are visible and easy to change.

## Idempotency

`.WithIdempotency()` on an endpoint makes it safe to retry. See [idempotency](./idempotency.md).

## Extending

The three calls above are the whole pipeline in one line each. Nothing in them is closed: add policies in code, put your own middleware anywhere, or replace a step.

### Policies in code

The settings cover fixed windows, timeouts and cache durations. Policies that need code (another limiter algorithm, a partition of your own, a cache policy with conditions) are added with the framework's own methods, which **add** to what the settings registered:

```csharp
builder.AddStandardRequestPipeline(appSettings.RequestPipeline);

builder.Services.AddRateLimiter(o => o
    .AddPolicy("per-tenant", context => RateLimitPartition.GetTokenBucketLimiter(
        context.Request.Headers["X-Tenant"].ToString(),
        _ => new TokenBucketRateLimiterOptions { TokenLimit = 100, TokensPerPeriod = 20, ReplenishmentPeriod = TimeSpan.FromSeconds(1) })));

builder.Services.AddRequestTimeouts(o => o.AddPolicy("report", TimeSpan.FromMinutes(5)));

builder.Services.AddOutputCache(o => o.AddPolicy("catalog", policy => policy
    .Expire(TimeSpan.FromMinutes(10))
    .Tag("catalog")));                                  // evicted with IOutputCacheStore.EvictByTagAsync("catalog")
```

Endpoints use them by name, as the policies from the settings: `.RequireRateLimiting("per-tenant")`, `.WithRequestTimeout("report")`, `.CacheOutput("catalog")`.

**A policy in code with the name of one from the settings** replaces it for timeouts, output cache and CORS (the code runs after the settings). For rate limiting the framework refuses two policies with one name and startup fails: change the one in the settings, or give yours another name.

```csharp
// "RequestPipeline": { "Timeouts": { "Policies": { "report": 30 } } }
builder.Services.AddRequestTimeouts(o => o.AddPolicy("report", TimeSpan.FromSeconds(90)));   // "report" is now 90 seconds
```

### Your own middleware

Before or after the whole pipeline needs nothing special: call `app.Use…` before `UseStandardRequestPipeline`, or between it and authentication. To put a middleware **between two steps**, write the steps out yourself. Every step is public, and this is exactly what the two calls do:

```csharp
var pipeline = appSettings.RequestPipeline;

// builder.AddStandardRequestPipeline(pipeline) is:
builder.AddStandardCorsPolicies(pipeline.CorsPolicies);
builder.Services
    .ConfigureStandardKestrelLimits(pipeline.KestrelLimits)
    .ConfigureStandardForwardedHeaders(pipeline.ForwardedHeaders)
    .AddStandardRequestContext(pipeline.Privacy)
    .AddStandardResponseCompression(pipeline.ResponseCompression)
    .AddStandardExceptionHandler()
    .AddStandardRequestTimeouts(pipeline.Timeouts)
    .AddStandardRateLimiting(pipeline.RateLimiting)
    .AddStandardOutputCache(pipeline.OutputCache)
    .AddStandardIdempotency(pipeline.Idempotency);

// app.UseStandardRequestPipeline(pipeline) is:
app.UseForwardedHeaders()
    .UseStandardRequestContext()
    .UseExceptionHandler()
    .UseStatusCodePages()
    .UseMiddleware<TenantMiddleware>()          // yours: after the error handling, before the headers and CORS
    .UseStandardSecurityHeaders(pipeline.SecurityHeaders)
    .UseStandardResponseCompression(pipeline.ResponseCompression)
    .UseStandardCors(pipeline.CorsPolicies);

app.UseAuthentication().UseAuthorization();

// app.UseStandardEndpointPolicies() is:
app.UseStandardRequestUser()
    .UseRateLimiter()
    .UseRequestTimeouts()
    .UseOutputCache();
```

Leave out a step only when you know why: without `UseStandardRequestContext` logs lose the correlation id, and without the exception handler an error leaks its stack trace. Keep request context before the exception handler, and the request user after authentication.

### Replacing a step

| To change | Do |
|---|---|
| How an exception becomes a response | Register your `IExceptionHandler` **before** `AddStandardRequestPipeline`: handlers run in registration order, and one that returns `true` ends the chain. Return `false` to fall back to the standard one. |
| The 429 answer | `builder.Services.Configure<RateLimiterOptions>(o => o.OnRejected = …)` after `AddStandardRequestPipeline`. |
| The problem body of every error | `builder.Services.Configure<ProblemDetailsOptions>(o => o.CustomizeProblemDetails = context => …)`. Yours runs after the standard one (which removes `traceId`), whether you assign it or add it, so it can add fields or put `traceId` back. |
| Compression, CORS or anything else entirely | Write the steps out (above) and put the framework's call where the standard one was. |

### Extend or override

The rule of the whole foundation ([standard, extend, override](../extending.md)): the standard pipeline stays, what you add runs with it, and what matches something standard replaces it.

| You | Effect | Example |
|---|---|---|
| Add a rate limiting, timeout or output cache policy with a new name | **Extends** | `AddRequestTimeouts(o => o.AddPolicy("report", …))` |
| Add a timeout, output cache or CORS policy with a name from the settings | **Overrides** that policy | `AddRequestTimeouts(o => o.AddPolicy("long-running", …))` |
| Add a rate limiting policy with a name from the settings | **Fails** at startup | |
| Add middleware before, after or between steps | **Extends** | `app.UseMiddleware<TenantMiddleware>()` |
| Register an exception handler before the pipeline | **Extends**: yours runs first, the standard one handles what you leave | `services.AddExceptionHandler<PaymentDeclinedHandler>()` |
| Customize problem details | **Extends**: the standard customization runs first, then yours | `o.CustomizeProblemDetails = context => …` |
| Set `OnRejected` of the rate limiter | **Overrides** the 429 answer | `Configure<RateLimiterOptions>(o => o.OnRejected = …)` |
| Write the steps out and leave one out or swap it | **Overrides** that step | see [your own middleware](#your-own-middleware) |
