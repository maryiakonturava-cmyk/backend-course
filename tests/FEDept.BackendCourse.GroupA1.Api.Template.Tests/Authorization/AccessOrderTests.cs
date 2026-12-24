using System.Net;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Authentication;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence;
using FEDept.BackendCourse.GroupA1.Api.Template.Tests.Auth;
using FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static FEDept.BackendCourse.GroupA1.Api.Template.Tests.Authorization.AuthorizationTestKit;
using static FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac.RbacTestKit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Authorization;

// which problem wins when a request has several
public sealed class AccessOrderTests(RegistrationTestFactory factory) : IClassFixture<RegistrationTestFactory>
{
    [Fact]
    public async Task NoSession_ForeignOrigin_Returns401()
    {
        using var app = factory.WithTestControllers();
        using var client = AuthTestKit.CreateClient(app);
        var target = Guid.NewGuid();

        using var response = await PostAsync(client, $"/test/rbac/users/{target}", null, ForeignOrigin);

        await AssertErrorAsync(response, HttpStatusCode.Unauthorized, "invalid_session");
        Assert.Equal(0, RbacProtectedTestController.CallsFor(target));
    }

    [Fact]
    public async Task ExpiredToken_ForeignOrigin_Returns401()
    {
        var user = await CreateUserWithRolesAsync(factory.Services, RbacCatalog.UserRole);
        using var app = factory.WithTestControllers();
        using var client = AuthTestKit.CreateClient(app);
        var token = factory.Services.GetRequiredService<ITokenService>().Issue(user.Id, DateTimeOffset.UtcNow.AddMinutes(-16)).AccessToken;

        using var response = await PostAsync(client, $"/test/rbac/users/{user.Id}", $"access_token={token}", ForeignOrigin);

        await AssertErrorAsync(response, HttpStatusCode.Unauthorized, "invalid_session");
        Assert.Equal(0, RbacProtectedTestController.CallsFor(user.Id));
    }

    [Fact]
    public async Task UsersDown_ForeignOrigin_Returns503()
    {
        var user = await CreateUserWithRolesAsync(factory.Services, RbacCatalog.UserRole);
        using var app = factory.WithUsersDown();
        using var client = AuthTestKit.CreateClient(app);

        using var response = await PostAsync(client, $"/test/rbac/users/{user.Id}", factory.AccessCookie(user.Id), ForeignOrigin);

        await AssertErrorAsync(response, HttpStatusCode.ServiceUnavailable, "authorization_unavailable");
        Assert.Equal(0, RbacProtectedTestController.CallsFor(user.Id));
    }

    [Fact]
    public async Task NoPermission_ForeignOrigin_ReturnsCsrfRejected()
    {
        var user = await CreateUserWithRolesAsync(factory.Services);
        using var app = factory.WithTestControllers();
        using var client = AuthTestKit.CreateClient(app);

        using var response = await PostAsync(client, $"/test/rbac/users/{user.Id}", factory.AccessCookie(user.Id), ForeignOrigin);

        await AssertErrorAsync(response, HttpStatusCode.Forbidden, "csrf_rejected");
        Assert.Equal(0, RbacProtectedTestController.CallsFor(user.Id));
    }

    [Fact]
    public async Task NoPermission_UnknownId_ReturnsPermissionDenied()
    {
        var user = await CreateUserWithRolesAsync(factory.Services);
        using var app = factory.WithTestControllers();
        using var client = AuthTestKit.CreateClient(app);
        var target = Guid.NewGuid();

        using var response = await PostAsync(client, $"/test/rbac/users/{target}", factory.AccessCookie(user.Id));

        await AssertErrorAsync(response, HttpStatusCode.Forbidden, "permission_denied");
        Assert.Equal(0, RbacProtectedTestController.CallsFor(target));
    }

    [Fact]
    public async Task SameToken_RoleRemoved_Then_UserBlocked_Returns403Then401()
    {
        var user = await CreateUserWithRolesAsync(factory.Services, RbacCatalog.UserRole);
        using var app = factory.WithTestControllers();
        using var client = AuthTestKit.CreateClient(app);
        var cookie = factory.AccessCookie(user.Id);
        var path = $"/test/rbac/users/{user.Id}";

        using var allowed = await PostAsync(client, path, cookie);
        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().UserRoles
                .Where(link => link.UserId == user.Id)
                .ExecuteDeleteAsync();
        }

        using var withoutRole = await PostAsync(client, path, cookie);
        await AuthTestKit.SetStatusAsync(factory.Services, user.Id, UserStatus.Blocked);
        using var blocked = await PostAsync(client, path, cookie);

        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        await AssertErrorAsync(withoutRole, HttpStatusCode.Forbidden, "permission_denied");
        await AssertErrorAsync(blocked, HttpStatusCode.Unauthorized, "invalid_session");
        Assert.Equal(1, RbacProtectedTestController.CallsFor(user.Id));
    }

    [Fact]
    public async Task ForeignOriginLogin_UsesNoRateLimitPermit()
    {
        using var app = factory.WithSettings(new Dictionary<string, string?> { ["Login:LoginPermitPerMinute"] = "1" });
        using var client = AuthTestKit.CreateClient(app);

        using var foreign = await PostAsync(client, "/auth/login", null, ForeignOrigin);
        using var own = await PostAsync(client, "/auth/login", null);

        await AssertErrorAsync(foreign, HttpStatusCode.Forbidden, "csrf_rejected");
        Assert.NotEqual(HttpStatusCode.TooManyRequests, own.StatusCode);
    }

    [Fact]
    public async Task PublicPost_DamagedCookie_ForeignOrigin_ReturnsCsrfRejected()
    {
        using var client = AuthTestKit.CreateClient(factory);

        using var response = await PostAsync(client, "/auth/logout", "access_token=garbage", ForeignOrigin);

        await AssertErrorAsync(response, HttpStatusCode.Forbidden, "csrf_rejected");
    }
}
