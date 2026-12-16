using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;
using FEDept.BackendCourse.GroupA1.Api.Template.Tests.Auth;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;
using static FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac.RbacTestKit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac;

public sealed class AccessCheckTests : IClassFixture<RegistrationTestFactory>, IDisposable
{
    private readonly WebApplicationFactory<Program> _app;
    private readonly HttpClient _client;

    public AccessCheckTests(RegistrationTestFactory factory)
    {
        _app = factory.WithTestControllers();
        _client = AuthTestKit.CreateClient(_app);
    }

    public void Dispose()
    {
        _client.Dispose();
        _app.Dispose();
    }

    [Fact]
    public async Task NoCookie_Returns401_AndHandlerNotCalled()
    {
        var target = Guid.NewGuid();

        using var response = await SendAsync(_client, HttpMethod.Get, $"/test/rbac/users/{target}", null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("invalid_session", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        Assert.Equal(0, RbacProtectedTestController.CallsFor(target));
    }

    [Fact]
    public async Task NoGrant_Returns403WithStandardBody_AndHandlerNotCalled()
    {
        var user = await CreateUserWithRolesAsync(_app.Services, await CreateRoleAsync(_app.Services));
        var cookie = await AccessCookieAsync(_client, user.Email);

        using var response = await SendAsync(_client, HttpMethod.Get, $"/test/rbac/users/{user.Id}", cookie);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(
            """{"code":"permission_denied","message":"You do not have permission to perform this operation."}""",
            await response.Content.ReadAsStringAsync());
        Assert.Equal(0, RbacProtectedTestController.CallsFor(user.Id));
    }

    [Fact]
    public async Task NoGrant_UnknownUserId_Returns403Not404()
    {
        var user = await CreateUserWithRolesAsync(_app.Services, await CreateRoleAsync(_app.Services));
        var cookie = await AccessCookieAsync(_client, user.Email);

        using var response = await SendAsync(_client, HttpMethod.Get, $"/test/rbac/users/{Guid.NewGuid()}", cookie);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task SecondRoleGrants_Allows()
    {
        var user = await CreateUserWithRolesAsync(_app.Services, await CreateRoleAsync(_app.Services), RbacCatalog.UserRole);
        var cookie = await AccessCookieAsync(_client, user.Email);

        using var response = await SendAsync(_client, HttpMethod.Get, $"/test/rbac/users/{user.Id}", cookie);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task AllowedUnknownUserId_Returns404()
    {
        var user = await CreateUserWithRolesAsync(_app.Services, RbacCatalog.UserRole);
        var cookie = await AccessCookieAsync(_client, user.Email);
        var target = Guid.NewGuid();

        using var response = await SendAsync(_client, HttpMethod.Get, $"/test/rbac/users/{target}", cookie);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(1, RbacProtectedTestController.CallsFor(target));
    }

    [Fact]
    public async Task AllActionsGrant_AllowsList()
    {
        var admin = await EnsureAdminAsync(_app.Services);
        var cookie = await AccessCookieAsync(_client, admin.Email);

        using var response = await SendAsync(_client, HttpMethod.Get, "/test/rbac/users", cookie);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task UserRoleWithoutList_Returns403OnList()
    {
        var user = await CreateUserWithRolesAsync(_app.Services, RbacCatalog.UserRole);
        var cookie = await AccessCookieAsync(_client, user.Email);

        using var response = await SendAsync(_client, HttpMethod.Get, "/test/rbac/users", cookie);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task UserWithoutRoles_Returns403()
    {
        var user = await CreateUserWithRolesAsync(_app.Services);
        var cookie = await AccessCookieAsync(_client, user.Email);

        using var response = await SendAsync(_client, HttpMethod.Get, $"/test/rbac/users/{user.Id}", cookie);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
