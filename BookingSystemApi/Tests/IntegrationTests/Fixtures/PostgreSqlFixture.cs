using Infrastructure;
using Infrastructure.Consts;
using Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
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

        await InitializeDatabaseAsync();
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

    private async Task InitializeDatabaseAsync()
    {
        await using var scope = Services.CreateAsyncScope();

        var dbContext = scope.ServiceProvider
            .GetRequiredService<AppDbContext>();

        await dbContext.Database.MigrateAsync();

        var roleManager = scope.ServiceProvider
            .GetRequiredService<RoleManager<IdentityRole>>();

        if (!await roleManager.RoleExistsAsync(Roles.Client))
        {
            var result = await roleManager
                .CreateAsync(new IdentityRole(Roles.Client));

            if (!result.Succeeded)
            {
                var errors = string.Join("; ", 
                    result.Errors.Select(e => e.Description));

                throw new InvalidOperationException(
                    $"Failed to create test role '{Roles.Client}': {errors}");
            }
        }
    }
}
