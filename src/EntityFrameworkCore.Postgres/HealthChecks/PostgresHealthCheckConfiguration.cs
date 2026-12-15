using System;
using Aurore.Foundation.Core.HealthChecks.Constants;
using Aurore.Foundation.EntityFrameworkCore.Postgres.Constants;
using Aurore.Foundation.EntityFrameworkCore.Postgres.Extensions;
using Aurore.Foundation.EntityFrameworkCore.Postgres.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace Aurore.Foundation.EntityFrameworkCore.Postgres.HealthChecks;

/// <summary>
/// Registers the Postgres health check.
/// </summary>
public static class PostgresHealthCheckConfiguration
{
    /// <summary>
    /// Adds the "postgres" check (<c>SELECT 1</c>), tagged readiness and database, with its own data source. Critical by default:
    /// the service cannot take traffic without its database.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="options">The connection settings.</param>
    /// <param name="critical">False when the service still works without the database (a cache, a read model): a failure then only degrades it.</param>
    /// <param name="timeout">How long the check may run before it fails. Defaults to 5 seconds.</param>
    /// <returns>The same service collection, for chaining.</returns>
    public static IServiceCollection AddPostgresHealthCheck(
        this IServiceCollection services,
        PostgresOptions options,
        bool critical = true,
        TimeSpan? timeout = null)
    {
        string[] tags =
        [
            HealthCheckProperties.Tags.Readiness,
            HealthCheckProperties.Tags.TypeDatabase,
            critical ? HealthCheckProperties.Tags.Critical : HealthCheckProperties.Tags.NonCritical,
        ];

        var connectionString = options.ToConnectionString();

        services
            .AddKeyedSingleton(DatabaseDefaults.HealthCheckDataSourceKey, (_, _) => NpgsqlDataSource.Create(connectionString))
            .AddHealthChecks()
            .AddCheck<PostgresHealthCheck>(
                DatabaseDefaults.HealthCheckName,
                critical ? HealthStatus.Unhealthy : HealthStatus.Degraded,
                tags,
                timeout ?? TimeSpan.FromSeconds(HealthCheckProperties.Configuration.DefaultTimeoutSeconds));

        return services;
    }
}
