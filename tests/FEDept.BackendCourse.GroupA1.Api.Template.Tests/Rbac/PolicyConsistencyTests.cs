using System.Net;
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

public sealed class PolicyConsistencyTests : IClassFixture<RegistrationTestFactory>, IDisposable
{
    private readonly WebApplicationFactory<Program> _app;
    private readonly HttpClient _client;

    public PolicyConsistencyTests(RegistrationTestFactory factory)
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
    public async Task Health_IsHealthy_AfterStartup()
    {
        using var response = await _client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task DirectPolicyChangeWithVersionBump_AppliesToNextRequestWithSameCookie()
    {
        var roleName = await CreateRoleAsync(_app.Services);
        var user = await CreateUserWithRolesAsync(_app.Services, roleName);
        var cookie = await AccessCookieAsync(_client, user.Email);
        var path = $"/test/rbac/users/{user.Id}";
        using (var before = await SendAsync(_client, HttpMethod.Get, path, cookie))
        {
            Assert.Equal(HttpStatusCode.Forbidden, before.StatusCode);
        }

        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await using var transaction = await db.Database.BeginTransactionAsync();
            var role = await db.Roles.SingleAsync(item => item.Name == roleName);
            var users = await db.Permissions.SingleAsync(item => item.Name == RbacCatalog.UsersPermission);
            var now = DateTimeOffset.UtcNow;
            db.Grants.Add(new Grant
            {
                Id = Guid.NewGuid(),
                RoleId = role.Id,
                PermissionId = users.Id,
                AllActions = true,
                CreatedAt = now,
                UpdatedAt = now
            });
            await db.SaveChangesAsync();
            await BumpVersionAsync(db);
            await transaction.CommitAsync();
        }

        using var after = await SendAsync(_client, HttpMethod.Get, path, cookie);

        Assert.Equal(HttpStatusCode.OK, after.StatusCode);
    }

    [Fact]
    public async Task InconsistentPolicy_Returns503_AndHandlerNotCalled_ThenRecovers()
    {
        var user = await CreateUserWithRolesAsync(_app.Services, RbacCatalog.UserRole);
        var cookie = await AccessCookieAsync(_client, user.Email);
        var path = $"/test/rbac/users/{user.Id}";
        using (var allowed = await SendAsync(_client, HttpMethod.Get, path, cookie))
        {
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        }

        var calls = RbacProtectedTestController.CallsFor(user.Id);
        var (grantId, readId, manageId) = await UserGrantReadAndManageIdsAsync();

        // the `user` grant now lists an action of another permission
        await MoveGrantActionAsync(grantId, readId, manageId);
        using (var broken = await SendAsync(_client, HttpMethod.Get, path, cookie))
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, broken.StatusCode);
            Assert.Equal(calls, RbacProtectedTestController.CallsFor(user.Id));
        }

        await MoveGrantActionAsync(grantId, manageId, readId);
        using var recovered = await SendAsync(_client, HttpMethod.Get, path, cookie);

        Assert.Equal(HttpStatusCode.OK, recovered.StatusCode);
    }

    private async Task<(Guid GrantId, Guid ReadId, Guid ManageId)> UserGrantReadAndManageIdsAsync()
    {
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var actions = await (
            from action in db.PermissionActions
            join permission in db.Permissions on action.PermissionId equals permission.Id
            select new { action.Id, Permission = permission.Name, action.Name }).ToListAsync();
        var readId = actions.Single(item => item.Permission == RbacCatalog.UsersPermission && item.Name == "read").Id;
        var manageId = actions.Single(item => item.Permission == RbacCatalog.RbacPermission && item.Name == RbacCatalog.ManageAction).Id;
        var grantId = await (
            from grant in db.Grants
            join role in db.Roles on grant.RoleId equals role.Id
            where role.Name == RbacCatalog.UserRole
            select grant.Id).SingleAsync();
        return (grantId, readId, manageId);
    }

    private async Task MoveGrantActionAsync(Guid grantId, Guid fromActionId, Guid toActionId)
    {
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "GrantActions" SET "PermissionActionId" = {toActionId}
            WHERE "GrantId" = {grantId} AND "PermissionActionId" = {fromActionId}
            """);
        await BumpVersionAsync(db);
        await transaction.CommitAsync();
    }

    private static Task BumpVersionAsync(AppDbContext db) =>
        db.Database.ExecuteSqlRawAsync("""UPDATE "RbacPolicyStates" SET "Version" = "Version" + 1 WHERE "Id" = 1""");
}
