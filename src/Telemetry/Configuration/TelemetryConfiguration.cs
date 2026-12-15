using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Aurore.Foundation.Core.Application.Models;
using Aurore.Foundation.Core.Constants;
using Aurore.Foundation.Core.Extensions;
using Aurore.Foundation.Core.Privacy;
using Aurore.Foundation.Telemetry.Models;
using Aurore.Foundation.Telemetry.Processors;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Instrumentation.AspNetCore;
using OpenTelemetry.Instrumentation.Http;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Aurore.Foundation.Telemetry.Configuration;

/// <summary>
/// Registers OpenTelemetry for the application: logs, metrics and traces exported over OTLP.
/// </summary>
public static class TelemetryConfiguration
{
    private const string PostgresSourceName = "Npgsql";
    private const string OtlpTraceSignal = "traces";
    private const string OtlpMetricSignal = "metrics";
    private const string OtlpLogSignal = "logs";

    /// <summary>
    /// Registers OpenTelemetry logs, metrics and traces exported over OTLP, plus a console logger (single lines in
    /// Development, JSON elsewhere) so logs stay visible when the collector is unreachable.
    /// </summary>
    /// <param name="builder">The host builder.</param>
    /// <param name="appInfo">The application information that identifies the service in the telemetry.</param>
    /// <param name="telemetry">The telemetry settings: collector endpoint, sampling and exporters.</param>
    /// <param name="configure">Optional: adds to the standard setup (resource, sources, instrumentation, sampler, processors, exporters); see <see cref="TelemetryBuilder"/>.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static IHostApplicationBuilder AddStandardTelemetry(
        this IHostApplicationBuilder builder,
        AppInformationOptions appInfo,
        TelemetryOptions telemetry,
        Action<TelemetryBuilder>? configure = null)
    {
        var extensions = new TelemetryBuilder();
        configure?.Invoke(extensions);

        builder.Logging.ClearProviders();

        AddConsoleLogger(builder);

        builder.Services.AddHostedService(provider => new TelemetryStartupLogger(provider.GetRequiredService<ILogger<TelemetryStartupLogger>>(), telemetry));

        builder.Services
            .AddOpenTelemetry()
            .ConfigureAppResource(builder.Environment, appInfo, telemetry, extensions)
            .ConfigureLogging(telemetry, extensions)
            .ConfigureMetrics(telemetry, extensions)
            .ConfigureTracing(appInfo, telemetry, extensions);

        return builder;

        static void AddConsoleLogger(IHostApplicationBuilder builder)
        {
            if (builder.Environment.IsDevelopment())
            {
                builder.Logging.AddSimpleConsole(o =>
                {
                    o.SingleLine = true;
                    o.TimestampFormat = TimestampFormats.TimeOnlyWithTrailingSpace;
                });
            }
            else
            {
                builder.Logging.AddJsonConsole(o =>
                {
                    o.IncludeScopes = true;
                    o.UseUtcTimestamp = true;
                    o.TimestampFormat = TimestampFormats.Iso8601.UtcWithMilliseconds;
                });
            }
        }
    }

    private static OpenTelemetryBuilder ConfigureAppResource(
        this OpenTelemetryBuilder builder,
        IHostEnvironment env,
        AppInformationOptions appInfo,
        TelemetryOptions telemetry,
        TelemetryBuilder extensions)
    {
        return builder
            .ConfigureResource(resource =>
            {
                resource
                    .AddService(
                        appInfo.Component.ToSlugCase(),
                        appInfo.Namespace.ToSlugCase(),
                        appInfo.Version,
                        serviceInstanceId: Environment.MachineName)
                    .AddAttributes(telemetry.ResourceAttributes.Select(x => new KeyValuePair<string, object>(x.Key, x.Value)))
                    .AddAttributes([
                        new(OpenTelemetryProperties.Attributes.Standard.EnvironmentName, env.EnvironmentName),
                        new(PlatformNames.Telemetry.ServiceDomain, appInfo.Domain.ToSlugCase()),
                        new(PlatformNames.Telemetry.ServiceBoundary, appInfo.Boundary.ToSlugCase()),
                        new(PlatformNames.Telemetry.ServiceMaintainer, appInfo.Maintainer.Name.ToSlugCase()),
                    ]);

                TelemetryBuilder.Apply(extensions.Resource, resource);
            });
    }

    private static OpenTelemetryBuilder ConfigureLogging(this OpenTelemetryBuilder builder, TelemetryOptions telemetry, TelemetryBuilder extensions)
    {
        return builder
            .WithLogging(
                logging =>
                {
                    // Before the exporter, so a processor of the application enriches log records before they are exported.
                    TelemetryBuilder.Apply(extensions.Logging, logging);

                    logging.AddOtlpExporter((exporter, processor) =>
                    {
                        ConfigureOtlpExporter(telemetry, OtlpLogSignal)(exporter);

                        var batch = telemetry.Logging.BatchExport;
                        processor.BatchExportProcessorOptions.MaxQueueSize = batch.MaxQueueSize;
                        processor.BatchExportProcessorOptions.MaxExportBatchSize = batch.MaxExportBatchSize;
                        processor.BatchExportProcessorOptions.ScheduledDelayMilliseconds = ToMilliseconds(batch.ScheduledDelaySeconds);
                        processor.BatchExportProcessorOptions.ExporterTimeoutMilliseconds = ToMilliseconds(batch.ExportTimeoutSeconds);
                    });
                },
                options =>
                {
                    options.IncludeFormattedMessage = true;
                    options.IncludeScopes = telemetry.Logging.IncludeScopes;
                    options.ParseStateValues = telemetry.Logging.ParseStateValues;
                });
    }

    private static OpenTelemetryBuilder ConfigureMetrics(this OpenTelemetryBuilder builder, TelemetryOptions telemetry, TelemetryBuilder extensions)
    {
        return builder
            .WithMetrics(metrics =>
            {
                metrics
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddRuntimeInstrumentation()
                    .AddProcessInstrumentation()
                    .AddMeter(PostgresSourceName);

                TelemetryBuilder.Apply(extensions.Metrics, metrics);

                metrics
                    .AddOtlpExporter((exporter, reader) =>
                    {
                        ConfigureOtlpExporter(telemetry, OtlpMetricSignal)(exporter);

                        reader.PeriodicExportingMetricReaderOptions.ExportIntervalMilliseconds = ToMilliseconds(telemetry.Metrics.ExportIntervalSeconds);
                        reader.PeriodicExportingMetricReaderOptions.ExportTimeoutMilliseconds = ToMilliseconds(telemetry.Metrics.ExportTimeoutSeconds);
                    });

                if (telemetry.Metrics.ExportToConsole)
                    metrics.AddConsoleExporter();
            });
    }

    [SuppressMessage("Major Code Smell", "S3241:Methods should not return values that are never used", Justification = "Same fluent shape as ConfigureLogging and ConfigureMetrics")]
    private static OpenTelemetryBuilder ConfigureTracing(
        this OpenTelemetryBuilder builder,
        AppInformationOptions appInfo,
        TelemetryOptions telemetry,
        TelemetryBuilder extensions)
    {
        var sampler = new ParentBasedSampler(new TraceIdRatioBasedSampler(telemetry.Tracing.SamplingRatio));

        return builder
            .WithTracing(tracing =>
            {
                tracing
                    .AddSource(appInfo.ActivitySource)
                    .AddSource(PostgresSourceName)
                    .SetSampler(sampler)
                    .AddIncomingTrafficInstrumentation(telemetry.Tracing.ExcludedIncomingPaths)
                    .AddOutgoingTrafficInstrumentation(telemetry.Tracing.ExcludedOutgoingPaths)
                    .SetErrorStatusOnException();

                // After the standard sampler, so a sampler of the application replaces it. Before the privacy processor and the
                // exporters, so a processor of the application enriches spans in time and its personal data is still protected.
                TelemetryBuilder.Apply(extensions.Tracing, tracing);

                tracing
                    // Must come before the exporters: it encrypts personal data in tags before they are exported.
                    .AddProcessor(provider => new PrivacyActivityProcessor(provider.GetService<IPrivacyProtector>() ?? new PrivacyProtector(new())))
                    .AddOtlpExporter(exporter =>
                    {
                        ConfigureOtlpExporter(telemetry, OtlpTraceSignal)(exporter);

                        var batch = telemetry.Tracing.BatchExport;
                        exporter.BatchExportProcessorOptions.MaxQueueSize = batch.MaxQueueSize;
                        exporter.BatchExportProcessorOptions.MaxExportBatchSize = batch.MaxExportBatchSize;
                        exporter.BatchExportProcessorOptions.ScheduledDelayMilliseconds = ToMilliseconds(batch.ScheduledDelaySeconds);
                        exporter.BatchExportProcessorOptions.ExporterTimeoutMilliseconds = ToMilliseconds(batch.ExportTimeoutSeconds);
                    });

                if (telemetry.Tracing.ExportToConsole)
                    tracing.AddConsoleExporter();

                // After the privacy processor, so an exporter of the application never sees personal data in clear.
                TelemetryBuilder.Apply(extensions.TraceExporters, tracing);
            });
    }

    private static Action<OtlpExporterOptions> ConfigureOtlpExporter(TelemetryOptions telemetry, string signal)
    {
        return x =>
        {
            var otlp = telemetry.Otlp;
            var protocol = otlp.Protocol.ParseEnum<OtlpExportProtocol>();

            x.Endpoint = BuildOtlpEndpoint(otlp.Endpoint, protocol, signal);
            x.Protocol = protocol;
            x.Headers = otlp.Headers;
            x.TimeoutMilliseconds = ToMilliseconds(otlp.RequestTimeoutSeconds);
        };
    }

    /// <summary>
    /// Settings are in seconds; the OpenTelemetry SDK takes milliseconds.
    /// </summary>
    private static int ToMilliseconds(int seconds)
    {
        return (int)TimeSpan.FromSeconds(seconds).TotalMilliseconds;
    }

    /// <summary>
    /// gRPC uses the collector endpoint as-is. HTTP/protobuf needs the per-signal path (/v1/traces, /v1/metrics,
    /// /v1/logs) because the SDK does not append it when the endpoint is set in code.
    /// </summary>
    internal static Uri BuildOtlpEndpoint(string collectorEndpoint, OtlpExportProtocol protocol, string signal)
    {
        return protocol is OtlpExportProtocol.HttpProtobuf
            ? new Uri($"{collectorEndpoint.TrimEnd('/')}/v1/{signal}")
            : new Uri(collectorEndpoint);
    }

    private static TracerProviderBuilder AddOutgoingTrafficInstrumentation(
        this TracerProviderBuilder builder, IEnumerable<string> configuredExcludedPaths)
    {
        var excludedPaths = WithHealthChecks(configuredExcludedPaths);

        return builder
            .AddHttpClientInstrumentation(options => options.RecordException = true)
            // After every Configure of the application: a filter it sets is kept and the excluded paths still apply.
            .ConfigureServices(services => services.PostConfigure<HttpClientTraceInstrumentationOptions>(options =>
            {
                var application = options.FilterHttpRequestMessage;

                options.FilterHttpRequestMessage = request =>
                {
                    if (request.RequestUri is null || IsExcluded(request.RequestUri.PathAndQuery, excludedPaths))
                        return false;

                    return application?.Invoke(request) ?? true;
                };
            }));
    }

    private static TracerProviderBuilder AddIncomingTrafficInstrumentation(
        this TracerProviderBuilder builder, IEnumerable<string> configuredExcludedPaths)
    {
        var excludedPaths = WithHealthChecks(configuredExcludedPaths);

        return builder
            .AddAspNetCoreInstrumentation(options => options.RecordException = true)
            // After every Configure of the application: a filter it sets is kept and the excluded paths still apply.
            .ConfigureServices(services => services.PostConfigure<AspNetCoreTraceInstrumentationOptions>(options =>
            {
                var application = options.Filter;

                options.Filter = context =>
                {
                    if (IsExcluded(context.Request.Path.Value ?? string.Empty, excludedPaths))
                        return false;

                    return application?.Invoke(context) ?? true;
                };
            }));
    }

    private static bool IsExcluded(string path, string[] excludedPaths)
    {
        return excludedPaths.Any(x => path.StartsWith(x, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Health probes are frequent and uninteresting, so they are never traced, whatever is configured.
    /// </summary>
    private static string[] WithHealthChecks(IEnumerable<string> excludedPaths)
    {
        return [.. excludedPaths.Concat(["/health/"])];
    }
}
