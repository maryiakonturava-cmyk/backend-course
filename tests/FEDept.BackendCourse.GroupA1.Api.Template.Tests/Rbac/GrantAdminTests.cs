using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence;
using FEDept.BackendCourse.GroupA1.Api.Template.Tests.Auth;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac.RbacTestKit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac;

public sealed class GrantAdminTests : IClassFixture<RegistrationTestFactory>, IDisposable
{
    private const string Grants = "/admin/rbac/grants";

    private readonly WebApplicationFactory<Program> _app;
    private readonly HttpClient _client;

    public GrantAdminTests(RegistrationTestFactory factory)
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
    public async Task Create_WithoutActions_ReturnsAllActionsTrueAndEmptyArray()
    {
        var cookie = await AdminCookieAsync();
        var (roleId, permissionId) = await NewRoleAndPermissionAsync(cookie, "read", "write");

        using var response = await SendAsync(_client, HttpMethod.Post, Grants, cookie, new { roleId, permissionId });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(["actions", "allActions", "createdAt", "id", "permissionId", "roleId", "updatedAt"],
            body.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
        Assert.Equal(roleId, body.GetProperty("roleId").GetGuid());
        Assert.Equal(permissionId, body.GetProperty("permissionId").GetGuid());
        Assert.True(body.GetProperty("allActions").GetBoolean());
        Assert.Empty(Actions(body));
    }

    [Fact]
    public async Task Create_WithEmptyArray_ReturnsAllActionsTrue()
    {
        var cookie = await AdminCookieAsync();
        var (roleId, permissionId) = await NewRoleAndPermissionAsync(cookie, "read");

        using var response = await SendAsync(_client, HttpMethod.Post, Grants, cookie,
            new { roleId, permissionId, actions = Array.Empty<string>() });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.GetProperty("allActions").GetBoolean());
        Assert.Empty(Actions(body));
    }

    [Fact]
    public async Task Create_WithActions_ReturnsAllActionsFalseAndSortedActions()
    {
        var cookie = await AdminCookieAsync();
        var (roleId, permissionId) = await NewRoleAndPermissionAsync(cookie, "read", "write", "export");

        using var response = await SendAsync(_client, HttpMethod.Post, Grants, cookie,
            new { roleId, permissionId, actions = new[] { "Write", " export" } });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(body.GetProperty("allActions").GetBoolean());
        Assert.Equal(["export", "write"], Actions(body));
    }

    [Fact]
    public async Task Create_ActionNotInPermission_Returns400()
    {
        var cookie = await AdminCookieAsync();
        var (roleId, permissionId) = await NewRoleAndPermissionAsync(cookie, "read");
        var version = await GetVersionAsync(_app.Services);

        using var response = await SendAsync(_client, HttpMethod.Post, Grants, cookie,
            new { roleId, permissionId, actions = new[] { "delete" } });

        await AssertInvalidAsync(response, "actions");
        Assert.Equal(version, await GetVersionAsync(_app.Services));
    }

    [Fact]
    public async Task Create_RepeatedAction_Returns400()
    {
        var cookie = await AdminCookieAsync();
        var (roleId, permissionId) = await NewRoleAndPermissionAsync(cookie, "read");

        using var response = await SendAsync(_client, HttpMethod.Post, Grants, cookie,
            new { roleId, permissionId, actions = new[] { "read", "READ" } });

        await AssertInvalidAsync(response, "actions");
    }

    [Fact]
    public async Task Create_DuplicatePair_Returns409GrantExists()
    {
        var cookie = await AdminCookieAsync();
        var (roleId, permissionId) = await NewRoleAndPermissionAsync(cookie, "read");
        await CreateGrantAsync(cookie, roleId, permissionId);
        var version = await GetVersionAsync(_app.Services);

        using var response = await SendAsync(_client, HttpMethod.Post, Grants, cookie,
            new { roleId, permissionId, actions = new[] { "read" } });

        await AssertErrorAsync(response, HttpStatusCode.Conflict, "grant_exists");
        Assert.Equal(version, await GetVersionAsync(_app.Services));
    }

