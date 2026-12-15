using System.IO.Compression;
using System.Linq;
using System.Net.Mime;
using Aurore.Foundation.Core.RequestPipeline.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Extensions.DependencyInjection;

namespace Aurore.Foundation.AspNetCore.RequestPipeline.Configuration;

/// <summary>
/// Registers response compression.
/// </summary>
public static class CompressionConfiguration
{
    /// <summary>
    /// Brotli and gzip at the fastest level, problem+json included. Nothing is registered when compression is disabled.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="options">Whether compression is on, and over HTTPS.</param>
    /// <returns>The same service collection, for chaining.</returns>
    public static IServiceCollection AddStandardResponseCompression(
        this IServiceCollection services,
        ResponseCompressionConfigurationOptions options)
    {
        if (options.Enabled is false)
            return services;

        return services
            .AddResponseCompression(o =>
            {
                o.EnableForHttps = options.EnableForHttps;

                o.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat([MediaTypeNames.Application.ProblemJson]);

                o.Providers.Add<BrotliCompressionProvider>();
                o.Providers.Add<GzipCompressionProvider>();
            })
            .Configure<BrotliCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest)
            .Configure<GzipCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);
    }

    /// <summary>
    /// Pairs with AddStandardResponseCompression: when compression is disabled its services aren't registered,
    /// and the framework's UseResponseCompression() would fail to start.
    /// </summary>
    public static IApplicationBuilder UseStandardResponseCompression(
        this IApplicationBuilder builder,
        ResponseCompressionConfigurationOptions options)
    {
        return options.Enabled ? builder.UseResponseCompression() : builder;
    }
}
