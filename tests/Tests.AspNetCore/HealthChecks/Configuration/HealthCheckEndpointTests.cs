using System;
using System.Collections.Generic;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Aurore.Foundation.AspNetCore.HealthChecks.Configuration;
using Aurore.Foundation.Core.Application.Models;
using Aurore.Foundation.Core.HealthChecks.Models;
using Aurore.Foundation.Core.HttpDependencies.Models;
using Aurore.Foundation.Tests.Shared.Hosting;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Aurore.Foundation.Tests.AspNetCore.HealthChecks.Configuration;

[Trait("Feature", "Health checks")]
public sealed class HealthCheckEndpointTests
{
    private static readonly AppInformationOptions _appInfo = new()
    {
        Component = "BillingApi",
        Domain = "finance",
        Description = "Bills customers.",
        Boundary = "billing",
        Maintainer = new AppMaintainerOptions("Billing Team", "billing@example.com")
    };

    [Fact(DisplayName = "Liveness answers 200 without any liveness check")]
    public async Task LivenessIsUpWithoutChecks()
    {
        // Arrange
        await using var app = await StartAsync(_ => { });

        // Act
        var response = await app.Client.GetAsync("/health/live", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("billing-api", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact(DisplayName = "A failing liveness check makes liveness answer 503, and readiness ignores it")]
    public async Task FailingLivenessCheckIsUnavailable()
    {
        // Arrange
        await using var app = await StartAsync(checks => checks.AddLivenessCheck<FailingCheck>("worker-loop"));

        // Act
        var liveness = await app.Client.GetAsync("/health/live", TestContext.Current.CancellationToken);
        var readiness = await app.Client.GetAsync("/health/ready", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.ServiceUnavailable, liveness.StatusCode);
        Assert.Equal(HttpStatusCode.OK, readiness.StatusCode);
    }

    [Theory(DisplayName = "A failing readiness check makes readiness answer 503 only when it is critical")]
    [InlineData(true, HttpStatusCode.ServiceUnavailable)]
    [InlineData(false, HttpStatusCode.OK)]
    public async Task FailingReadinessCheckDependsOnCritical(bool critical, HttpStatusCode expected)
    {
        // Arrange
        await using var app = await StartAsync(checks => checks.AddReadinessCheck<FailingCheck>("ledger", critical));

        // Act
        var readiness = await app.Client.GetAsync("/health/ready", TestContext.Current.CancellationToken);
        var liveness = await app.Client.GetAsync("/health/live", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, readiness.StatusCode);
        Assert.Equal(HttpStatusCode.OK, liveness.StatusCode);
    }

    [Fact(DisplayName = "A readiness check gets the readiness, criticality and extra tags, and the failure status of its criticality")]
    public void ReadinessCheckIsTagged()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        services.AddHealthChecks().AddReadinessCheck<FailingCheck>("ledger", critical: false, timeout: null, "type-ledger", "readiness");
        var registration = Assert.Single(services.BuildServiceProvider().GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations);

        // Assert
        Assert.True(registration.Tags.SetEquals(["readiness", "non-critical", "type-ledger"]));
        Assert.Equal(HealthStatus.Degraded, registration.FailureStatus);
    }

    [Fact(DisplayName = "Two checks with the same name fail when the health checks are resolved")]
    public void SameNameFails()
    {
        // Arrange
        var services = new ServiceCollection().AddLogging();
        services.AddHealthChecks()
            .AddReadinessCheck<FailingCheck>("ledger")
            .AddReadinessCheck<FailingCheck>("ledger", critical: false);

        using var provider = services.BuildServiceProvider();

        // Act
        var error = Record.Exception(() => provider.GetRequiredService<HealthCheckService>());

        // Assert
        Assert.IsType<ArgumentException>(error);
    }

    [Fact(DisplayName = "The endpoints can be mapped under a group prefix")]
    public async Task EndpointsMapUnderAGroup()
    {
        // Arrange
        await using var app = await StartAsync(_ => { }, prefix: "/ops");

        // Act
        var response = await app.Client.GetAsync("/ops/health/live", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static Task<TestApp> StartAsync(Action<IHealthChecksBuilder> configure, string? prefix = null)
    {
        return TestApp.StartAsync(
            builder => builder.Services
                .AddAuthorization()
                .AddStandardHealthChecks(_appInfo, new HealthChecksOptions { CacheSeconds = 0 }, new Dictionary<string, HttpDependencyOptions>(), configure),
            app =>
            {
                if (prefix is null)
                    app.MapStandardHealthChecks(_appInfo);
                else
                    app.MapGroup(prefix).MapStandardHealthChecks(_appInfo);
            });
    }

    private sealed class FailingCheck : IHealthCheck
    {
        public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new HealthCheckResult(context.Registration.FailureStatus, "Down."));
        }
    }
}
