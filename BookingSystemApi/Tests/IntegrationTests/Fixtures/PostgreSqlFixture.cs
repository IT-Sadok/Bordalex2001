using Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace Tests.IntegrationTests.Fixtures;

public class PostgreSqlFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container =
        new PostgreSqlBuilder("postgres:16.15-alpine")
            .WithDatabase("BookingSystemTestsDb")
            .WithUsername("test_user")
            .WithPassword("test_password")
            .Build();

    public ServiceProvider Services { get; private set; } = null!;

    public string ConnectionString => _container.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = ConnectionString,
                ["JwtSettings:Issuer"] = "BookingSystemTests",
                ["JwtSettings:Audience"] = "BookingSystemTests",
                ["JwtSettings:Key"] = "BookingSystemIntegrationTestsSecretKey123!"
            })
            .Build();

        var services = new ServiceCollection();

        services.AddLogging();
        services.AddInfrastructure(configuration);

        Services = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true });
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (Services is not null)
            {
                await Services.DisposeAsync();
            }
        }
        finally
        {
            await _container.DisposeAsync();
        }
    }
}
