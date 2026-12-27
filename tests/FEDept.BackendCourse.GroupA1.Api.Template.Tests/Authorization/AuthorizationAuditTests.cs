using System.Net;
using System.Text;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Authentication;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Authentication;
using FEDept.BackendCourse.GroupA1.Api.Template.Tests.Auth;
using FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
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
    public async Task UserRolesUnavailable_Returns503_LogsSnapshotWithVersion()
    {
        var user = await CreateUserWithRolesAsync(factory.Services, RbacCatalog.UserRole);
        var version = await GetVersionAsync(factory.Services);
        using var app = factory.WithUserRolesDown(_logs);
        using var client = AuthTestKit.CreateClient(app);

        using var response = await SendAsync(client, HttpMethod.Get, $"/test/rbac/users/{user.Id}", factory.AccessCookie(user.Id));

        await AssertErrorAsync(response, HttpStatusCode.ServiceUnavailable, "authorization_unavailable");
        Assert.Equal(0, RbacProtectedTestController.CallsFor(user.Id));
        AssertLogged($"EventName=AccessRejected ActorUserId={user.Id}",
            $"PolicyVersion={version} Result=unavailable Category=rbac_snapshot");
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

    [Theory]
    [InlineData("missing")]
    [InlineData("malformed")]
    [InlineData("signature")]
    [InlineData("expired")]
    [InlineData("claims")]
    [InlineData("token_use")]
    [InlineData("user_inactive")]
    public async Task Unauthenticated_Returns401_LogsCategory_NoRbac_NoHandler(string category)
    {
        // no grants: a call to RBAC would leave an AccessRejected line
        var user = await CreateUserWithRolesAsync(factory.Services);
        var token = await InvalidTokenAsync(category, user.Id);
        using var app = factory.WithLogs(_logs);
        using var client = AuthTestKit.CreateClient(app);

        using var response = await SendAsync(client, HttpMethod.Get, $"/test/rbac/users/{user.Id}",
            token is null ? null : $"access_token={token}");

        await AssertErrorAsync(response, HttpStatusCode.Unauthorized, "invalid_session");
        AssertLogged($"Auth audit EventName=AccessRejected Outcome=failure Category={category}", "RequestId:");
        Assert.DoesNotContain(_logs.Messages, line =>
            line.Contains($"RBAC audit EventName=AccessRejected ActorUserId={user.Id}", StringComparison.Ordinal));
        Assert.Equal(0, RbacProtectedTestController.CallsFor(user.Id));
        if (token is not null)
        {
            Assert.DoesNotContain(_logs.Messages, line => line.Contains(token, StringComparison.Ordinal));
        }
    }

    private async Task<string?> InvalidTokenAsync(string category, Guid userId)
    {
        var tokens = factory.Services.GetRequiredService<ITokenService>();
        var valid = tokens.Issue(userId).AccessToken;
        switch (category)
        {
            case "missing":
                return null;
            case "malformed":
                return "garbage";
            case "signature":
                var other = tokens.Issue(Guid.NewGuid()).AccessToken;
                return valid[..valid.LastIndexOf('.')] + other[other.LastIndexOf('.')..];
            case "expired":
                return AuthTestKit.IssueAt(factory.Services, userId, DateTimeOffset.UtcNow.AddMinutes(-16)).AccessToken;
            case "claims":
                return SignWithAccessKey(userId, "another-audience", "access");
            case "token_use":
                return SignWithAccessKey(userId, null, "refresh");
            case "user_inactive":
                await AuthTestKit.SetStatusAsync(factory.Services, userId, UserStatus.Blocked);
                return valid;
            default:
                throw new ArgumentOutOfRangeException(nameof(category), category, null);
        }
    }

    private string SignWithAccessKey(Guid userId, string? audience, string tokenUse)
    {
        var jwt = factory.Services.GetRequiredService<IOptions<JwtOptions>>().Value;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = jwt.Issuer,
            Audience = audience ?? jwt.Audience,
            Expires = DateTime.UtcNow.AddMinutes(5),
            Claims = new Dictionary<string, object> { ["sub"] = userId.ToString(), ["token_use"] = tokenUse },
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.AccessSecret)), SecurityAlgorithms.HmacSha256)
        });
    }

    // one line holds every part
    private void AssertLogged(params string[] parts) =>
        Assert.Contains(_logs.Messages, line => parts.All(part => line.Contains(part, StringComparison.Ordinal)));
}
