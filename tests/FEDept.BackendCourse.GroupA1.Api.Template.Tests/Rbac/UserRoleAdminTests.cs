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

// only the bootstrap admin holds rbac@manage in this class, so the last-admin case is real
public sealed class UserRoleAdminTests : IClassFixture<RegistrationTestFactory>, IDisposable
{
    private readonly WebApplicationFactory<Program> _app;
    private readonly HttpClient _client;

    public UserRoleAdminTests(RegistrationTestFactory factory)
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
    public async Task Get_ReturnsUserIdAndSortedRoleIds_AndNoProfileFields()
    {
        var (_, cookie) = await AdminAsync();
        var user = await CreateUserWithRolesAsync(_app.Services,
            RbacCatalog.UserRole, await CreateRoleAsync(_app.Services), await CreateRoleAsync(_app.Services));

        using var response = await SendAsync(_client, HttpMethod.Get, Path(user.Id), cookie);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(["roleIds", "userId"], body.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
        Assert.Equal(user.Id, body.GetProperty("userId").GetGuid());
        var roleIds = RoleIds(body);
        Assert.Equal(3, roleIds.Count);
        Assert.Equal(roleIds.Order(StringComparer.Ordinal), roleIds);
        Assert.Equal((await StoredRoleIdsAsync(user.Id)).Order(StringComparer.Ordinal), roleIds);
    }

    [Fact]
    public async Task Get_UnknownUser_Returns404()
    {
        var (_, cookie) = await AdminAsync();

        using var response = await SendAsync(_client, HttpMethod.Get, Path(Guid.NewGuid()), cookie);

        await AssertErrorAsync(response, HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task Replace_SetsRoles_Returns200_IncrementsVersion()
    {
        var (_, cookie) = await AdminAsync();
        var user = await CreateUserWithRolesAsync(_app.Services, RbacCatalog.UserRole);
        var first = await RoleIdAsync(await CreateRoleAsync(_app.Services));
        var second = await RoleIdAsync(await CreateRoleAsync(_app.Services));
        var version = await GetVersionAsync(_app.Services);

        using var response = await SendAsync(_client, HttpMethod.Put, Path(user.Id), cookie, new { roleIds = new[] { second, first } });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var expected = new[] { first.ToString(), second.ToString() }.Order(StringComparer.Ordinal).ToList();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(user.Id, body.GetProperty("userId").GetGuid());
        Assert.Equal(expected, RoleIds(body));
        Assert.Equal(expected, (await StoredRoleIdsAsync(user.Id)).Order(StringComparer.Ordinal));
        Assert.Equal(version + 1, await GetVersionAsync(_app.Services));
    }

    [Fact]
    public async Task Replace_EmptyList_RemovesAllRoles_ProtectedCallsReturn403()
    {
        var (_, adminCookie) = await AdminAsync();
        var user = await CreateUserWithRolesAsync(_app.Services, RbacCatalog.UserRole);
        var userCookie = await AccessCookieAsync(_client, user.Email);
        using (var before = await SendAsync(_client, HttpMethod.Get, $"/test/rbac/users/{user.Id}", userCookie))
        {
            Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        }

        using var response = await SendAsync(_client, HttpMethod.Put, Path(user.Id), adminCookie, new { roleIds = Array.Empty<Guid>() });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(RoleIds(await response.Content.ReadFromJsonAsync<JsonElement>()));
        Assert.Empty(await StoredRoleIdsAsync(user.Id));
        using var after = await SendAsync(_client, HttpMethod.Get, $"/test/rbac/users/{user.Id}", userCookie);
        Assert.Equal(HttpStatusCode.Forbidden, after.StatusCode);
    }

    [Fact]
    public async Task Replace_RepeatedRoleId_Returns400()
    {
        var (_, cookie) = await AdminAsync();
        var user = await CreateUserWithRolesAsync(_app.Services, RbacCatalog.UserRole);
        var roleId = await RoleIdAsync(RbacCatalog.UserRole);

        using var response = await SendAsync(_client, HttpMethod.Put, Path(user.Id), cookie, new { roleIds = new[] { roleId, roleId } });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").TryGetProperty("roleIds", out _));
    }

    [Fact]
    public async Task Replace_UnknownRole_Returns404()
    {
        var (_, cookie) = await AdminAsync();
        var user = await CreateUserWithRolesAsync(_app.Services, RbacCatalog.UserRole);
        var version = await GetVersionAsync(_app.Services);

        using var response = await SendAsync(_client, HttpMethod.Put, Path(user.Id), cookie,
            new { roleIds = new[] { await RoleIdAsync(RbacCatalog.UserRole), Guid.NewGuid() } });

        await AssertErrorAsync(response, HttpStatusCode.NotFound, "not_found");
        Assert.Equal(version, await GetVersionAsync(_app.Services));
    }

    [Fact]
    public async Task Replace_UnknownUser_Returns404()
    {
        var (_, cookie) = await AdminAsync();

        using var response = await SendAsync(_client, HttpMethod.Put, Path(Guid.NewGuid()), cookie,
            new { roleIds = new[] { await RoleIdAsync(RbacCatalog.UserRole) } });

        await AssertErrorAsync(response, HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task Replace_RemovingLastAdminRole_Returns409LastAdmin_LinksAndVersionUnchanged()
    {
        var (adminId, cookie) = await AdminAsync();
        var linksBefore = await StoredRoleIdsAsync(adminId);
        var version = await GetVersionAsync(_app.Services);

        using var response = await SendAsync(_client, HttpMethod.Put, Path(adminId), cookie,
            new { roleIds = new[] { await RoleIdAsync(RbacCatalog.UserRole) } });

        await AssertErrorAsync(response, HttpStatusCode.Conflict, "last_admin");
        Assert.Equal(version, await GetVersionAsync(_app.Services));
        Assert.Equal(linksBefore.Order(StringComparer.Ordinal), (await StoredRoleIdsAsync(adminId)).Order(StringComparer.Ordinal));
        Assert.Contains((await RoleIdAsync(RbacCatalog.AdminRole)).ToString(), linksBefore);
    }

    [Fact]
    public async Task Replace_PendingUser_Returns409UserNotActive_NoLinks()
    {
        var (_, cookie) = await AdminAsync();
        var pending = await CreateUserWithRolesAsync(_app.Services);
        using (var scope = _app.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users
                .Where(user => user.Id == pending.Id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(user => user.Status, UserStatus.Pending));
        }

        using var response = await SendAsync(_client, HttpMethod.Put, Path(pending.Id), cookie,
            new { roleIds = new[] { await RoleIdAsync(RbacCatalog.UserRole) } });

        await AssertErrorAsync(response, HttpStatusCode.Conflict, "user_not_active");
        Assert.Empty(await StoredRoleIdsAsync(pending.Id));
    }

    [Fact]
    public async Task Replace_TwoAdminsRemovingEachOtherAtOnce_SecondGets409LastAdmin()
    {
        var (adminId, _) = await AdminAsync();
        var second = await CreateUserWithRolesAsync(_app.Services, RbacCatalog.AdminRole);
        var secondCookie = await AccessCookieAsync(_client, second.Email);
        Task<HttpResponseMessage> replace;
        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await using var transaction = await db.Database.BeginTransactionAsync();
            // the first admin's change, still open: lock, remove the second admin's role, version + 1
            await db.Database.ExecuteSqlRawAsync("""SELECT 1 FROM "RbacPolicyStates" WHERE "Id" = 1 FOR UPDATE""");
            await db.Database.ExecuteSqlInterpolatedAsync($"""DELETE FROM "UserRoles" WHERE "UserId" = {second.Id}""");
            await db.Database.ExecuteSqlRawAsync("""UPDATE "RbacPolicyStates" SET "Version" = "Version" + 1 WHERE "Id" = 1""");

            // the second admin, still allowed until that commit, removes the first one
            replace = SendAsync(_client, HttpMethod.Put, Path(adminId), secondCookie, new { roleIds = Array.Empty<Guid>() });

            Assert.NotSame(replace, await Task.WhenAny(replace, Task.Delay(TimeSpan.FromMilliseconds(500))));
            await transaction.CommitAsync();
        }

        using var response = await replace;

        // without the lock taken first, both checks would see the other admin and nobody would be left
        await AssertErrorAsync(response, HttpStatusCode.Conflict, "last_admin");
        Assert.Contains(await RoleIdAsync(RbacCatalog.AdminRole), (await StoredRoleIdsAsync(adminId)).Select(Guid.Parse));
    }

    private static string Path(Guid userId) => $"/admin/rbac/users/{userId}/roles";

    private async Task<(Guid Id, string Cookie)> AdminAsync()
    {
        var admin = await EnsureAdminAsync(_app.Services);
        return (admin.Id, await AccessCookieAsync(_client, admin.Email));
    }

    private async Task<Guid> RoleIdAsync(string name)
    {
        using var scope = _app.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Roles
            .Where(role => role.Name == name)
            .Select(role => role.Id)
            .SingleAsync();
    }

    private async Task<List<string>> StoredRoleIdsAsync(Guid userId)
    {
        using var scope = _app.Services.CreateScope();
        var ids = await scope.ServiceProvider.GetRequiredService<AppDbContext>().UserRoles
            .Where(link => link.UserId == userId)
            .Select(link => link.RoleId)
            .ToListAsync();
        return [.. ids.Select(id => id.ToString())];
    }

    private static List<string> RoleIds(JsonElement body) =>
        [.. body.GetProperty("roleIds").EnumerateArray().Select(id => id.GetString()!)];

    private static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }
}
