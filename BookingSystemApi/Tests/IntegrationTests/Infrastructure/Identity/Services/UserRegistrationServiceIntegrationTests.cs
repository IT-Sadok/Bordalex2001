using Application.Features.Users.Interfaces;
using global::Infrastructure.Consts;
using global::Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Tests.IntegrationTests.Fixtures;

namespace Tests.IntegrationTests.Infrastructure.Identity.Services;

[Trait("Category", "Integration")]
public class UserRegistrationServiceIntegrationTests(PostgreSqlFixture fixture)
    : IClassFixture<PostgreSqlFixture>
{
    [Fact]
    public async Task RegisterAsync_WhenRegistrationSucceeds_CommitsTransaction()
    {
        var email = $"client-{Guid.NewGuid():N}@example.com";
        var password = "TestPassword123!";
        var displayName = "Test Client";
        var dateOfBirth = new DateOnly(2000, 1, 1);
        var ct = TestContext.Current.CancellationToken;

        Guid userId;

        await using var scope = fixture.Services.CreateAsyncScope();

        var service = scope.ServiceProvider.GetRequiredService<IUserRegistrationService>();

        userId = await service.RegisterAsync(email, password, displayName, dateOfBirth, ct);

        await using var verificationScope = fixture.Services.CreateAsyncScope();

        var userManager = verificationScope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();

        var user = await userManager.FindByIdAsync(userId.ToString());

        Assert.NotEqual(Guid.Empty, userId);
        Assert.NotNull(user);
        Assert.Equal(email, user.Email);
        Assert.Equal(displayName, user.DisplayName);
        Assert.Equal(dateOfBirth, user.DateOfBirth);
        Assert.True(await userManager.IsInRoleAsync(user, Roles.Client));
    }

    private async Task ExecuteSqlAsync(string sql, CancellationToken ct = default)
    {
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);

        await connection.OpenAsync(ct);

        await using var command = new NpgsqlCommand(sql, connection);

        await command.ExecuteNonQueryAsync(ct);
    }

    private async Task CreateRoleAssignmentFailureTriggerAsync(CancellationToken ct = default)
    {
        const string sql = """
            CREATE OR REPLACE FUNCTION fail_role_assignment()
            RETURNS TRIGGER AS $$
            BEGIN
                IF EXISTS (
                    SELECT 1
                    FROM "AspNetUsers"
                    WHERE "Id" = NEW."UserId"
                        AND "Email" LIKE 'rollback-%'
                ) THEN
                    RAISE EXCEPTION 
                        'Simulated role assignment failure.';
                END IF;

                RETURN NEW;
            END;
            $$ LANGUAGE plpgsql;

            CREATE TRIGGER trg_fail_role_assignment
            BEFORE INSERT ON "AspNetUserRoles"
            FOR EACH ROW
            EXECUTE FUNCTION fail_role_assignment();
            """;

        await ExecuteSqlAsync(sql, ct);
    }

    private async Task RemoveRoleAssignmentFailureTriggerAsync(CancellationToken ct = default)
    {
        const string sql = """
            DROP TRIGGER IF EXISTS trg_fail_role_assignment 
            ON "AspNetUserRoles";

            DROP FUNCTION IF EXISTS fail_role_assignment();
            """;

        await ExecuteSqlAsync(sql, ct);
    }

    [Fact]
    public async Task RegisterAsync_WhenRoleAssignmentFails_RollsBackTransaction()
    {
        var email = $"rollback-{Guid.NewGuid():N}@example.com";
        var password = "TestPassword123!";
        var displayName = "Rollback Client";
        var dateOfBirth = new DateOnly(2000, 1, 1);
        var ct = TestContext.Current.CancellationToken;

        try
        {
            await CreateRoleAssignmentFailureTriggerAsync(ct);

            await using var scope = fixture.Services.CreateAsyncScope();

            var service = scope.ServiceProvider.GetRequiredService<IUserRegistrationService>();

            var exception = await Assert.ThrowsAsync<DbUpdateException>(
                () => service.RegisterAsync(email, password, displayName, dateOfBirth, ct));

            var postgresException = Assert.IsType<PostgresException>(exception.InnerException);

            Assert.Equal("P0001", postgresException.SqlState);
            Assert.Equal("Simulated role assignment failure.", postgresException.MessageText);

            await using var verificationScope = fixture.Services.CreateAsyncScope();

            var userManager = verificationScope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();

            var user = await userManager.FindByEmailAsync(email);

            Assert.Null(user);
        }
        finally
        {
            await RemoveRoleAssignmentFailureTriggerAsync(CancellationToken.None);
        }
    }
}