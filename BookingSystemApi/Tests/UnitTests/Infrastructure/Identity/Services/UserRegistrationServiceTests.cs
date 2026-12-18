using Infrastructure.Consts;
using Infrastructure.Identity;
using Infrastructure.Persistence.Transactions;
using Microsoft.AspNetCore.Identity;
using Moq;

namespace Tests.UnitTests.Infrastructure.Identity.Services;

public class UserRegistrationServiceTests
{
    private readonly Mock<UserManager<AppUser>> _userManagerMock;
    private readonly Mock<RoleManager<IdentityRole>> _roleManagerMock;
    private readonly Mock<ITransactionManager> _transactionManagerMock;
    private readonly UserRegistrationService _service;

    public UserRegistrationServiceTests()
    {
        var userStoreMock = new Mock<IUserStore<AppUser>>();
        var roleStoreMock = new Mock<IRoleStore<IdentityRole>>();

        _userManagerMock = new Mock<UserManager<AppUser>>(userStoreMock.Object, null!, null!, null!, null!, null!, null!, null!, null!);

        _roleManagerMock = new Mock<RoleManager<IdentityRole>>(roleStoreMock.Object, null!, null!, null!, null!);

        _transactionManagerMock = new Mock<ITransactionManager>();

        _transactionManagerMock
            .Setup(tm => tm.ExecuteAsync(
                It.IsAny<Func<CancellationToken, Task<Guid>>>(),
                It.IsAny<Func<CancellationToken, Task<bool>>>(),
                It.IsAny<CancellationToken>()))
            .Returns((
                Func<CancellationToken, Task<Guid>> operation,
                Func<CancellationToken, Task<bool>> verifySucceeded,
                CancellationToken ct) => operation(ct));

        _service = new UserRegistrationService(
            _userManagerMock.Object,
            _roleManagerMock.Object,
            _transactionManagerMock.Object);
    }

    [Fact]
    public async Task RegisterAsync_WhenUserAlreadyExists_ThrowsException()
    {
        var email = "existing@example.com";
        var password = "Password123!";
        var ct = TestContext.Current.CancellationToken;

        _userManagerMock
            .Setup(um => um.FindByEmailAsync(email))
            .ReturnsAsync(new AppUser { Email = email });

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _service.RegisterAsync(
                email,
                password,
                null,
                null,
                ct));

        Assert.Equal("User with this email already exists.", exception.Message);

