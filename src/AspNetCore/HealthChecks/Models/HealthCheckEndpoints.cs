using Microsoft.AspNetCore.Builder;

namespace Aurore.Foundation.AspNetCore.HealthChecks.Models;

/// <summary>
/// The three health endpoints, to add conventions to one of them, for example <c>endpoints.Status.RequireAuthorization("ops")</c>.
/// </summary>
/// <param name="Liveness">/health/live.</param>
/// <param name="Readiness">/health/ready.</param>
/// <param name="Status">/health/status.</param>
public sealed record HealthCheckEndpoints(
    IEndpointConventionBuilder Liveness,
    IEndpointConventionBuilder Readiness,
    IEndpointConventionBuilder Status);
