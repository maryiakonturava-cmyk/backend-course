using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Services;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence;
using FEDept.BackendCourse.GroupA1.Api.Template.Tests.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac.RbacTestKit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac;

public sealed class PermissionAdminTests(RegistrationTestFactory factory) : IClassFixture<RegistrationTestFactory>
{
    private const string Permissions = "/admin/rbac/permissions";

    [Fact]
    public async Task Create_Returns201_WithNormalizedSortedActions()
    {
        var (client, cookie) = await AdminAsync();
        var name = UniqueName("perm");

        using var response = await SendAsync(client, HttpMethod.Post, Permissions, cookie,
            new { name = $" {name.ToUpperInvariant()} ", description = " Reports ", actions = new[] { " Write", "read", "EXPORT" } });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(["actions", "createdAt", "description", "id", "name", "updatedAt"],
            body.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
        Assert.Equal(name, body.GetProperty("name").GetString());
        Assert.Equal("Reports", body.GetProperty("description").GetString());
        Assert.Equal(["export", "read", "write"], Actions(body));
    }

    [Fact]
    public async Task Create_EmptyActions_Returns400()
    {
        var (client, cookie) = await AdminAsync();

        using var response = await SendAsync(client, HttpMethod.Post, Permissions, cookie,
            new { name = UniqueName("perm"), actions = Array.Empty<string>() });

        await AssertInvalidAsync(response, "actions");
    }

    [Fact]
    public async Task Create_65Actions_Returns400()
    {
        var (client, cookie) = await AdminAsync();

        using var response = await SendAsync(client, HttpMethod.Post, Permissions, cookie,
            new { name = UniqueName("perm"), actions = Enumerable.Range(0, 65).Select(i => $"a{i}").ToArray() });

        await AssertInvalidAsync(response, "actions");
    }

    [Fact]
    public async Task Create_RepeatedActionAfterNormalization_Returns400()
    {
        var (client, cookie) = await AdminAsync();

        using var response = await SendAsync(client, HttpMethod.Post, Permissions, cookie,
            new { name = UniqueName("perm"), actions = new[] { "Read", "read" } });

        await AssertInvalidAsync(response, "actions");
    }

    [Fact]
    public async Task Create_DuplicateName_Returns409()
    {
        var (client, cookie) = await AdminAsync();
        var permission = await CreatePermissionAsync(client, cookie, "read");
        var version = await GetVersionAsync(factory.Services);

        using var response = await SendAsync(client, HttpMethod.Post, Permissions, cookie,
            new { name = permission.Name, actions = new[] { "read" } });

        await AssertErrorAsync(response, HttpStatusCode.Conflict, "name_taken");
        Assert.Equal(version, await GetVersionAsync(factory.Services));
    }

    [Fact]
    public async Task Replace_RemovingExplicitlyGrantedAction_Returns409ActionInUse_DataAndVersionUnchanged()
    {
        var (client, cookie) = await AdminAsync();
        var permission = await CreatePermissionAsync(client, cookie, "read", "write");
        await AddGrantAsync(await CreateRoleAsync(factory.Services), permission.Id, "read");
        var version = await GetVersionAsync(factory.Services);

        using var response = await SendAsync(client, HttpMethod.Put, $"{Permissions}/{permission.Id}", cookie,
            new { name = UniqueName("perm"), actions = new[] { "write" } });

        await AssertErrorAsync(response, HttpStatusCode.Conflict, "action_in_use");
        Assert.Equal(version, await GetVersionAsync(factory.Services));
        var stored = await FindAsync(client, cookie, permission.Id);
        Assert.Equal(permission.Name, stored.GetProperty("name").GetString());
        Assert.Equal(["read", "write"], Actions(stored));
    }

    [Fact]
    public async Task Replace_RemovingActionUnderAllActionsGrantOnly_Succeeds()
    {
        var (client, cookie) = await AdminAsync();
        var permission = await CreatePermissionAsync(client, cookie, "read", "write");
        await AddGrantAsync(await CreateRoleAsync(factory.Services), permission.Id);

        using var response = await SendAsync(client, HttpMethod.Put, $"{Permissions}/{permission.Id}", cookie,
            new { name = permission.Name, actions = new[] { "read" } });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["read"], Actions(await response.Content.ReadFromJsonAsync<JsonElement>()));
    }

