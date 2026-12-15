using System;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Aurore.Foundation.AspNetCore.HttpDependencies.Configuration;
using Aurore.Foundation.Core.HttpDependencies.Models;
using Aurore.Foundation.Tests.AspNetCore.Support;
using Microsoft.Extensions.DependencyInjection;

namespace Aurore.Foundation.Tests.AspNetCore.HttpDependencies.Configuration;

[Trait("Feature", "HTTP dependency registration")]
public sealed class ResilienceRegistrationTests
{
    private static readonly HttpDependencyOptions _dependency = new()
    {
        BaseUrl = "https://inventory.example",
        PropagateCorrelationId = false,
    };

    [Fact(DisplayName = "The resilience of a dependency can be changed at registration")]
    public async Task ResilienceCanBeChanged()
    {
        // Arrange
        var upstream = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        var services = new ServiceCollection();
        services.AddStandardHttpDependency("inventory", _dependency, resilience =>
            {
                resilience.Retry.MaxRetryAttempts = 1;
                resilience.Retry.Delay = TimeSpan.Zero;
            })
            .ConfigurePrimaryHttpMessageHandler(() => upstream);
        using var provider = services.BuildServiceProvider();
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("inventory");

        // Act
        using var response = await client.GetAsync(new Uri("items", UriKind.Relative), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(2, upstream.Requests.Count);
    }
}
