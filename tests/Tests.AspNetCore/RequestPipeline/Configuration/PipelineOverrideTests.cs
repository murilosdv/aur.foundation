using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Aurore.Foundation.AspNetCore.RequestPipeline.Configuration;
using Aurore.Foundation.Core.RequestPipeline.Models;
using Aurore.Foundation.Tests.Shared.Hosting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Aurore.Foundation.Tests.AspNetCore.RequestPipeline.Configuration;

[Trait("Feature", "Pipeline overrides")]
public sealed class PipelineOverrideTests
{
    [Fact(DisplayName = "A CustomizeProblemDetails the application assigns runs after the standard one, which still removes the trace id")]
    public void AssignedCustomizationKeepsTheStandardOne()
    {
        // Arrange
        var services = new ServiceCollection().AddStandardExceptionHandler();
        services.Configure<ProblemDetailsOptions>(o => o.CustomizeProblemDetails = context => context.ProblemDetails.Extensions["tenant"] = "acme");

        using var provider = services.BuildServiceProvider();
        var context = new ProblemDetailsContext
        {
            HttpContext = new DefaultHttpContext(),
            ProblemDetails = new ProblemDetails { Extensions = { ["traceId"] = "00-abc" } },
        };

        // Act
        provider.GetRequiredService<IOptions<ProblemDetailsOptions>>().Value.CustomizeProblemDetails!(context);

        // Assert
        Assert.False(context.ProblemDetails.Extensions.ContainsKey("traceId"));
        Assert.Equal("acme", context.ProblemDetails.Extensions["tenant"]);
    }

    [Fact(DisplayName = "A timeout policy in code with the name of one from the settings replaces it")]
    public void TimeoutPolicyInCodeReplacesTheSettings()
    {
        // Arrange
        var services = new ServiceCollection().AddStandardRequestTimeouts(new RequestTimeoutsConfigurationOptions { Policies = new() { ["report"] = 30 } });
        services.AddRequestTimeouts(o => o.AddPolicy("report", TimeSpan.FromSeconds(90)));

        using var provider = services.BuildServiceProvider();

        // Act
        var policy = provider.GetRequiredService<IOptions<RequestTimeoutOptions>>().Value.Policies["report"];

        // Assert
        Assert.Equal(TimeSpan.FromSeconds(90), policy.Timeout);
    }

    [Fact(DisplayName = "A CORS policy in code with the name of one from the settings replaces it")]
    public async Task CorsPolicyInCodeReplacesTheSettings()
    {
        // Arrange
        var settings = new Dictionary<string, CorsPolicyOptions> { ["web"] = new() { AllowedOrigins = ["https://a.example"] } };
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Development });

        builder.AddStandardCorsPolicies(settings);
        builder.Services.AddCors(o => o.AddPolicy("web", policy => policy.WithOrigins("https://b.example")));

        await using var app = builder.Build();

        // Act
        var policy = app.Services.GetRequiredService<IOptions<CorsOptions>>().Value.GetPolicy("web");

        // Assert
        Assert.Equal(["https://b.example"], policy!.Origins);
    }

    [Fact(DisplayName = "An output cache policy in code with the name of one from the settings replaces it")]
    public async Task OutputCachePolicyInCodeReplacesTheSettings()
    {
        // Arrange
        var calls = 0;

        await using var app = await TestApp.StartAsync(
            builder =>
            {
                builder.Services.AddStandardOutputCache(new OutputCacheConfigurationOptions { Policies = new() { ["catalog"] = new() { ExpirationSeconds = 60 } } });
                builder.Services.AddOutputCache(o => o.AddPolicy("catalog", policy => policy.NoCache()));
            },
            app =>
            {
                app.UseOutputCache();
                app.MapGet("/count", () => Interlocked.Increment(ref calls)).CacheOutput("catalog");
            });

        // Act
        var first = await app.Client.GetStringAsync("/count", TestContext.Current.CancellationToken);
        var second = await app.Client.GetStringAsync("/count", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("1", first);
        Assert.Equal("2", second);
    }

    [Fact(DisplayName = "A rate limiting policy in code with the name of one from the settings fails")]
    public void RateLimitingPolicyInCodeWithTheSameNameFails()
    {
        // Arrange
        var services = new ServiceCollection().AddStandardRateLimiting(new RateLimitingConfigurationOptions { Policies = new() { ["standard"] = new() } });
        services.AddRateLimiter(o => o.AddFixedWindowLimiter("standard", limiter => limiter.Window = TimeSpan.FromSeconds(1)));

        using var provider = services.BuildServiceProvider();

        // Act
        var error = Record.Exception(() => provider.GetRequiredService<IOptions<RateLimiterOptions>>().Value);

        // Assert
        Assert.IsType<ArgumentException>(error);
    }
}
