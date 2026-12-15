using System.Diagnostics.CodeAnalysis;
using Aurore.Foundation.AspNetCore.RequestPipeline.Middlewares;
using Aurore.Foundation.Core.Privacy;
using Aurore.Foundation.Core.RequestPipeline;
using Aurore.Foundation.Core.RequestPipeline.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Aurore.Foundation.AspNetCore.RequestPipeline.Configuration;

/// <summary>
/// Registers the request context and the privacy protector, and the steps that fill the context.
/// </summary>
[ExcludeFromCodeCoverage]
public static class RequestContextConfiguration
{
    /// <summary>
    /// Registers the scoped RequestContext (correlation id, user, client) and the privacy protector that encrypts personal data
    /// in logs and spans.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="privacy">Which fields are personal data and the key that encrypts them.</param>
    /// <returns>The same service collection, for chaining.</returns>
    public static IServiceCollection AddStandardRequestContext(
        this IServiceCollection services,
        PrivacyOptions privacy)
    {
        return services
            .AddSingleton<IPrivacyProtector>(new PrivacyProtector(privacy))
            .AddScoped<RequestContext>();
    }

    /// <summary>
    /// Fills the RequestContext, echoes the correlation id and opens the log scope. Put it before the exception handler, so an
    /// error response and its log carry the correlation id.
    /// </summary>
    /// <param name="builder">The application builder.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static IApplicationBuilder UseStandardRequestContext(this IApplicationBuilder builder)
    {
        return builder
            .UseMiddleware<RequestContextMiddleware>();
    }

    /// <summary>
    /// Must run after authentication.
    /// </summary>
    public static IApplicationBuilder UseStandardRequestUser(this IApplicationBuilder builder)
    {
        return builder
            .UseMiddleware<RequestUserMiddleware>();
    }
}
