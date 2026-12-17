using System;
using System.Collections.Generic;
using System.Linq;
using Aurore.Foundation.AspNetCore.HealthChecks.Models;
using Aurore.Foundation.Core.Application.Models;
using Aurore.Foundation.Core.Extensions;
using Aurore.Foundation.Core.HealthChecks.Constants;
using Aurore.Foundation.Core.HealthChecks.Models;
using Aurore.Foundation.Core.HttpDependencies.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Aurore.Foundation.AspNetCore.HealthChecks.Configuration;

/// <summary>
/// Registers and maps the health check endpoints.
/// </summary>
public static class HealthCheckConfiguration
{
    /// <summary>
    /// Registers the health checks, including one for every dependency that has a health check configured.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="appInfo">The application information, sent to the dependencies' health endpoints.</param>
    /// <param name="options">How long readiness and status answers are cached.</param>
    /// <param name="dependencies">The HTTP dependencies; each with a HealthCheck section gets a check.</param>
    /// <param name="configure">Optional: adds the application's own checks, for example with <see cref="AddReadinessCheck{TCheck}"/> or <see cref="AddLivenessCheck{TCheck}"/>.</param>
    /// <returns>The same service collection, for chaining.</returns>
    public static IServiceCollection AddStandardHealthChecks(
        this IServiceCollection services,
        AppInformationOptions appInfo,
        HealthChecksOptions options,
        IReadOnlyDictionary<string, HttpDependencyOptions> dependencies,
        Action<IHealthChecksBuilder>? configure = null)
    {
        services.TryAddSingleton(TimeProvider.System);

        var healthChecks = services.AddHealthChecks();

        foreach (var (name, dependency) in dependencies)
        {
            if (dependency.HealthCheck is not null)
                healthChecks.AddStandardHttpDependencyCheck(appInfo, name, dependency.BaseUrl, dependency.HealthCheck);
        }

        configure?.Invoke(healthChecks);

        services.AddOutputCache(o => o
            .AddPolicy(HealthCheckProperties.Configuration.OutputCacheKey, policy => policy
                .Expire(TimeSpan.FromSeconds(options.CacheSeconds))
                .Cache()));

        return services;
    }

