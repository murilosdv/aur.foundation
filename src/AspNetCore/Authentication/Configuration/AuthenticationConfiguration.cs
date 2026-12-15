using System;
using System.Security.Claims;
using Aurore.Foundation.AspNetCore.Authentication.Constants;
using Aurore.Foundation.AspNetCore.Authentication.Handlers;
using Aurore.Foundation.AspNetCore.Authentication.Models;
using Aurore.Foundation.AspNetCore.Authentication.Services;
using Aurore.Foundation.Core.Authentication.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;

namespace Aurore.Foundation.AspNetCore.Authentication.Configuration;

/// <summary>
/// Registers authentication and authorization: JWT Bearer, and API keys when clients are configured.
/// </summary>
public static class AuthenticationConfiguration
{
    /// <summary>
    /// JWT Bearer (Authorization: Bearer &lt;token&gt;) always; API keys too when at least one client is configured.
    /// With both, every RequireAuthorization()/RequireScopes()/RequireRoles() accepts either kind of caller. Roles from the
    /// token are normalized to standard role claims according to IdentityProviderOptions.Provider.
    /// Pin one with RequireJwtBearerAuthentication() or RequireApiKeyAuthentication() on the endpoint or group.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="identityProvider">The identity provider that issues the tokens: authority, audience, provider kind and clock skew.</param>
    /// <param name="apiKeys">The API key clients. With none configured the API key scheme is not added.</param>
    /// <param name="configure">Optional: adds to the authentication, for example another scheme with <c>auth => auth.AddScheme&lt;TOptions, THandler&gt;("Partner", null)</c>.</param>
    /// <returns>The same service collection, for chaining.</returns>
    public static IServiceCollection AddStandardAuthConfiguration(
        this IServiceCollection services,
        IdentityProviderOptions identityProvider,
        ApiKeysOptions apiKeys,
        Action<AuthenticationBuilder>? configure = null)
    {
        var useApiKeys = apiKeys.Clients.Count > 0;
        var defaultScheme = useApiKeys ? AuthenticationDefaults.BearerOrApiKeyScheme : JwtBearerDefaults.AuthenticationScheme;

        var builder = services
            .AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = defaultScheme;
                options.DefaultChallengeScheme = defaultScheme;
            })
            .AddJwtBearer(options =>
            {
                options.Authority = identityProvider.AuthorityUrl;
                options.Audience = identityProvider.Audience;
                options.RequireHttpsMetadata = identityProvider.RequireHttpsMetadata;
                options.TokenValidationParameters.ClockSkew = TimeSpan.FromSeconds(identityProvider.ClockSkewSeconds);
            });

        // After every Configure of the application: the role mapping wraps whatever events it set, instead of being replaced by them.
        services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
        {
            var events = options.Events ??= new JwtBearerEvents();
            var next = events.OnTokenValidated;

            events.OnTokenValidated = context =>
            {
                if (context.Principal?.Identity is ClaimsIdentity identity)
                    RoleClaimsMapper.Map(identity, identityProvider.Provider, identityProvider.Audience);

                return next(context);
            };
        });

        services.AddAuthorization();

        if (useApiKeys)
        {
            builder
                .AddStandardApiKeyAuthentication(apiKeys)
                .AddPolicyScheme(AuthenticationDefaults.BearerOrApiKeyScheme, "Bearer token or API key", options =>
                {
                    options.ForwardDefaultSelector = context => context.Request.Headers.ContainsKey(apiKeys.HeaderName)
                        ? ApiKeyDefaults.AuthenticationScheme
                        : JwtBearerDefaults.AuthenticationScheme;
                });
        }

        configure?.Invoke(builder);

        return services;
    }

    /// <summary>
    /// Adds the API key scheme, reading the key from the configured header and matching it against the configured
    /// clients.
    /// </summary>
    /// <param name="builder">The authentication builder.</param>
    /// <param name="apiKeys">The header to read the key from and the clients the keys belong to.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static AuthenticationBuilder AddStandardApiKeyAuthentication(
        this AuthenticationBuilder builder,
        ApiKeysOptions apiKeys)
    {
        return builder.AddScheme<ApiKeyAuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(ApiKeyDefaults.AuthenticationScheme, options =>
        {
            options.HeaderName = apiKeys.HeaderName;
            options.Clients = apiKeys.Clients;
        });
    }
}
