using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Aurore.Foundation.AspNetCore.MinimalApis;
using Aurore.Foundation.Core.Application.Models;
using Aurore.Foundation.Core.Authentication.Models;
using Aurore.Foundation.OpenApi.Extensions;
using Aurore.Foundation.OpenApi.Scalar.Extensions;
using Aurore.Foundation.Tests.Shared.Hosting;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Scalar.AspNetCore;

namespace Aurore.Foundation.Tests.OpenApi.Scalar.Documents;

[Trait("Feature", "Scalar")]
public sealed class ScalarTests
{
    private static readonly IdentityProviderOptions _identity = new()
    {
        AuthorityUrl = "https://idp.example.com/realms/test",
        Audience = "api",
        Scopes = new Dictionary<string, string> { ["api.read"] = "Read" }
    };

    private static readonly MinimalEndpointVersion[] _versions = [1, new(2, true)];

    [Fact(DisplayName = "The page is preconfigured for OAuth2 sign-in with PKCE and the client id of the documentation")]
    public async Task PageCarriesTheOAuth2Configuration()
    {
        // Arrange
        await using var app = await StartAsync(new ApiDocsOptions { OAuthClientId = "api-docs" });

        // Act
        var html = await app.Client.GetStringAsync("/scalar/", TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("api-docs", html);
        Assert.Contains("OAuth2", html);
        Assert.Contains("SHA-256", html);
    }

    [Fact(DisplayName = "Without a client id the page carries no sign-in configuration")]
    public async Task WithoutAClientIdThereIsNoSignIn()
    {
        // Arrange
        await using var app = await StartAsync(new ApiDocsOptions());

        // Act
        var html = await app.Client.GetStringAsync("/scalar/", TestContext.Current.CancellationToken);

        // Assert
        Assert.DoesNotContain("SHA-256", html);
    }

    [Fact(DisplayName = "The page lists one document per version, and marks the deprecated ones")]
    public async Task PageListsTheVersions()
    {
        // Arrange
        await using var app = await StartAsync(new ApiDocsOptions());

        // Act
        var html = await app.Client.GetStringAsync("/scalar/", TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("Version 1", html);
        Assert.Contains("Version 2 (deprecated)", html);
        Assert.Contains("openapi/v1.json", html);
        Assert.Contains("openapi/v2.json", html);
    }

    [Fact(DisplayName = "An identity provider on plain HTTP is a trusted local origin, so the sign-in works without HTTPS")]
    public async Task HttpIdentityProviderIsTrusted()
    {
        // Arrange
        var identity = _identity with { AuthorityUrl = "http://idp.dev.internal:8080/realms/test" };
        await using var app = await StartAsync(new ApiDocsOptions { OAuthClientId = "api-docs" }, identity);

        // Act
        var html = await app.Client.GetStringAsync("/scalar/", TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("trustedLocalOrigins", html);
        Assert.Contains("http://idp.dev.internal:8080", html);
        Assert.DoesNotContain("http://idp.dev.internal:8080/realms", html);
    }

    [Fact(DisplayName = "An identity provider on HTTPS needs no trusted local origin")]
    public async Task HttpsIdentityProviderIsNotTrusted()
    {
        // Arrange
        await using var app = await StartAsync(new ApiDocsOptions { OAuthClientId = "api-docs" });

        // Act
        var html = await app.Client.GetStringAsync("/scalar/", TestContext.Current.CancellationToken);

        // Assert
        Assert.DoesNotContain("trustedLocalOrigins", html);
    }

    [Fact(DisplayName = "The standard HTTP clients are curl (the default), C# and JavaScript")]
    public async Task StandardHttpClientsAreCurlCSharpAndJavaScript()
    {
        // Arrange
        await using var app = await StartAsync(new ApiDocsOptions(), configure: x => x.WithStandardHttpClients());

        // Act
        var html = await app.Client.GetStringAsync("/scalar/", TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("\"httpClients\":[\"shell/curl\",\"csharp/*\",\"js/*\"]", html);
        Assert.Contains("\"defaultHttpClient\":\"shell/curl\"", html);
    }

    private static Task<TestApp> StartAsync(
        ApiDocsOptions apiDocs,
        IdentityProviderOptions? identity = null,
        Func<ScalarOptions, ScalarOptions>? configure = null)
    {
        return TestApp.StartAsync(
            builder =>
            {
                builder.ConfigureStandardScalarDocuments(_versions);

                foreach (var version in _versions)
                    builder.Services.AddOpenApi(OpenApiExtensions.DocumentName(version.Number));
            },
            app =>
            {
                app.MapOpenApi();
                app.MapScalarApiReference(options =>
                    (configure ?? (x => x))(options.WithStandardAuthentication(identity ?? _identity, apiDocs)));
            });
    }
}
