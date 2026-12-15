using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Aurore.Foundation.Core.Application.Models;
using Aurore.Foundation.Core.Privacy;
using Aurore.Foundation.Telemetry.Configuration;
using Aurore.Foundation.Telemetry.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenTelemetry;
using OpenTelemetry.Instrumentation.AspNetCore;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Aurore.Foundation.Tests.Telemetry.Configuration;

[Trait("Feature", "Telemetry")]
public sealed class TelemetryBuilderTests
{
    private const string SecretTag = "test.secret";

    private static readonly AppInformationOptions _appInfo = new()
    {
        Component = "orders-service",
        Domain = "sales",
        Description = "Takes orders.",
        Boundary = "orders",
        Maintainer = new AppMaintainerOptions("Orders Team", "orders@example.com")
    };

    [Fact(DisplayName = "A processor of the application runs before the privacy processor and an exporter of the application after it")]
    public void ProcessorsRunBeforePrivacyAndExportersAfter()
    {
        // Arrange
        using var source = new ActivitySource("Tests.Telemetry.Order");
        var seen = new List<string>();
        var builder = CreateBuilder();
        builder.Services.AddSingleton<IPrivacyProtector, SecretProtector>();

        builder.AddStandardTelemetry(_appInfo, CreateTelemetry(), otel => otel
            .WithTracing(t => t.AddSource(source.Name).AddProcessor(new Recorder("processor", seen)))
            .WithTraceExporters(t => t.AddProcessor(new Recorder("exporter", seen))));

        using var app = builder.Build();
        _ = app.Services.GetRequiredService<TracerProvider>();

        // Act
        using (var activity = source.StartActivity("checkout"))
            activity?.SetTag(SecretTag, "clear");

        // Assert
        Assert.Equal(["processor:clear", "exporter:protected"], seen);
    }

    [Fact(DisplayName = "A sampler of the application replaces the standard one")]
    public void SamplerReplacesTheStandardOne()
    {
        // Arrange
        using var source = new ActivitySource("Tests.Telemetry.Sampler");
        var builder = CreateBuilder();

        builder.AddStandardTelemetry(_appInfo, CreateTelemetry(), otel => otel
            .WithTracing(t => t.AddSource(source.Name).SetSampler(new AlwaysOffSampler())));

        using var app = builder.Build();
        _ = app.Services.GetRequiredService<TracerProvider>();

        // Act
        using var activity = source.StartActivity("checkout");

        // Assert
        Assert.False(activity?.Recorded ?? false);
    }

    [Fact(DisplayName = "Resource attributes of the application are added next to the standard ones, and override one with the same key")]
    public void ResourceAttributesAreAddedOrOverride()
    {
        // Arrange
        var builder = CreateBuilder();

        builder.AddStandardTelemetry(_appInfo, CreateTelemetry(), otel => otel
            .ConfigureResource(r => r.AddAttributes([new("team", "payments"), new("service.version", "2.0")])));

        using var app = builder.Build();

        // Act
        var attributes = app.Services.GetRequiredService<TracerProvider>().GetResource().Attributes.ToDictionary(x => x.Key, x => x.Value);

        // Assert
        Assert.Equal("payments", attributes["team"]);
        Assert.Equal("2.0", attributes["service.version"]);
        Assert.Equal("orders-service", attributes["service.name"]);
    }

    [Fact(DisplayName = "The metrics and logging configurations of the application run when their providers are built")]
    public void MetricsAndLoggingConfigurationsRun()
    {
        // Arrange
        var metrics = false;
        var logging = false;
        var builder = CreateBuilder();

        builder.AddStandardTelemetry(_appInfo, CreateTelemetry(), otel => otel
            .WithMetrics(_ => metrics = true)
            .WithLogging(_ => logging = true));

        using var app = builder.Build();

        // Act
        _ = app.Services.GetRequiredService<MeterProvider>();
        _ = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("test");

        // Assert
        Assert.True(metrics);
        Assert.True(logging);
    }

    [Fact(DisplayName = "A request filter of the application is kept, and the excluded paths still apply")]
    public void ApplicationFilterKeepsTheExcludedPaths()
    {
        // Arrange
        var builder = CreateBuilder();
        builder.AddStandardTelemetry(_appInfo, CreateTelemetry());
        builder.Services.Configure<AspNetCoreTraceInstrumentationOptions>(o => o.Filter = context => context.Request.Path != "/internal");

        using var app = builder.Build();

        // Act
        var filter = app.Services.GetRequiredService<IOptionsMonitor<AspNetCoreTraceInstrumentationOptions>>().Get(Options.DefaultName).Filter!;

        // Assert
        Assert.False(filter(RequestTo("/health/live")));
        Assert.False(filter(RequestTo("/internal")));
        Assert.True(filter(RequestTo("/orders")));
    }

    private static DefaultHttpContext RequestTo(string path)
    {
        return new DefaultHttpContext { Request = { Path = path } };
    }

    private static WebApplicationBuilder CreateBuilder()
    {
        return WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Development });
    }

    private static TelemetryOptions CreateTelemetry()
    {
        return new TelemetryOptions { Otlp = new TelemetryOtlpOptions { Endpoint = "http://127.0.0.1:4318", Protocol = "HttpProtobuf" } };
    }

    private sealed class Recorder(string name, List<string> seen) : BaseProcessor<Activity>
    {
        public override void OnEnd(Activity data)
        {
            seen.Add($"{name}:{data.GetTagItem(SecretTag)}");
        }
    }

    private sealed class SecretProtector : IPrivacyProtector
    {
        public bool IsProtected(string field)
        {
            return field == SecretTag;
        }

        public string? Protect(string field, string? value)
        {
            return "protected";
        }

        public string? Unprotect(string token)
        {
            return null;
        }
    }
}
