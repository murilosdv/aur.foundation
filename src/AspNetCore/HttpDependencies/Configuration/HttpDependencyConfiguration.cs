using System;
using System.Collections.Generic;
using Aurore.Foundation.AspNetCore.HttpDependencies.Handlers;
using Aurore.Foundation.AspNetCore.HttpDependencies.Services;
using Aurore.Foundation.Core.Extensions;
using Aurore.Foundation.Core.HttpDependencies.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http.Resilience;

namespace Aurore.Foundation.AspNetCore.HttpDependencies.Configuration;

/// <summary>
/// Registers HTTP clients for upstream services.
/// </summary>
public static class HttpDependencyConfiguration
{
    /// <summary>
    /// Registers a named HttpClient for an upstream dependency with its base address, default headers, Correlation-Id
    /// propagation and the standard resilience pipeline. Resolve it with <c>IHttpClientFactory.CreateClient(name)</c>.
    /// Chain <see cref="AddStandardApiKey"/>, <see cref="AddStandardBearerToken"/>, <see cref="AddStandardClientCredentials"/> or a custom
    /// <c>AddHttpMessageHandler&lt;T&gt;()</c> to authenticate; without any of them the client is anonymous.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="name">The name of the dependency, used to resolve the client and to find its token.</param>
    /// <param name="dependency">The base URL, the default request headers, whether to pass on the correlation id, and the health check settings.</param>
    /// <param name="resilience">Optional: changes the standard resilience (retries, circuit breaker, timeouts), for example <c>r => r.TotalRequestTimeout.Timeout = TimeSpan.FromMinutes(2)</c>.</param>
    /// <returns>The client builder, to chain authentication or other handlers.</returns>
    public static IHttpClientBuilder AddStandardHttpDependency(
        this IServiceCollection services,
        string name,
        HttpDependencyOptions dependency,
        Action<HttpStandardResilienceOptions>? resilience = null)
    {
        if (Uri.TryCreate(dependency.BaseUrl, UriKind.Absolute, out _) is false)
            throw new InvalidOperationException($"Dependency '{name}' has an invalid BaseUrl '{dependency.BaseUrl}'. It must be an absolute URL, e.g. 'https://orders.internal'.");

        var baseAddress = new Uri($"{dependency.BaseUrl.TrimEnd('/')}/");

        services.AddHttpContextAccessor();
        services.TryAddTransient<CorrelationIdPropagationHandler>();

        var builder = services.AddHttpClient(name, client =>
        {
            client.BaseAddress = baseAddress;

            foreach (var (header, value) in dependency.RequestHeaders)
                client.DefaultRequestHeaders.TryAddWithoutValidation(header, value);
        });

        builder.AddStandardResilienceHandler(options => resilience?.Invoke(options));

        if (dependency.PropagateCorrelationId)
            builder.AddHttpMessageHandler<CorrelationIdPropagationHandler>();

        return builder;
    }

    /// <summary>
    /// Same as <see cref="AddStandardHttpDependency(IServiceCollection, string, HttpDependencyOptions, Action{HttpStandardResilienceOptions})"/>,
    /// plus a typed client bound to the same name, so <typeparamref name="TClient"/> receives the configured HttpClient.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="name">The name of the dependency, used to resolve the client and to find its token.</param>
    /// <param name="dependency">The base URL, the default request headers, whether to pass on the correlation id, and the health check settings.</param>
    /// <param name="resilience">Optional: changes the standard resilience (retries, circuit breaker, timeouts).</param>
    /// <returns>The client builder, to chain authentication or other handlers.</returns>
    public static IHttpClientBuilder AddStandardHttpDependency<TClient, TImplementation>(
        this IServiceCollection services,
        string name,
        HttpDependencyOptions dependency,
        Action<HttpStandardResilienceOptions>? resilience = null)
        where TClient : class
        where TImplementation : class, TClient
    {
        services.AddHttpClient<TClient, TImplementation>(name);

        return services.AddStandardHttpDependency(name, dependency, resilience);
    }

    /// <summary>
    /// Sends a static header with every request, e.g. <c>X-Api-Key</c>. For a static bearer token, use <see cref="AddStandardBearerToken"/>.
    /// </summary>
    /// <param name="builder">The client builder.</param>
    /// <param name="options">The header name and value. Nothing is added when null.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static IHttpClientBuilder AddStandardApiKey(this IHttpClientBuilder builder, UpstreamApiKeyOptions? options)
    {
        if (options is null || options.HeaderName.HasValue() is false || options.Value.HasValue() is false)
            throw new InvalidOperationException($"Dependency '{builder.Name}' needs an ApiKey section with HeaderName and Value.");

        return builder.AddHttpMessageHandler(() => new ApiKeyHandler(options));
    }

    /// <summary>
    /// Sends a static token as <c>Authorization: Bearer &lt;token&gt;</c> with every request, replacing an Authorization
    /// header the caller set. The token can come with or without the "Bearer " prefix (any case): the header always
    /// carries it exactly once.
    /// </summary>
    /// <param name="builder">The client builder.</param>
    /// <param name="token">The token, with or without the "Bearer " prefix. Supply it through an environment variable or a secret store.</param>
    /// <returns>The same builder, for chaining.</returns>
    /// <exception cref="InvalidOperationException">The token is null, empty, or only the prefix.</exception>
    public static IHttpClientBuilder AddStandardBearerToken(this IHttpClientBuilder builder, string? token)
    {
        var bare = BearerTokenHandler.Normalize(token);

        if (bare.HasValue() is false)
            throw new InvalidOperationException($"Dependency '{builder.Name}' needs a bearer token.");

        return builder.AddHttpMessageHandler(() => new BearerTokenHandler(bare));
    }

    /// <summary>
    /// Authenticates with the OAuth2 client-credentials grant: tokens are requested from <c>TokenUrl</c>, cached per
    /// dependency until shortly before they expire, and sent as <c>Authorization: Bearer</c>.
    /// </summary>
    /// <param name="builder">The client builder.</param>
    /// <param name="options">The token URL, client and scopes. Nothing is added when null.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static IHttpClientBuilder AddStandardClientCredentials(
        this IHttpClientBuilder builder,
        ClientCredentialsOptions? options)
    {
        if (options is null || Uri.TryCreate(options.TokenUrl, UriKind.Absolute, out _) is false)
            throw new InvalidOperationException($"Dependency '{builder.Name}' needs a ClientCredentials section with an absolute TokenUrl.");

        if (options.ClientId.HasValue() is false || options.ClientSecret.HasValue() is false)
            throw new InvalidOperationException($"Dependency '{builder.Name}' ClientCredentials needs both ClientId and ClientSecret.");

        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.TryAddSingleton<ClientCredentialsTokenCache>();
        builder.Services.AddHttpClient(ClientCredentialsTokenCache.TokenEndpointClientName, client => client.Timeout = TimeSpan.FromSeconds(10));

        var name = builder.Name;

        return builder.AddHttpMessageHandler(provider => new ClientCredentialsHandler(provider.GetRequiredService<ClientCredentialsTokenCache>(), name, options));
    }

    /// <summary>
    /// Returns the dependency configured under <paramref name="name"/>, or throws naming the missing key.
    /// </summary>
    public static HttpDependencyOptions GetRequired(
        this IReadOnlyDictionary<string, HttpDependencyOptions> dependencies,
        string name)
    {
        return dependencies.TryGetValue(name, out var dependency)
            ? dependency
            : throw new InvalidOperationException($"Dependency '{name}' is not configured in the 'HttpDependencies' section.");
    }
}
