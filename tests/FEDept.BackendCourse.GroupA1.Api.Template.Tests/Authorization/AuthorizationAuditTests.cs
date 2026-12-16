using System.Net;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;
using FEDept.BackendCourse.GroupA1.Api.Template.Tests.Auth;
using FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac;
using Xunit;
using static FEDept.BackendCourse.GroupA1.Api.Template.Tests.Authorization.AuthorizationTestKit;
using static FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac.RbacTestKit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Authorization;

public sealed class AuthorizationAuditTests(RegistrationTestFactory factory) : IClassFixture<RegistrationTestFactory>
{
    private readonly CapturingLoggerProvider _logs = new();

    [Theory]
    [InlineData(true, "rbac_version")]
    [InlineData(false, "rbac_snapshot")]
    public async Task PolicyUnavailable_Returns503_LogsDependency_HandlerNotCalled(bool failVersion, string category)
    {
        var user = await CreateUserWithRolesAsync(factory.Services, RbacCatalog.UserRole);
        using var app = factory.WithPolicyDown(failVersion, _logs);
        using var client = AuthTestKit.CreateClient(app);

        using var response = await SendAsync(client, HttpMethod.Get, $"/test/rbac/users/{user.Id}", factory.AccessCookie(user.Id));

        await AssertErrorAsync(response, HttpStatusCode.ServiceUnavailable, "authorization_unavailable");
        Assert.Equal(0, RbacProtectedTestController.CallsFor(user.Id));
        AssertLogged($"EventName=AccessRejected ActorUserId={user.Id} Permission=users Action=read", $"Result=unavailable Category={category}");
    }

    [Fact]
    public async Task NoPermission_LogsVersionAndCategory()
    {
        var user = await CreateUserWithRolesAsync(factory.Services, await CreateRoleAsync(factory.Services));
        var version = await GetVersionAsync(factory.Services);
        using var app = factory.WithLogs(_logs);
        using var client = AuthTestKit.CreateClient(app);

        using var response = await SendAsync(client, HttpMethod.Get, $"/test/rbac/users/{user.Id}", factory.AccessCookie(user.Id));

        await AssertErrorAsync(response, HttpStatusCode.Forbidden, "permission_denied");
        AssertLogged($"EventName=AccessRejected ActorUserId={user.Id}",
            $"PolicyVersion={version} Result=denied Category=permission_denied", "RequestId:");
    }

    [Fact]
    public async Task AllowedPost_IsLogged_AllowedGetIsNot()
    {
        var user = await CreateUserWithRolesAsync(factory.Services, RbacCatalog.UserRole);
        var version = await GetVersionAsync(factory.Services);
        using var app = factory.WithLogs(_logs);
        using var client = AuthTestKit.CreateClient(app);
        var allowed = $"EventName=AccessAllowed ActorUserId={user.Id}";

        using var get = await SendAsync(client, HttpMethod.Get, $"/test/rbac/users/{user.Id}", factory.AccessCookie(user.Id));

        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        Assert.DoesNotContain(_logs.Messages, line => line.Contains(allowed, StringComparison.Ordinal));

        using var post = await SendAsync(client, HttpMethod.Post, $"/test/rbac/users/{user.Id}", factory.AccessCookie(user.Id));

        Assert.Equal(HttpStatusCode.OK, post.StatusCode);
        Assert.Single(_logs.Messages, line => line.Contains(allowed, StringComparison.Ordinal));
        AssertLogged($"{allowed} Permission=users Action=update", "RbacProtectedTestController.UpdateUser",
            $"PolicyVersion={version} Result=allowed");
    }

    [Fact]
    public async Task UsersUnavailable_LogsDependencyAndErrorTypeOnly()
    {
        var user = await CreateUserWithRolesAsync(factory.Services, RbacCatalog.UserRole);
        using var app = factory.WithUsersDown(_logs);
        using var client = AuthTestKit.CreateClient(app);

        using var response = await SendAsync(client, HttpMethod.Get, $"/test/rbac/users/{user.Id}", factory.AccessCookie(user.Id));

        await AssertErrorAsync(response, HttpStatusCode.ServiceUnavailable, "authorization_unavailable");
        AssertLogged("EventName=DependencyUnavailable", "Category=users ErrorType=TimeoutException");
        Assert.DoesNotContain(_logs.Messages, line => line.Contains("users down", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CsrfRejected_OnProtectedRoute_LogsUser()
    {
        var user = await CreateUserWithRolesAsync(factory.Services, RbacCatalog.UserRole);
        using var app = factory.WithLogs(_logs);
        using var client = AuthTestKit.CreateClient(app);

        using var response = await PostAsync(client, $"/test/rbac/users/{user.Id}", factory.AccessCookie(user.Id), ForeignOrigin);

        await AssertErrorAsync(response, HttpStatusCode.Forbidden, "csrf_rejected");
        AssertLogged($"EventName=CsrfRejected UserId={user.Id}", "Category=csrf_rejected Reason=origin");
    }

    // one line holds every part
    private void AssertLogged(params string[] parts) =>
        Assert.Contains(_logs.Messages, line => parts.All(part => line.Contains(part, StringComparison.Ordinal)));
}