    [Fact]
    public async Task Create_UnknownRoleOrPermission_Returns404()
    {
        var cookie = await AdminCookieAsync();
        var (roleId, permissionId) = await NewRoleAndPermissionAsync(cookie, "read");

        using var unknownRole = await SendAsync(_client, HttpMethod.Post, Grants, cookie, new { roleId = Guid.NewGuid(), permissionId });
        using var unknownPermission = await SendAsync(_client, HttpMethod.Post, Grants, cookie, new { roleId, permissionId = Guid.NewGuid() });

        await AssertErrorAsync(unknownRole, HttpStatusCode.NotFound, "not_found");
        await AssertErrorAsync(unknownPermission, HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task Replace_ChangesActions_Returns200()
    {
        var cookie = await AdminCookieAsync();
        var (roleId, permissionId) = await NewRoleAndPermissionAsync(cookie, "read", "write", "export");
        var grantId = await CreateGrantAsync(cookie, roleId, permissionId, "read", "write");

        using var response = await SendAsync(_client, HttpMethod.Put, $"{Grants}/{grantId}", cookie,
            new { roleId, permissionId, actions = new[] { "write", "export" } });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(grantId, body.GetProperty("id").GetGuid());
        Assert.False(body.GetProperty("allActions").GetBoolean());
        Assert.Equal(["export", "write"], Actions(body));
        Assert.Equal(["export", "write"], Actions(await FindGrantAsync(cookie, grantId)));

        using var toAll = await SendAsync(_client, HttpMethod.Put, $"{Grants}/{grantId}", cookie, new { roleId, permissionId });

        Assert.Equal(HttpStatusCode.OK, toAll.StatusCode);
        var stored = await FindGrantAsync(cookie, grantId);
        Assert.True(stored.GetProperty("allActions").GetBoolean());
        Assert.Empty(Actions(stored));
    }

    [Fact]
    public async Task Replace_UnknownGrant_Returns404()
    {
        var cookie = await AdminCookieAsync();
        var (roleId, permissionId) = await NewRoleAndPermissionAsync(cookie, "read");

        using var response = await SendAsync(_client, HttpMethod.Put, $"{Grants}/{Guid.NewGuid()}", cookie, new { roleId, permissionId });

        await AssertErrorAsync(response, HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task Replace_UnknownRoleOrPermission_Returns404()
    {
        var cookie = await AdminCookieAsync();
        var (roleId, permissionId) = await NewRoleAndPermissionAsync(cookie, "read");
        var grantId = await CreateGrantAsync(cookie, roleId, permissionId, "read");

        using var unknownRole = await SendAsync(_client, HttpMethod.Put, $"{Grants}/{grantId}", cookie,
            new { roleId = Guid.NewGuid(), permissionId });
        using var unknownPermission = await SendAsync(_client, HttpMethod.Put, $"{Grants}/{grantId}", cookie,
            new { roleId, permissionId = Guid.NewGuid() });

        await AssertErrorAsync(unknownRole, HttpStatusCode.NotFound, "not_found");
        await AssertErrorAsync(unknownPermission, HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task Replace_ToPairOfAnotherGrant_Returns409GrantExists()
    {
        var cookie = await AdminCookieAsync();
        var (roleId, firstPermissionId) = await NewRoleAndPermissionAsync(cookie, "read");
        var (_, secondPermissionId) = await NewRoleAndPermissionAsync(cookie, "read");
        await CreateGrantAsync(cookie, roleId, firstPermissionId);
        var grantId = await CreateGrantAsync(cookie, roleId, secondPermissionId);
        var version = await GetVersionAsync(_app.Services);

        using var response = await SendAsync(_client, HttpMethod.Put, $"{Grants}/{grantId}", cookie,
            new { roleId, permissionId = firstPermissionId });

        await AssertErrorAsync(response, HttpStatusCode.Conflict, "grant_exists");
        Assert.Equal(version, await GetVersionAsync(_app.Services));
        Assert.Equal(secondPermissionId, (await FindGrantAsync(cookie, grantId)).GetProperty("permissionId").GetGuid());
    }

    [Fact]
    public async Task Replace_MovingAdminRbacGrantToOtherPermission_Returns409LastAdmin_VersionUnchanged()
    {
        var cookie = await AdminCookieAsync();
        var grantId = await AdminRbacGrantIdAsync();
        var adminGrant = await FindGrantAsync(cookie, grantId);
        var (_, otherPermissionId) = await NewRoleAndPermissionAsync(cookie, "read");
        var version = await GetVersionAsync(_app.Services);

        using var response = await SendAsync(_client, HttpMethod.Put, $"{Grants}/{grantId}", cookie,
            new { roleId = adminGrant.GetProperty("roleId").GetGuid(), permissionId = otherPermissionId });

        await AssertErrorAsync(response, HttpStatusCode.Conflict, "last_admin");
        Assert.Equal(version, await GetVersionAsync(_app.Services));
        var stored = await FindGrantAsync(cookie, grantId);
        Assert.Equal(adminGrant.GetProperty("permissionId").GetGuid(), stored.GetProperty("permissionId").GetGuid());
        Assert.Equal([RbacCatalog.ManageAction], Actions(stored));
    }

    [Fact]
    public async Task Delete_AdminRbacGrant_Returns409LastAdmin_GrantAndVersionUnchanged()
    {
        var cookie = await AdminCookieAsync();
        var grantId = await AdminRbacGrantIdAsync();
        var version = await GetVersionAsync(_app.Services);

        using var response = await SendAsync(_client, HttpMethod.Delete, $"{Grants}/{grantId}", cookie);

        await AssertErrorAsync(response, HttpStatusCode.Conflict, "last_admin");
        Assert.Equal(version, await GetVersionAsync(_app.Services));
        var stored = await FindGrantAsync(cookie, grantId);
        Assert.Equal([RbacCatalog.ManageAction], Actions(stored));
    }

    [Fact]
    public async Task Delete_Other_Returns204()
    {
        var cookie = await AdminCookieAsync();
        var (roleId, permissionId) = await NewRoleAndPermissionAsync(cookie, "read");
        var grantId = await CreateGrantAsync(cookie, roleId, permissionId, "read");
        var version = await GetVersionAsync(_app.Services);

        using var response = await SendAsync(_client, HttpMethod.Delete, $"{Grants}/{grantId}", cookie);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(version + 1, await GetVersionAsync(_app.Services));
        using var list = await SendAsync(_client, HttpMethod.Get, Grants, cookie);
        Assert.DoesNotContain((await list.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray(),
            grant => grant.GetProperty("id").GetGuid() == grantId);
    }

    [Fact]
    public async Task DynamicUpdate_GrantApplies_ToSameCookieWithoutRestart()
    {
        var adminCookie = await AdminCookieAsync();
        var user = await CreateUserWithRolesAsync(_app.Services, await CreateRoleAsync(_app.Services));
        var userCookie = await AccessCookieAsync(_client, user.Email);
        using (var before = await SendAsync(_client, HttpMethod.Get, "/test/rbac/users", userCookie))
        {
            Assert.Equal(HttpStatusCode.Forbidden, before.StatusCode);
        }

        var roleId = await CreateRoleViaApiAsync(adminCookie);
        await CreateGrantAsync(adminCookie, roleId, await PermissionIdAsync(RbacCatalog.UsersPermission), "list");
        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = roleId });
            await db.SaveChangesAsync();
        }

        using var after = await SendAsync(_client, HttpMethod.Get, "/test/rbac/users", userCookie);

        Assert.Equal(HttpStatusCode.OK, after.StatusCode);
    }

    private async Task<string> AdminCookieAsync()
    {
        var admin = await EnsureAdminAsync(_app.Services);
        return await AccessCookieAsync(_client, admin.Email);
    }

    private async Task<(Guid RoleId, Guid PermissionId)> NewRoleAndPermissionAsync(string cookie, params string[] actions)
    {
        using var permission = await SendAsync(_client, HttpMethod.Post, "/admin/rbac/permissions", cookie,
            new { name = UniqueName("perm"), actions });
        Assert.Equal(HttpStatusCode.Created, permission.StatusCode);
        var permissionId = (await permission.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        return (await CreateRoleViaApiAsync(cookie), permissionId);
    }

    private async Task<Guid> CreateRoleViaApiAsync(string cookie)
    {
        using var role = await SendAsync(_client, HttpMethod.Post, "/admin/rbac/roles", cookie, new { name = UniqueName("role") });
        Assert.Equal(HttpStatusCode.Created, role.StatusCode);
        return (await role.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private async Task<Guid> CreateGrantAsync(string cookie, Guid roleId, Guid permissionId, params string[] actions)
    {
        using var response = await SendAsync(_client, HttpMethod.Post, Grants, cookie, new { roleId, permissionId, actions });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private async Task<JsonElement> FindGrantAsync(string cookie, Guid grantId)
    {
        using var response = await SendAsync(_client, HttpMethod.Get, Grants, cookie);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray()
            .Single(grant => grant.GetProperty("id").GetGuid() == grantId);
    }

    private async Task<Guid> AdminRbacGrantIdAsync()
    {
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await (
            from grant in db.Grants
            join role in db.Roles on grant.RoleId equals role.Id
            join permission in db.Permissions on grant.PermissionId equals permission.Id
            where role.Name == RbacCatalog.AdminRole && permission.Name == RbacCatalog.RbacPermission
            select grant.Id).SingleAsync();
    }

    private async Task<Guid> PermissionIdAsync(string name)
    {
        using var scope = _app.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Permissions
            .Where(permission => permission.Name == name)
            .Select(permission => permission.Id)
            .SingleAsync();
    }

    private static List<string> Actions(JsonElement grant) =>
        [.. grant.GetProperty("actions").EnumerateArray().Select(action => action.GetString()!)];

    private static async Task AssertInvalidAsync(HttpResponseMessage response, string field)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.GetProperty("errors").TryGetProperty(field, out _));
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }
}