        _userManagerMock.Verify(
            um => um.CreateAsync(
                It.IsAny<AppUser>(),
                It.IsAny<string>()),
            Times.Never);
        _roleManagerMock.Verify(
            rm => rm.RoleExistsAsync(It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task RegisterAsync_WhenValidData_CreatesUserSuccessfully()
    {
        var email = "test@example.com";
        var password = "Password123!";
        var ct = TestContext.Current.CancellationToken;

        AppUser? createdUser = null;

        _userManagerMock
            .Setup(um => um.FindByEmailAsync(email))
            .ReturnsAsync((AppUser?)null);
        _userManagerMock
            .Setup(um => um.CreateAsync(It.IsAny<AppUser>(), password))
            .Callback<AppUser, string>((user, _) =>
            {
                createdUser = user;
            })
            .ReturnsAsync(IdentityResult.Success);
        _roleManagerMock
            .Setup(rm => rm.RoleExistsAsync(Roles.Client))
            .ReturnsAsync(true);
        _userManagerMock
            .Setup(um => um.AddToRoleAsync(It.IsAny<AppUser>(), Roles.Client))
            .ReturnsAsync(IdentityResult.Success);

        var result = await _service.RegisterAsync(
            email,
            password,
            "Test User",
            null,
            ct);

        Assert.NotNull(createdUser);
        Assert.NotEqual(Guid.Empty, result);
        Assert.Equal(result.ToString(), createdUser.Id);

        _userManagerMock.Verify(
            um => um.CreateAsync(
                It.Is<AppUser>(u =>
                    u.Email == email &&
                    u.UserName == email &&
                    u.DisplayName == "Test User" &&
                    u.DateOfBirth == DateOnly.MinValue),
                password),
            Times.Once);
        _userManagerMock.Verify(
            um => um.AddToRoleAsync(
                It.Is<AppUser>(u => ReferenceEquals(u, createdUser)),
                Roles.Client),
            Times.Once);
        _transactionManagerMock.Verify(
            tm => tm.ExecuteAsync(
                It.IsAny<Func<CancellationToken, Task<Guid>>>(),
                It.IsAny<Func<CancellationToken, Task<bool>>>(),
                ct),
            Times.Once);
    }

    [Fact]
    public async Task RegisterAsync_WhenUserCreationFails_ThrowsException()
    {
        var email = "fail@example.com";
        var password = "111";
        var ct = TestContext.Current.CancellationToken;

        _userManagerMock
            .Setup(um => um.FindByEmailAsync(email))
            .ReturnsAsync((AppUser?)null);
        _roleManagerMock
            .Setup(rm => rm.RoleExistsAsync(Roles.Client))
            .ReturnsAsync(true);
        _userManagerMock
            .Setup(um => um.CreateAsync(It.IsAny<AppUser>(), password))
            .ReturnsAsync(IdentityResult.Failed(
                new IdentityError
                {
                    Description = "Password too weak."
                }));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _service.RegisterAsync(
                email,
                password,
                null,
                null,
                ct));

        Assert.Contains("Password too weak.", exception.Message);

        _userManagerMock.Verify(
            um => um.AddToRoleAsync(
                It.IsAny<AppUser>(),
                It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task RegisterAsync_WhenClientRoleDoesNotExist_ThrowsException()
    {
        var email = "norole@example.com";
        var password = "Password123!";
        var ct = TestContext.Current.CancellationToken;

        _userManagerMock
            .Setup(um => um.FindByEmailAsync(email))
            .ReturnsAsync((AppUser?)null);
        _roleManagerMock
            .Setup(rm => rm.RoleExistsAsync(Roles.Client))
            .ReturnsAsync(false);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _service.RegisterAsync(
                email,
                password,
                null,
                null,
                ct));

        Assert.Equal($"Required role '{Roles.Client}' does not exist.", exception.Message);

        _userManagerMock.Verify(
            um => um.AddToRoleAsync(
                It.IsAny<AppUser>(),
                Roles.Client),
            Times.Never);
        _userManagerMock.Verify(
            um => um.CreateAsync(
                It.IsAny<AppUser>(),
                It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task RegisterAsync_WhenRoleAssignmentFails_ThrowsException()
    {
        var email = "rolefail@example.com";
        var password = "Password123!";
        var ct = TestContext.Current.CancellationToken;

        _userManagerMock
            .Setup(um => um.FindByEmailAsync(email))
            .ReturnsAsync((AppUser?)null);
        _userManagerMock
            .Setup(um => um.CreateAsync(It.IsAny<AppUser>(), password))
            .ReturnsAsync(IdentityResult.Success);
        _roleManagerMock
            .Setup(rm => rm.RoleExistsAsync(Roles.Client))
            .ReturnsAsync(true);
        _userManagerMock
            .Setup(um => um.AddToRoleAsync(It.IsAny<AppUser>(), Roles.Client))
            .ReturnsAsync(IdentityResult.Failed(
                new IdentityError
                {
                    Description = "Role assignment failed."
                }));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _service.RegisterAsync(
                email,
                password,
                null,
                null,
                ct));

        Assert.Contains("Role assignment failed.", exception.Message);
    }

    [Fact]
    public async Task RegisterAsync_WhenOperationIsRetried_UsesSameUserId()
    {
        var email = "retry@example.com";
        var password = "Password123!";
        var ct = TestContext.Current.CancellationToken;

        var createdUsers = new List<AppUser>();

        _userManagerMock
            .Setup(um => um.FindByEmailAsync(email))
            .ReturnsAsync((AppUser?)null);
        _roleManagerMock
            .Setup(rm => rm.RoleExistsAsync(Roles.Client))
            .ReturnsAsync(true);
        _userManagerMock
            .Setup(um => um.CreateAsync(It.IsAny<AppUser>(), password))
            .Callback<AppUser, string>((user, _) =>
            {
                createdUsers.Add(user);
            })
            .ReturnsAsync(IdentityResult.Success);
        _userManagerMock
            .Setup(um => um.AddToRoleAsync(It.IsAny<AppUser>(), Roles.Client))
            .ReturnsAsync(IdentityResult.Success);
        _transactionManagerMock
            .Setup(tm => tm.ExecuteAsync(
                It.IsAny<Func<CancellationToken, Task<Guid>>>(),
                It.IsAny<Func<CancellationToken, Task<bool>>>(),
                It.IsAny<CancellationToken>()))
            .Returns(async (
                Func<CancellationToken, Task<Guid>> operation,
                Func<CancellationToken, Task<bool>> verifySucceeded,
                CancellationToken token) =>
            {
                await operation(token);

                return await operation(token);
            });

        var result = await _service.RegisterAsync(
            email,
            password,
            "Retry User",
            null,
            ct);

        Assert.Equal(2, createdUsers.Count);
        Assert.NotSame(createdUsers[0], createdUsers[1]);
        Assert.Equal(createdUsers[0].Id, createdUsers[1].Id);
        Assert.NotEqual(Guid.Empty, result);
        Assert.Equal(result.ToString(), createdUsers[0].Id);

        _userManagerMock.Verify(
            um => um.CreateAsync(
                It.IsAny<AppUser>(),
                password),
            Times.Exactly(2));
        _userManagerMock.Verify(
            um => um.AddToRoleAsync(
                It.IsAny<AppUser>(),
                Roles.Client),
            Times.Exactly(2));
        _transactionManagerMock.Verify(
            tm => tm.ExecuteAsync(
                It.IsAny<Func<CancellationToken, Task<Guid>>>(),
                It.IsAny<Func<CancellationToken, Task<bool>>>(),
                ct),
            Times.Once);
    }

    [Fact]
    public async Task RegisterAsync_WhenUserExistsWithClientRole_VerificationReturnsTrue()
    {
        var email = "verify@example.com";
        var password = "Password123!";
        var ct = TestContext.Current.CancellationToken;

        AppUser? createdUser = null;
        bool? verificationResult = null;

        _userManagerMock
            .Setup(um => um.FindByEmailAsync(email))
            .ReturnsAsync((AppUser?)null);
        _roleManagerMock
            .Setup(rm => rm.RoleExistsAsync(Roles.Client))
            .ReturnsAsync(true);
        _userManagerMock
            .Setup(um => um.CreateAsync(It.IsAny<AppUser>(), password))
            .Callback<AppUser, string>((user, _) =>
            {
                createdUser = user;
            })
            .ReturnsAsync(IdentityResult.Success);
        _userManagerMock
            .Setup(um => um.AddToRoleAsync(
                It.IsAny<AppUser>(), Roles.Client))
            .ReturnsAsync(IdentityResult.Success);
        _userManagerMock
            .Setup(um => um.FindByIdAsync(It.IsAny<string>()))
            .ReturnsAsync((string id) =>
                createdUser is not null && createdUser.Id == id
                    ? createdUser
                    : null);
        _userManagerMock
            .Setup(um => um.IsInRoleAsync(
                It.IsAny<AppUser>(), Roles.Client))
            .ReturnsAsync(true);
        _transactionManagerMock
            .Setup(tm => tm.ExecuteAsync(
                It.IsAny<Func<CancellationToken, Task<Guid>>>(),
                It.IsAny<Func<CancellationToken, Task<bool>>>(),
                It.IsAny<CancellationToken>()))
            .Returns(async (
                Func<CancellationToken, Task<Guid>> operation,
                Func<CancellationToken, Task<bool>> verifySucceeded,
                CancellationToken token) =>
            {
                var userId = await operation(token);

                verificationResult = await verifySucceeded(token);

                return userId;
            });

        var result = await _service.RegisterAsync(
            email,
            password,
            "Verification User",
            null,
            ct);

        Assert.NotNull(createdUser);
        Assert.NotEqual(Guid.Empty, result);
        Assert.Equal(result.ToString(), createdUser.Id);
        Assert.True(verificationResult);

        _userManagerMock.Verify(
            um => um.FindByIdAsync(result.ToString()),
            Times.Once);
        _userManagerMock.Verify(
            um => um.IsInRoleAsync(
                It.Is<AppUser>(u => ReferenceEquals(u, createdUser)),
                Roles.Client),
            Times.Once);
    }

    [Fact]
    public async Task RegisterAsync_WhenUserDoesNotExist_VerificationReturnsFalse()
    {
        var email = "missing@example.com";
        var password = "Password123!";
        var ct = TestContext.Current.CancellationToken;

        bool? verificationResult = null;

        _userManagerMock
            .Setup(um => um.FindByEmailAsync(email))
            .ReturnsAsync((AppUser?)null);
        _roleManagerMock
            .Setup(rm => rm.RoleExistsAsync(Roles.Client))
            .ReturnsAsync(true);
        _userManagerMock
            .Setup(um => um.CreateAsync(It.IsAny<AppUser>(), password))
            .ReturnsAsync(IdentityResult.Success);
        _userManagerMock
            .Setup(um => um.AddToRoleAsync(It.IsAny<AppUser>(), Roles.Client))
            .ReturnsAsync(IdentityResult.Success);
        _userManagerMock
            .Setup(um => um.FindByIdAsync(It.IsAny<string>()))
            .ReturnsAsync((AppUser?)null);
        _transactionManagerMock
            .Setup(tm => tm.ExecuteAsync(
                It.IsAny<Func<CancellationToken, Task<Guid>>>(),
                It.IsAny<Func<CancellationToken, Task<bool>>>(),
                It.IsAny<CancellationToken>()))
            .Returns(async (
                Func<CancellationToken, Task<Guid>> operation,
                Func<CancellationToken, Task<bool>> verifySucceeded,
                CancellationToken token) =>
            {
                var userId = await operation(token);

                verificationResult = await verifySucceeded(token);

                return userId;
            });

        var result = await _service.RegisterAsync(
            email,
            password,
            "Missing User",
            null,
            ct);

        Assert.False(verificationResult);

        _userManagerMock.Verify(
            um => um.FindByIdAsync(result.ToString()),
            Times.Once);
        _userManagerMock.Verify(
            um => um.IsInRoleAsync(
                It.IsAny<AppUser>(),
                It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task RegisterAsync_WhenUserExistsWithoutClientRole_VerificationReturnsFalse()
    {
        var email = "withoutrole@example.com";
        var password = "Password123!";
        var ct = TestContext.Current.CancellationToken;

        AppUser? createdUser = null;
        bool? verificationResult = null;

        _userManagerMock
            .Setup(um => um.FindByEmailAsync(email))
            .ReturnsAsync((AppUser?)null);
        _roleManagerMock
            .Setup(rm => rm.RoleExistsAsync(Roles.Client))
            .ReturnsAsync(true);
        _userManagerMock
            .Setup(um => um.CreateAsync(It.IsAny<AppUser>(), password))
            .Callback<AppUser, string>((user, _) =>
            {
                createdUser = user;
            })
            .ReturnsAsync(IdentityResult.Success);
        _userManagerMock
            .Setup(um => um.AddToRoleAsync(It.IsAny<AppUser>(), Roles.Client))
            .ReturnsAsync(IdentityResult.Success);
        _userManagerMock
            .Setup(um => um.FindByIdAsync(It.IsAny<string>()))
            .ReturnsAsync((string id) =>
                createdUser is not null && createdUser.Id == id
                    ? createdUser
                    : null);
        _userManagerMock
            .Setup(um => um.IsInRoleAsync(It.IsAny<AppUser>(), Roles.Client))
            .ReturnsAsync(false);
        _transactionManagerMock
            .Setup(tm => tm.ExecuteAsync(
                It.IsAny<Func<CancellationToken, Task<Guid>>>(),
                It.IsAny<Func<CancellationToken, Task<bool>>>(),
                It.IsAny<CancellationToken>()))
            .Returns(async (
                Func<CancellationToken, Task<Guid>> operation,
                Func<CancellationToken, Task<bool>> verifySucceeded,
                CancellationToken token) =>
            {
                var userId = await operation(token);

                verificationResult = await verifySucceeded(token);

                return userId;
            });

        var result = await _service.RegisterAsync(
            email,
            password,
            "User Without Role",
            null,
            ct);

        Assert.NotNull(createdUser);
        Assert.NotEqual(Guid.Empty, result);
        Assert.Equal(result.ToString(), createdUser.Id);
        Assert.False(verificationResult);

        _userManagerMock.Verify(
            um => um.FindByIdAsync(result.ToString()),
            Times.Once);
        _userManagerMock.Verify(
            um => um.IsInRoleAsync(
                It.Is<AppUser>(u => ReferenceEquals(u, createdUser)),
                Roles.Client),
            Times.Once);
    }

    [Fact]
    public async Task RegisterAsync_WhenCancellationRequested_ThrowsOperationCancelledException()
    {
        var email = "cancelled@example.com";
        var password = "Password123!";

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var ct = cts.Token;

        var exception = await Assert.ThrowsAsync<OperationCanceledException>(
            () => _service.RegisterAsync(
                email,
                password,
                null,
                null,
                ct));

        Assert.Equal(ct, exception.CancellationToken);

        _transactionManagerMock.Verify(
            tm => tm.ExecuteAsync(
                It.IsAny<Func<CancellationToken, Task<Guid>>>(),
                It.IsAny<Func<CancellationToken, Task<bool>>>(),
                It.IsAny<CancellationToken>()),
            Times.Never);

        _userManagerMock.Verify(
            um => um.FindByEmailAsync(It.IsAny<string>()),
            Times.Never);

        _roleManagerMock.Verify(
            rm => rm.RoleExistsAsync(It.IsAny<string>()),
            Times.Never);

        _userManagerMock.Verify(
            um => um.CreateAsync(
                It.IsAny<AppUser>(),
                It.IsAny<string>()),
            Times.Never);

        _userManagerMock.Verify(
            um => um.AddToRoleAsync(
                It.IsAny<AppUser>(),
                It.IsAny<string>()),
            Times.Never);
    }
}