    [Fact]
    public async Task Replace_AddedAction_IsAllowedForAllActionsGrantOnly()
    {
        var (client, cookie) = await AdminAsync();
        var permission = await CreatePermissionAsync(client, cookie, "read");
        var allActionsRole = await CreateRoleAsync(factory.Services);
        var explicitRole = await CreateRoleAsync(factory.Services);
        await AddGrantAsync(allActionsRole, permission.Id);
        await AddGrantAsync(explicitRole, permission.Id, "read");
        var allActionsHolder = await CreateUserWithRolesAsync(factory.Services, allActionsRole);
        var explicitHolder = await CreateUserWithRolesAsync(factory.Services, explicitRole);
        var readIdBefore = await ActionIdAsync(permission.Id, "read");

        using var response = await SendAsync(client, HttpMethod.Put, $"{Permissions}/{permission.Id}", cookie,
            new { name = permission.Name, actions = new[] { "read", "export" } });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(readIdBefore, await ActionIdAsync(permission.Id, "read"));
        using var scope = factory.Services.CreateScope();
        var authorizer = scope.ServiceProvider.GetRequiredService<IRbacAuthorizer>();
        Assert.IsType<AccessDecision.Allowed>(
            await authorizer.AuthorizeAsync(allActionsHolder.Id, permission.Name, "export", CancellationToken.None));
        Assert.IsType<AccessDecision.Denied>(
            await authorizer.AuthorizeAsync(explicitHolder.Id, permission.Name, "export", CancellationToken.None));
    }

    [Fact]
    public async Task Replace_RenamingRbacPermission_Returns409LastAdmin_VersionUnchanged()
    {
        var (client, cookie) = await AdminAsync();
        var rbacId = await PermissionIdAsync(RbacCatalog.RbacPermission);
        var version = await GetVersionAsync(factory.Services);

        using var response = await SendAsync(client, HttpMethod.Put, $"{Permissions}/{rbacId}", cookie,
            new { name = UniqueName("rbac"), actions = new[] { RbacCatalog.ManageAction } });

        await AssertErrorAsync(response, HttpStatusCode.Conflict, "last_admin");
        Assert.Equal(version, await GetVersionAsync(factory.Services));
        Assert.Equal(RbacCatalog.RbacPermission, (await FindAsync(client, cookie, rbacId)).GetProperty("name").GetString());
    }

    [Fact]
    public async Task Replace_RemovingManageUnderAllActionsAdminGrant_Returns409LastAdmin_VersionUnchanged()
    {
        var (client, cookie) = await AdminAsync();
        var rbacId = await PermissionIdAsync(RbacCatalog.RbacPermission);
        var grant = await AdminRbacGrantAsync(client, cookie, rbacId);
        var grantPath = $"/admin/rbac/grants/{grant.GetProperty("id").GetGuid()}";
        var roleId = grant.GetProperty("roleId").GetGuid();
        using (var toAll = await SendAsync(client, HttpMethod.Put, grantPath, cookie, new { roleId, permissionId = rbacId }))
        {
            Assert.Equal(HttpStatusCode.OK, toAll.StatusCode);
        }

        try
        {
            var version = await GetVersionAsync(factory.Services);

            // no grant lists `manage` explicitly, so the only guard left is the last-admin check
            using var response = await SendAsync(client, HttpMethod.Put, $"{Permissions}/{rbacId}", cookie,
                new { name = RbacCatalog.RbacPermission, actions = new[] { "audit" } });

            await AssertErrorAsync(response, HttpStatusCode.Conflict, "last_admin");
            Assert.Equal(version, await GetVersionAsync(factory.Services));
            Assert.Equal([RbacCatalog.ManageAction], Actions(await FindAsync(client, cookie, rbacId)));
        }
        finally
        {
            using var restore = await SendAsync(client, HttpMethod.Put, grantPath, cookie,
                new { roleId, permissionId = rbacId, actions = new[] { RbacCatalog.ManageAction } });
            Assert.Equal(HttpStatusCode.OK, restore.StatusCode);
        }
    }

