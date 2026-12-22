using System.Net;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Services;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence;
using FEDept.BackendCourse.GroupA1.Api.Template.Tests.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac;

public sealed class BootstrapTests(RegistrationTestFactory factory) : IClassFixture<RegistrationTestFactory>
{
    // one ordered test: the class database starts empty and every step depends on the previous one
    [Fact]
    public async Task Bootstrap_Lifecycle_SkipsThenCompletesThenIsNotNeeded()
    {
        var candidate = NewUser(UserStatus.Active);
        var activeUser = NewUser(UserStatus.Active);
        var pendingUser = NewUser(UserStatus.Pending);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Users.AddRange(candidate, activeUser, pendingUser);
            await db.SaveChangesAsync();
        }

        Assert.Equal(RbacBootstrapResult.NoAdminConfigured, await BootstrapAsync(null));
        await AssertNothingWrittenAsync();

        Assert.Equal(RbacBootstrapResult.AdminNotFound, await BootstrapAsync(Guid.NewGuid()));
        await AssertNothingWrittenAsync();

        Assert.Equal(RbacBootstrapResult.Completed, await BootstrapAsync(candidate.Id));
        await AssertCatalogAsync(candidate.Id, activeUser.Id, pendingUser.Id);

        Assert.Equal(RbacBootstrapResult.NotNeeded, await BootstrapAsync(candidate.Id));
        await AssertCatalogAsync(candidate.Id, activeUser.Id, pendingUser.Id);
    }

    [Fact]
    public void Startup_InvalidBootstrapAdminId_FailsWithOptionsValidation()
    {
        using var app = factory.WithSettings(new Dictionary<string, string?> { ["RBAC_BOOTSTRAP_ADMIN_USER_ID"] = "not-a-guid" });

        var exception = Assert.Throws<OptionsValidationException>(() => app.CreateClient());

        Assert.Contains("RBAC_BOOTSTRAP_ADMIN_USER_ID must be a GUID.", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Startup_WithoutEnvVar_StaysEmpty_UnknownAdminIsUnhealthy_ThenWithEnvVar_Bootstraps()
    {
        // own database: the lifecycle test above bootstraps the class database
        var app = new RegistrationTestFactory();
        await app.InitializeAsync();
        try
        {
            using (var client = app.CreateClient())
            using (var health = await client.GetAsync("/health"))
            {
                Assert.Equal("Healthy", await health.Content.ReadAsStringAsync());
            }

            using (var scope = app.Services.CreateScope())
            {
                Assert.Empty(await scope.ServiceProvider.GetRequiredService<AppDbContext>().Roles.ToListAsync());
            }

            // configured but skipped (no such user): nothing signals it except /health
            using (var unknown = app.WithSettings(new Dictionary<string, string?> { ["RBAC_BOOTSTRAP_ADMIN_USER_ID"] = Guid.NewGuid().ToString() }))
            using (var client = AuthTestKit.CreateClient(unknown))
            using (var health = await client.GetAsync("/health"))
            {
                Assert.Equal(HttpStatusCode.ServiceUnavailable, health.StatusCode);
            }

            var adminId = await AuthTestKit.CreateUserAsync(app.Services, AuthTestKit.NewEmail());
            using (var configured = app.WithSettings(new Dictionary<string, string?> { ["RBAC_BOOTSTRAP_ADMIN_USER_ID"] = adminId.ToString() }))
            using (var client = AuthTestKit.CreateClient(configured))
            using (var health = await client.GetAsync("/health"))
            {
                Assert.Equal(HttpStatusCode.OK, health.StatusCode);
            }

            using var afterScope = app.Services.CreateScope();
            var db = afterScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var adminRoles = await (
                from link in db.UserRoles
                join role in db.Roles on link.RoleId equals role.Id
                where link.UserId == adminId
                select role.Name).ToListAsync();
            Assert.Equal(["admin"], adminRoles);
            Assert.Equal(1, (await db.RbacPolicyStates.SingleAsync()).Version);
        }
        finally
        {
            await ((IAsyncLifetime)app).DisposeAsync();
        }
    }

    private async Task<RbacBootstrapResult> BootstrapAsync(Guid? adminUserId)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IRbacBootstrapService>()
            .BootstrapAsync(adminUserId, CancellationToken.None);
    }

    private async Task AssertNothingWrittenAsync()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Empty(await db.Roles.ToListAsync());
        Assert.Empty(await db.Permissions.ToListAsync());
        Assert.Empty(await db.UserRoles.ToListAsync());
        Assert.Equal(0, (await db.RbacPolicyStates.SingleAsync()).Version);
    }

    private async Task AssertCatalogAsync(Guid candidateId, Guid activeUserId, Guid pendingUserId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var permissions = await db.Permissions.Include(permission => permission.Actions).ToListAsync();
        Assert.Equal(
            ["rbac:manage", "users:delete,delete_any,list,read,read_any,update,update_any"],
            permissions
                .Select(permission => $"{permission.Name}:{string.Join(',', permission.Actions.Select(action => action.Name).Order())}")
                .Order());

        var roles = await db.Roles.ToDictionaryAsync(role => role.Id, role => role.Name);
        Assert.Equal(["admin", "user"], roles.Values.Order());

        var actionNames = permissions.SelectMany(permission => permission.Actions).ToDictionary(action => action.Id, action => action.Name);
        var permissionNames = permissions.ToDictionary(permission => permission.Id, permission => permission.Name);
        var grants = await db.Grants.Include(grant => grant.Actions).ToListAsync();
        Assert.Equal(
            ["admin/rbac:manage", "admin/users:*", "user/users:delete,read,update"],
            grants
                .Select(grant => $"{roles[grant.RoleId]}/{permissionNames[grant.PermissionId]}:" + (grant.AllActions
                    ? "*"
                    : string.Join(',', grant.Actions.Select(action => actionNames[action.PermissionActionId]).Order())))
                .Order());
        Assert.All(grants, grant => Assert.Equal(grant.AllActions, grant.Actions.Count == 0));

        var links = await db.UserRoles.ToListAsync();
        Assert.Equal(["admin"], links.Where(link => link.UserId == candidateId).Select(link => roles[link.RoleId]));
        Assert.Equal(["user"], links.Where(link => link.UserId == activeUserId).Select(link => roles[link.RoleId]));
        Assert.DoesNotContain(links, link => link.UserId == pendingUserId);
        Assert.Equal(2, links.Count);

        Assert.Equal(1, (await db.RbacPolicyStates.SingleAsync()).Version);
    }

    private static User NewUser(UserStatus status)
    {
        var now = DateTimeOffset.UtcNow;
        return new User
        {
            Id = Guid.NewGuid(),
            Email = $"rbac-{Guid.NewGuid():N}@example.com",
            PasswordHash = "hash",
            Status = status,
            CreatedAt = now,
            UpdatedAt = now
        };
    }
}
