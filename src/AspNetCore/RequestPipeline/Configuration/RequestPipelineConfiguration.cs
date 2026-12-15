using System;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.RateLimiting;
using System.Threading.Tasks;
using Aurore.Foundation.AspNetCore.Authentication.Extensions;
using Aurore.Foundation.AspNetCore.RequestPipeline.Filters;
using Aurore.Foundation.AspNetCore.RequestPipeline.Handlers;
using Aurore.Foundation.AspNetCore.RequestPipeline.Middlewares;
using Aurore.Foundation.Core.RequestPipeline.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Aurore.Foundation.AspNetCore.RequestPipeline.Configuration;

/// <summary>
/// The request pipeline in three steps; authentication stays in the application, in the middle:
///
///   builder.AddStandardRequestPipeline(options);       registers everything
///
///   app.UseStandardRequestPipeline(options);           1. forwarded headers   real client IP and scheme from the reverse proxy
///                                                    2. request context     correlation id and log scope (before the handler, so errors carry them)
///                                                    3. exception handler   unhandled exception to a 500 problem; status code pages give empty 401/403/404/405 a problem body
///                                                    4. security headers
///                                                    5. response compression
///                                                    6. CORS
///   app.UseAuthentication().UseAuthorization();      (application)
///   app.UseStandardEndpointPolicies();                 7. request user (user id into context, logs, spans), 8. rate limiter (needs the user), 9. request timeouts, 10. output cache
/// </summary>
public static class RequestPipelineConfiguration
{
    /// <summary>
    /// Registers everything the request pipeline needs: limits, forwarded headers, request context, compression, error
    /// handling, timeouts, rate limiting, output cache and idempotency.
    /// </summary>
    /// <param name="builder">The host builder.</param>
    /// <param name="options">The settings of every part of the pipeline.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static IHostApplicationBuilder AddStandardRequestPipeline(
        this IHostApplicationBuilder builder,
        RequestPipelineOptions options)
    {
        builder.AddStandardCorsPolicies(options.CorsPolicies);

        builder.Services
            .ConfigureStandardKestrelLimits(options.KestrelLimits)
            .ConfigureStandardForwardedHeaders(options.ForwardedHeaders)
            .AddStandardRequestContext(options.Privacy)
            .AddStandardResponseCompression(options.ResponseCompression)
            .AddStandardExceptionHandler()
            .AddStandardRequestTimeouts(options.Timeouts)
            .AddStandardRateLimiting(options.RateLimiting)
            .AddStandardOutputCache(options.OutputCache)
            .AddStandardIdempotency(options.Idempotency);

        return builder;
    }

    /// <summary>
    /// Everything that must run before authentication.
    /// </summary>
    /// <param name="builder">The application builder.</param>
    /// <param name="options">The settings of every part of the pipeline.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static IApplicationBuilder UseStandardRequestPipeline(
        this IApplicationBuilder builder,
        RequestPipelineOptions options)
    {
        return builder
            .UseForwardedHeaders()
            .UseStandardRequestContext()
            .UseExceptionHandler()
            .UseStatusCodePages()
            .UseStandardSecurityHeaders(options.SecurityHeaders)
            .UseStandardResponseCompression(options.ResponseCompression)
            .UseStandardCors(options.CorsPolicies);
    }

    /// <summary>
    /// Request user, rate limiting, timeouts and output cache. Must run after authentication: the rate limiter partitions by user.
    /// Endpoints opt in to named policies with .RequireRateLimiting("name"), .WithRequestTimeout("name") and .CacheOutput("name").
    /// </summary>
    public static IApplicationBuilder UseStandardEndpointPolicies(this IApplicationBuilder builder)
    {
        return builder
            .UseStandardRequestUser()
            .UseRateLimiter()
            .UseRequestTimeouts()
            .UseOutputCache();
    }

    /// <summary>
    /// Endpoints opt in with .WithIdempotency(); requests carrying an Idempotency-Key header replay the first successful result.
    /// With required: true a request without the header gets 400.
    /// </summary>
    /// <param name="builder">The endpoint or group.</param>
    /// <param name="required">True to answer 400 when the request has no Idempotency-Key header.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static TBuilder WithIdempotency<TBuilder>(this TBuilder builder, bool required = false)
        where TBuilder : IEndpointConventionBuilder
    {
        return builder
            .WithMetadata(new IdempotencyMetadata(required))
            .AddEndpointFilter<TBuilder, IdempotencyFilter>();
    }

    /// <summary>
    /// Trusts X-Forwarded-For, -Proto and -Host only from the configured proxies and networks, so the client address and scheme
    /// are the real ones behind a load balancer. Pair with <c>UseForwardedHeaders()</c>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="options">The proxies and networks to trust.</param>
    /// <returns>The same service collection, for chaining.</returns>
    public static IServiceCollection ConfigureStandardForwardedHeaders(
        this IServiceCollection services,
        ForwardedHeadersConfigurationOptions options)
    {
        var proxies = options.KnownProxies.Select(IPAddress.Parse).ToArray();
        var networks = options.KnownNetworks.Select(x => System.Net.IPNetwork.Parse(x)).ToArray();

        return services.Configure<ForwardedHeadersOptions>(o =>
        {
            o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;

            foreach (var proxy in proxies)
                o.KnownProxies.Add(proxy);

            foreach (var network in networks)
                o.KnownIPNetworks.Add(network);
        });
    }

    /// <summary>
    /// Sets Kestrel's connection, body, header and timeout limits from the settings.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="options">The limits.</param>
    /// <returns>The same service collection, for chaining.</returns>
    public static IServiceCollection ConfigureStandardKestrelLimits(
        this IServiceCollection services,
        KestrelLimitsOptions options)
    {
        return services.Configure<KestrelServerOptions>(o =>
        {
            o.Limits.MaxConcurrentConnections = options.MaxConcurrentConnections;
            o.Limits.MaxRequestHeaderCount = options.MaxRequestHeaderCount;
            o.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(options.RequestHeadersTimeoutSeconds);
            o.Limits.KeepAliveTimeout = TimeSpan.FromSeconds(options.KeepAliveTimeoutSeconds);
            o.Limits.MaxRequestBodySize = options.MaxRequestBodySizeBytes;
        });
    }

    /// <summary>
    /// Timeouts only cancel HttpContext.RequestAborted: endpoints must pass that token to EF Core, HttpClient, etc.
    /// (declare a CancellationToken handler parameter; analyzer CA2016 enforces forwarding it).
    /// Timeouts are not enforced while a debugger is attached.
    /// </summary>
    public static IServiceCollection AddStandardRequestTimeouts(
        this IServiceCollection services,
        RequestTimeoutsConfigurationOptions options)
    {
        return services.AddRequestTimeouts(o =>
        {
            o.DefaultPolicy = new RequestTimeoutPolicy { Timeout = TimeSpan.FromSeconds(options.DefaultSeconds) };

            foreach (var (name, seconds) in options.Policies)
                o.AddPolicy(name, TimeSpan.FromSeconds(seconds));
        });
    }

    /// <summary>
    /// Registers named policies only; there is no global limiter. Endpoints (or whole groups) opt in with .RequireRateLimiting("&lt;name&gt;").
    /// Each caller gets its own window: the authenticated user id, or the client IP for anonymous requests.
    /// Limits are per instance: with N instances the effective limit is N times higher.
    /// </summary>
    public static IServiceCollection AddStandardRateLimiting(
        this IServiceCollection services,
        RateLimitingConfigurationOptions options)
    {
        return services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.OnRejected = WriteRateLimitedResponseAsync;

            foreach (var (name, policy) in options.Policies)
            {
                o.AddPolicy(name, context => RateLimitPartition.GetFixedWindowLimiter(
                    GetRateLimitPartitionKey(context),
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = policy.PermitLimit,
                        Window = TimeSpan.FromSeconds(policy.WindowSeconds),
                        QueueLimit = 0,
                    }));
            }
        });
    }

    /// <summary>
    /// Registers named policies only; endpoints opt in with .CacheOutput("&lt;name&gt;"). The cache is shared by all callers
    /// unless the policy varies by a header such as Authorization.
    /// </summary>
    public static IServiceCollection AddStandardOutputCache(
        this IServiceCollection services,
        OutputCacheConfigurationOptions options)
    {
        return services.AddOutputCache(o =>
        {
            foreach (var (name, policy) in options.Policies)
            {
                o.AddPolicy(name, builder =>
                {
                    builder
                        .Cache()
                        .Expire(TimeSpan.FromSeconds(policy.ExpirationSeconds))
                        .SetVaryByQuery(policy.VaryByQuery);

                    if (policy.VaryByHeader.Length > 0)
                        builder.SetVaryByHeader(policy.VaryByHeader);
                });
            }
        });
    }

    /// <summary>
    /// HybridCache keeps results in memory. Register an IDistributedCache (services.AddStackExchangeRedisCache(...)) and HybridCache
    /// picks it up as its second level; nothing else changes.
    /// </summary>
    public static IServiceCollection AddStandardIdempotency(
        this IServiceCollection services,
        IdempotencyOptions options)
    {
        services.AddHybridCache();

        return services.AddSingleton(options);
    }

    /// <summary>
    /// Unexpected exceptions become a 500 problem response without internal details, and are logged once. Pair with
    /// <c>UseExceptionHandler()</c>. Another <c>AddExceptionHandler&lt;T&gt;()</c> registered before this one runs first.
    /// The trace id is left out of problem bodies; a CustomizeProblemDetails of the application runs after that, whether it was
    /// assigned or added.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection, for chaining.</returns>
    public static IServiceCollection AddStandardExceptionHandler(this IServiceCollection services)
    {
        // After every Configure of the application: an assigned CustomizeProblemDetails no longer drops the standard one.
        services.PostConfigure<ProblemDetailsOptions>(options =>
        {
            var application = options.CustomizeProblemDetails;

            options.CustomizeProblemDetails = context =>
            {
                context.ProblemDetails.Extensions.Remove("traceId");
                application?.Invoke(context);
            };
        });

        return services
            .AddExceptionHandler<UnexpectedExceptionHandler>()
            .AddProblemDetails();
    }

    /// <summary>
    /// Adds the security headers to every response, and HSTS in production. The Content-Security-Policy is left out outside
    /// production, so local tools such as the API reference page keep working.
    /// </summary>
    /// <param name="builder">The application builder.</param>
    /// <param name="options">The headers and their values.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static IApplicationBuilder UseStandardSecurityHeaders(
        this IApplicationBuilder builder,
        SecurityHeadersOptions options)
    {
        var isProduction = builder.ApplicationServices.GetRequiredService<IHostEnvironment>().IsProduction();

        if (isProduction)
            builder.UseHsts();

        var effectiveOptions = isProduction ? options : options with { ContentSecurityPolicy = null };

        return builder.UseMiddleware<SecurityHeadersMiddleware>(effectiveOptions);
    }

    private static async ValueTask WriteRateLimitedResponseAsync(
        OnRejectedContext context,
        CancellationToken cancellationToken)
    {
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
            context.HttpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);

        await TypedResults
            .Problem(statusCode: StatusCodes.Status429TooManyRequests, title: "Too Many Requests", detail: "Too many requests. Retry later.")
            .ExecuteAsync(context.HttpContext);
    }

    private static string GetRateLimitPartitionKey(HttpContext context)
    {
        return context.User.GetUserId()
            ?? context.Connection.RemoteIpAddress?.ToString()
            ?? "anonymous";
    }
}