    /// <summary>
    /// Adds a check to readiness: <c>/health/status</c> always runs it, <c>/health/ready</c> too when it is critical. A critical
    /// check that fails makes the service Unhealthy (503); a non-critical one only Degraded (still 200).
    /// </summary>
    /// <typeparam name="TCheck">The check, resolved from the services on every run.</typeparam>
    /// <param name="builder">The health checks builder.</param>
    /// <param name="name">The name shown in /health/status.</param>
    /// <param name="critical">True when the service cannot take traffic without what the check watches.</param>
    /// <param name="timeout">How long the check may run before it counts as failed. Null for no limit.</param>
    /// <param name="tags">Extra tags shown in /health/status, such as <c>HealthCheckProperties.Tags.TypeDatabase</c>.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static IHealthChecksBuilder AddReadinessCheck<TCheck>(
        this IHealthChecksBuilder builder,
        string name,
        bool critical = true,
        TimeSpan? timeout = null,
        params IEnumerable<string> tags)
        where TCheck : class, IHealthCheck
    {
        string[] allTags =
        [
            HealthCheckProperties.Tags.Readiness,
            critical ? HealthCheckProperties.Tags.Critical : HealthCheckProperties.Tags.NonCritical,
            .. tags,
        ];

        return builder.AddCheck<TCheck>(name, critical ? HealthStatus.Unhealthy : HealthStatus.Degraded, allTags.Distinct(StringComparer.Ordinal), timeout);
    }

    /// <summary>
    /// Adds a check to liveness: <c>/health/live</c> runs it and answers 503 when it fails, so the orchestrator restarts the
    /// process. Only for what a restart fixes (a deadlock, a wedged background loop); never a dependency, or an outage of the
    /// dependency restarts every instance.
    /// </summary>
    /// <typeparam name="TCheck">The check, resolved from the services on every run.</typeparam>
    /// <param name="builder">The health checks builder.</param>
    /// <param name="name">The name of the check.</param>
    /// <param name="timeout">How long the check may run before it counts as failed. Null for no limit.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static IHealthChecksBuilder AddLivenessCheck<TCheck>(this IHealthChecksBuilder builder, string name, TimeSpan? timeout = null)
        where TCheck : class, IHealthCheck
    {
        return builder.AddCheck<TCheck>(name, HealthStatus.Unhealthy, [HealthCheckProperties.Tags.Liveness], timeout);
    }

    /// <summary>
    /// /health/live    The process is up: runs only the liveness checks (none by default). Anonymous, safe for frequent probes.
    /// /health/ready   Critical dependencies only, status without details. Anonymous, for load balancers and orchestrators.
    /// /health/status  Every dependency with details. Authenticated, since it reveals dependency names.
    ///
    /// Healthy and Degraded return 200, Unhealthy 503. Non-critical dependencies are registered with a Degraded failure
    /// status, so they never make the service Unhealthy. Map them on a group to move them under a prefix.
    /// </summary>
    /// <param name="endpoints">The application or a route group.</param>
    /// <param name="appInfo">The application information shown by the liveness endpoint.</param>
    /// <returns>The three endpoints, to add conventions such as another authorization policy on Status.</returns>
    public static HealthCheckEndpoints MapStandardHealthChecks(this IEndpointRouteBuilder endpoints, AppInformationOptions appInfo)
    {
        var serviceName = appInfo.Component.ToSlugCase();

        // Not cached: a failing liveness check must reach the orchestrator at once.
        var livenessOptions = new HealthCheckOptions
        {
            Predicate = IsLivenessCheck,
            ResponseWriter = (context, _) => context.Response.WriteAsJsonAsync(
                LivenessReport.Create(serviceName, appInfo.Version, context.RequestServices.GetRequiredService<TimeProvider>()),
                context.RequestAborted),
        };

        var liveness = endpoints.MapHealthChecks(HealthCheckProperties.Endpoints.Liveness, livenessOptions)
            .WithName("HealthCheckLiveness")
            .ExcludeFromDescription();

        var readiness = endpoints.MapHealthChecks(HealthCheckProperties.Endpoints.Readiness, CreateOptions(IsCriticalReadinessCheck, appInfo.Version, includeDependencies: false))
            .WithName("HealthCheckReadiness")
            .CacheOutput(HealthCheckProperties.Configuration.OutputCacheKey);

        var status = endpoints.MapHealthChecks(HealthCheckProperties.Endpoints.Status, CreateOptions(IsReadinessCheck, appInfo.Version, includeDependencies: true))
            .WithName("HealthCheckStatus")
            .CacheOutput(HealthCheckProperties.Configuration.OutputCacheKey)
            .RequireAuthorization();

        return new HealthCheckEndpoints(liveness, readiness, status);
    }

    private static HealthCheckOptions CreateOptions(
        Func<HealthCheckRegistration, bool> predicate,
        string version,
        bool includeDependencies)
    {
        return new HealthCheckOptions
        {
            Predicate = predicate,
            AllowCachingResponses = true,
            ResponseWriter = (context, report) => context.Response.WriteAsJsonAsync(
                HealthCheckReport.From(report, version, includeDependencies, context.RequestServices.GetRequiredService<TimeProvider>()),
                context.RequestAborted),
        };
    }

    private static bool IsLivenessCheck(HealthCheckRegistration check)
    {
        return check.Tags.Contains(HealthCheckProperties.Tags.Liveness);
    }

    private static bool IsReadinessCheck(HealthCheckRegistration check)
    {
        return check.Tags.Contains(HealthCheckProperties.Tags.Readiness);
    }

    private static bool IsCriticalReadinessCheck(HealthCheckRegistration check)
    {
        return IsReadinessCheck(check) && check.Tags.Contains(HealthCheckProperties.Tags.Critical);
    }
}