    [Fact]
    public async Task Delete_WithGrant_Returns409InUse()
    {
        var (client, cookie) = await AdminAsync();
        var usersId = await PermissionIdAsync(RbacCatalog.UsersPermission);

        using var response = await SendAsync(client, HttpMethod.Delete, $"{Permissions}/{usersId}", cookie);

        await AssertErrorAsync(response, HttpStatusCode.Conflict, "in_use");
    }

    [Fact]
    public async Task Delete_Unused_Returns204()
    {
        var (client, cookie) = await AdminAsync();
        var permission = await CreatePermissionAsync(client, cookie, "read", "write");
        var version = await GetVersionAsync(factory.Services);

        using var response = await SendAsync(client, HttpMethod.Delete, $"{Permissions}/{permission.Id}", cookie);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(version + 1, await GetVersionAsync(factory.Services));
        using var scope = factory.Services.CreateScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<AppDbContext>().PermissionActions
            .AnyAsync(action => action.PermissionId == permission.Id));
    }

    [Fact]
    public async Task Replace_UnknownId_Returns404()
    {
        var (client, cookie) = await AdminAsync();

        using var response = await SendAsync(client, HttpMethod.Put, $"{Permissions}/{Guid.NewGuid()}", cookie,
            new { name = UniqueName("perm"), actions = new[] { "read" } });

        await AssertErrorAsync(response, HttpStatusCode.NotFound, "not_found");
    }

    private async Task<(HttpClient Client, string Cookie)> AdminAsync()
    {
        var admin = await EnsureAdminAsync(factory.Services);
        var client = AuthTestKit.CreateClient(factory);
        return (client, await AccessCookieAsync(client, admin.Email));
    }

    private static async Task<(Guid Id, string Name)> CreatePermissionAsync(HttpClient client, string cookie, params string[] actions)
    {
        using var response = await SendAsync(client, HttpMethod.Post, Permissions, cookie, new { name = UniqueName("perm"), actions });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return (body.GetProperty("id").GetGuid(), body.GetProperty("name").GetString()!);
    }

    private static async Task<JsonElement> FindAsync(HttpClient client, string cookie, Guid id)
    {
        using var response = await SendAsync(client, HttpMethod.Get, Permissions, cookie);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray()
            .Single(permission => permission.GetProperty("id").GetGuid() == id);
    }

    // written directly: the grant endpoints come later; no actions means an all-actions grant
    private async Task AddGrantAsync(string roleName, Guid permissionId, params string[] actions)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var roleId = await db.Roles.Where(role => role.Name == roleName).Select(role => role.Id).SingleAsync();
        var actionIds = await db.PermissionActions
            .Where(action => action.PermissionId == permissionId && actions.Contains(action.Name))
            .Select(action => action.Id)
            .ToListAsync();
        var now = DateTimeOffset.UtcNow;
        var grantId = Guid.NewGuid();
        db.Grants.Add(new Grant
        {
            Id = grantId,
            RoleId = roleId,
            PermissionId = permissionId,
            AllActions = actions.Length == 0,
            CreatedAt = now,
            UpdatedAt = now,
            Actions = [.. actionIds.Select(id => new GrantAction { GrantId = grantId, PermissionActionId = id })]
        });
        await db.SaveChangesAsync();
    }

    private static async Task<JsonElement> AdminRbacGrantAsync(HttpClient client, string cookie, Guid rbacId)
    {
        using var response = await SendAsync(client, HttpMethod.Get, "/admin/rbac/grants", cookie);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray()
            .Single(grant => grant.GetProperty("permissionId").GetGuid() == rbacId);
    }

    private async Task<Guid> PermissionIdAsync(string name)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Permissions
            .Where(permission => permission.Name == name)
            .Select(permission => permission.Id)
            .SingleAsync();
    }

    private async Task<Guid> ActionIdAsync(Guid permissionId, string name)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().PermissionActions
            .Where(action => action.PermissionId == permissionId && action.Name == name)
            .Select(action => action.Id)
            .SingleAsync();
    }

    private static List<string> Actions(JsonElement permission) =>
        [.. permission.GetProperty("actions").EnumerateArray().Select(action => action.GetString()!)];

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
