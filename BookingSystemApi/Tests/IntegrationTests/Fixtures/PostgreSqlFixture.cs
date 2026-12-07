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

    public string ConnectionString => _container.GetConnectionString();

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();
}
