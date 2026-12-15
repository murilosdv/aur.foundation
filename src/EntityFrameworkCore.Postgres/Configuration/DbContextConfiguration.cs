using System;
using Aurore.Foundation.EntityFrameworkCore.Configuration;
using Aurore.Foundation.EntityFrameworkCore.Postgres.Extensions;
using Aurore.Foundation.EntityFrameworkCore.Postgres.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace Aurore.Foundation.EntityFrameworkCore.Postgres.Configuration;

/// <summary>
/// Registers a DbContext on Postgres with the conventions of the foundation.
/// </summary>
public static class DbContextConfiguration
{
    /// <summary>
    /// Registers the DbContext with: the Npgsql provider, queries that do not track entities (load with AsTracking() to
    /// change them), the soft delete and timestamp interceptors in the order they must run, and the snake case migrations
    /// history table. Call ApplyStandardConventions in the OnModelCreating of the context for the model side.
    /// </summary>
    /// <typeparam name="TContext">The DbContext type.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="options">The connection settings.</param>
    /// <param name="configure">Further configuration of the DbContext options, if needed: interceptors, logging, …</param>
    /// <param name="npgsql">Optional: configures the Npgsql provider, for example <c>o => o.EnableRetryOnFailure().MapEnum&lt;OrderStatus&gt;("order_status")</c>.</param>
    /// <returns>The same service collection, for chaining.</returns>
    public static IServiceCollection AddStandardDbContext<TContext>(
        this IServiceCollection services,
        PostgresOptions options,
        Action<DbContextOptionsBuilder>? configure = null,
        Action<NpgsqlDbContextOptionsBuilder>? npgsql = null)
        where TContext : DbContext
    {
        var connectionString = options.ToConnectionString();

        return services.AddStandardDbContext<TContext>(builder =>
        {
            builder
                .UseNpgsql(connectionString, provider => npgsql?.Invoke(provider))
                .UseSnakeCaseNpgsqlHistoryTable();

            configure?.Invoke(builder);
        });
    }
}
