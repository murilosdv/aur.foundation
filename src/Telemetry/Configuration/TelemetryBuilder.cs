using System;
using System.Collections.Generic;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Aurore.Foundation.Telemetry.Configuration;

/// <summary>
/// Extends the standard telemetry. Each method adds to what AddStandardTelemetry registers, at a fixed point of its setup, so the
/// order stays safe: processors run before the exporters, exporters only see protected data, and a sampler set here replaces the
/// standard one. Every method can be called more than once; the calls run in the order they were made.
/// </summary>
public sealed class TelemetryBuilder
{
    internal TelemetryBuilder()
    {
    }

    internal List<Action<ResourceBuilder>> Resource { get; } = [];

    internal List<Action<TracerProviderBuilder>> Tracing { get; } = [];

    internal List<Action<TracerProviderBuilder>> TraceExporters { get; } = [];

    internal List<Action<MeterProviderBuilder>> Metrics { get; } = [];

    internal List<Action<LoggerProviderBuilder>> Logging { get; } = [];

    /// <summary>
    /// Adds to the resource that describes the service on every signal, after the standard attributes (a key set again here wins).
    /// </summary>
    /// <param name="configure">Adds attributes or detectors, for example <c>r => r.AddAttributes([new("team", "payments")])</c>.</param>
    /// <returns>The same builder, for chaining.</returns>
    public TelemetryBuilder ConfigureResource(Action<ResourceBuilder> configure)
    {
        return Add(Resource, configure);
    }

    /// <summary>
    /// Adds to tracing: sources, instrumentation, a sampler or processors. Runs after the standard sources, instrumentation and
    /// sampler, so <c>SetSampler</c> here replaces the standard one; and before the privacy processor and the exporters, so a
    /// processor here can enrich spans and its personal data is still protected. Add exporters with <see cref="WithTraceExporters"/>.
    /// </summary>
    /// <param name="configure">Configures the tracer provider, for example <c>t => t.AddSource("Payments").AddProcessor&lt;TenantProcessor&gt;()</c>.</param>
    /// <returns>The same builder, for chaining.</returns>
    public TelemetryBuilder WithTracing(Action<TracerProviderBuilder> configure)
    {
        return Add(Tracing, configure);
    }

    /// <summary>
    /// Adds trace exporters next to the OTLP one. Runs after the privacy processor, so an exporter here never sees personal data in
    /// clear. A processor added here runs after the standard exporter: put processors in <see cref="WithTracing"/>.
    /// </summary>
    /// <param name="configure">Adds exporters, for example <c>t => t.AddZipkinExporter()</c>.</param>
    /// <returns>The same builder, for chaining.</returns>
    public TelemetryBuilder WithTraceExporters(Action<TracerProviderBuilder> configure)
    {
        return Add(TraceExporters, configure);
    }

    /// <summary>
    /// Adds to metrics: meters, instrumentation, views or readers and exporters. Runs after the standard meters and instrumentation
    /// and before the OTLP exporter.
    /// </summary>
    /// <param name="configure">Configures the meter provider, for example <c>m => m.AddMeter("Payments").AddView("http.server.request.duration", MetricStreamConfiguration.Drop)</c>.</param>
    /// <returns>The same builder, for chaining.</returns>
    public TelemetryBuilder WithMetrics(Action<MeterProviderBuilder> configure)
    {
        return Add(Metrics, configure);
    }

    /// <summary>
    /// Adds to the OpenTelemetry logs: processors or exporters. Runs before the OTLP exporter, so a processor here can enrich log
    /// records before they are exported. The console logger is not part of this: configure it on <c>builder.Logging</c>.
    /// </summary>
    /// <param name="configure">Configures the logger provider, for example <c>l => l.AddProcessor(new TenantLogProcessor())</c>.</param>
    /// <returns>The same builder, for chaining.</returns>
    public TelemetryBuilder WithLogging(Action<LoggerProviderBuilder> configure)
    {
        return Add(Logging, configure);
    }

    internal static void Apply<T>(List<Action<T>> configurations, T target)
    {
        foreach (var configure in configurations)
            configure(target);
    }

    private TelemetryBuilder Add<T>(List<Action<T>> configurations, Action<T> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);

        configurations.Add(configure);

        return this;
    }
}
