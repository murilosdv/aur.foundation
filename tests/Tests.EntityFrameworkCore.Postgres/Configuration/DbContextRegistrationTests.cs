using Aurore.Foundation.EntityFrameworkCore.Postgres.Configuration;
using Aurore.Foundation.Tests.EntityFrameworkCore.Postgres.Support;
using Aurore.Foundation.Tests.EntityFrameworkCore.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Aurore.Foundation.Tests.EntityFrameworkCore.Postgres.Configuration;

[Trait("Feature", "Postgres DbContext registration")]
public sealed class DbContextRegistrationTests
{
    [Fact(DisplayName = "The Npgsql options of the application reach the provider")]
    public void NpgsqlOptionsReachTheProvider()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddStandardDbContext<TestDbContext>(PostgresFixture.Unreachable(), npgsql: o => o.CommandTimeout(42));

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        // Act
        var timeout = scope.ServiceProvider.GetRequiredService<TestDbContext>().Database.GetCommandTimeout();

        // Assert
        Assert.Equal(42, timeout);
    }
}
