using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence;
using FEDept.BackendCourse.GroupA1.Api.Template.Tests.Auth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;
using static FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac.RbacTestKit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac;

public sealed class RbacAuditTests(RegistrationTestFactory factory) : IClassFixture<RegistrationTestFactory>
{
    private const string Roles = "/admin/rbac/roles";

    [Fact]
    public async Task RoleCreate_LogsAdminOperationSuccess_WithActorEntityVersion()
    {
        var (app, logs) = Create();
        using var _ = app;
        using var client = AuthTestKit.CreateClient(app);
        var (adminId, cookie) = await AdminAsync(app, client);

        var roleId = await CreateAsync(client, cookie, Roles, new { name = UniqueName("role") });

        var version = await GetVersionAsync(app.Services);
        Assert.Contains(AdminLines(logs), line => line.Contains(
            $"ActorUserId={adminId} Operation=CreateRole EntityType=role EntityId={roleId} PolicyVersion={version} Result=success",
            StringComparison.Ordinal));
    }

    [Fact]
    public async Task PermissionReplace_LogsAdminOperation()
    {
        var (app, logs) = Create();
        using var _ = app;
        using var client = AuthTestKit.CreateClient(app);
        var (adminId, cookie) = await AdminAsync(app, client);
        var permissionId = await CreateAsync(client, cookie, "/admin/rbac/permissions", new { name = UniqueName("perm"), actions = new[] { "read" } });

        using var response = await SendAsync(client, HttpMethod.Put, $"/admin/rbac/permissions/{permissionId}", cookie,
            new { name = UniqueName("perm"), actions = new[] { "read", "write" } });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var version = await GetVersionAsync(app.Services);
        Assert.Contains(AdminLines(logs), line => line.Contains(
            $"ActorUserId={adminId} Operation=ReplacePermission EntityType=permission EntityId={permissionId} PolicyVersion={version} Result=success",
            StringComparison.Ordinal));
    }

    [Fact]
    public async Task GrantDelete_LogsAdminOperation()
    {
        var (app, logs) = Create();
        using var _ = app;
        using var client = AuthTestKit.CreateClient(app);
        var (adminId, cookie) = await AdminAsync(app, client);
        var (grantId, _) = await NewAllActionsGrantAsync(app, client, cookie);

        using var response = await SendAsync(client, HttpMethod.Delete, $"/admin/rbac/grants/{grantId}", cookie);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var version = await GetVersionAsync(app.Services);
        Assert.Contains(AdminLines(logs), line => line.Contains(
            $"ActorUserId={adminId} Operation=DeleteGrant EntityType=grant EntityId={grantId} PolicyVersion={version} Result=success",
            StringComparison.Ordinal));
    }

    [Fact]
    public async Task UserRolesReplace_LogsAdminOperation()
    {
        var (app, logs) = Create();
        using var _ = app;
        using var client = AuthTestKit.CreateClient(app);
        var (adminId, cookie) = await AdminAsync(app, client);
        var user = await CreateUserWithRolesAsync(app.Services, RbacCatalog.UserRole);

        using var response = await SendAsync(client, HttpMethod.Put, $"/admin/rbac/users/{user.Id}/roles", cookie,
            new { roleIds = Array.Empty<Guid>() });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var version = await GetVersionAsync(app.Services);
        Assert.Contains(AdminLines(logs), line => line.Contains(
            $"ActorUserId={adminId} Operation=ReplaceUserRoles EntityType=user EntityId={user.Id} PolicyVersion={version} Result=success",
            StringComparison.Ordinal));
    }

    [Fact]
    public async Task RejectedAdmin_400_404_409_AreLogged()
    {
        var (app, logs) = Create();
        using var _ = app;
        using var client = AuthTestKit.CreateClient(app);
        var (adminId, cookie) = await AdminAsync(app, client);
        var taken = UniqueName("role");
        await CreateAsync(client, cookie, Roles, new { name = taken });
        var unknownId = Guid.NewGuid();

        using (var malformed = new HttpRequestMessage(HttpMethod.Post, Roles))
        {
            malformed.Content = new StringContent("{\"name\":", Encoding.UTF8, "application/json");
            malformed.Headers.Add("Cookie", cookie);
            using var response = await client.SendAsync(malformed);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        using (var invalid = await SendAsync(client, HttpMethod.Post, Roles, cookie, new { name = "1abc" }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }

        using (var notFound = await SendAsync(client, HttpMethod.Delete, $"{Roles}/{unknownId}", cookie))
        {
            Assert.Equal(HttpStatusCode.NotFound, notFound.StatusCode);
        }

        using (var conflict = await SendAsync(client, HttpMethod.Post, Roles, cookie, new { name = taken }))
        {
            Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        }

        var lines = AdminLines(logs);
        Assert.Contains(lines, line => line.Contains(
            $"ActorUserId={adminId} Operation=CreateRole EntityType=(null) EntityId=(null) PolicyVersion=(null) Result=invalid Category=(null)",
            StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains(
            $"ActorUserId={adminId} Operation=CreateRole EntityType=role EntityId=(null) PolicyVersion=(null) Result=invalid Category=name",
            StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains(
            $"ActorUserId={adminId} Operation=DeleteRole EntityType=role EntityId={unknownId} PolicyVersion=(null) Result=not_found",
            StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains(
            $"ActorUserId={adminId} Operation=CreateRole EntityType=role EntityId=(null) PolicyVersion=(null) Result=conflict Category=name_taken",
            StringComparison.Ordinal));
    }

    [Fact]
    public async Task NonAdmin_403_LogsAccessRejectedDenied_WithPermissionActionOperation()
    {
        var (app, logs) = Create();
        using var _ = app;
        using var client = AuthTestKit.CreateClient(app);
        var user = await CreateUserWithRolesAsync(app.Services, RbacCatalog.UserRole);
        var cookie = await AccessCookieAsync(client, user.Email);

        using var response = await SendAsync(client, HttpMethod.Get, Roles, cookie);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains(logs.Messages, line =>
            line.Contains($"RBAC audit EventName=AccessRejected ActorUserId={user.Id} Permission=rbac Action=manage Operation=", StringComparison.Ordinal)
            && line.Contains("RbacAdminController.ListRoles", StringComparison.Ordinal)
            && line.Contains("Result=denied", StringComparison.Ordinal));
    }

    [Fact]
    public async Task UnavailablePolicy_LogsAccessRejectedUnavailable_AndSnapshotReloadFailed()
    {
        var (app, logs) = Create();
        using var _ = app;
        using var client = AuthTestKit.CreateClient(app);
        var (adminId, cookie) = await AdminAsync(app, client);
        var (grantId, actionId) = await NewAllActionsGrantAsync(app, client, cookie);

        // an all-actions grant that also lists an action breaks the snapshot's integrity check
        await ExecuteWithVersionBumpAsync(app, $"""INSERT INTO "GrantActions" ("GrantId", "PermissionActionId") VALUES ({grantId}, {actionId})""");
        try
        {
            using var response = await SendAsync(client, HttpMethod.Get, Roles, cookie);

            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.Contains(logs.Messages, line =>
                line.Contains($"RBAC audit EventName=AccessRejected ActorUserId={adminId} Permission=rbac Action=manage", StringComparison.Ordinal)
                && line.Contains("Result=unavailable", StringComparison.Ordinal));
            Assert.Contains(logs.Messages, line => line.Contains("RBAC audit EventName=SnapshotReloadFailed ErrorType=", StringComparison.Ordinal));
        }
        finally
        {
            await ExecuteWithVersionBumpAsync(app, $"""DELETE FROM "GrantActions" WHERE "GrantId" = {grantId}""");
        }

        using var recovered = await SendAsync(client, HttpMethod.Get, Roles, cookie);
        Assert.Equal(HttpStatusCode.OK, recovered.StatusCode);
    }

    [Fact]
    public async Task SuccessfulChange_LogsPolicyVersionChanged_AndNextRequestLogsSnapshotReloaded()
    {
        var (app, logs) = Create();
        using var _ = app;
        using var client = AuthTestKit.CreateClient(app);
        var (adminId, cookie) = await AdminAsync(app, client);

        await CreateAsync(client, cookie, Roles, new { name = UniqueName("role") });
        var version = await GetVersionAsync(app.Services);
        using var next = await SendAsync(client, HttpMethod.Get, Roles, cookie);

        Assert.Equal(HttpStatusCode.OK, next.StatusCode);
        Assert.Contains(logs.Messages, line =>
            line.Contains($"RBAC audit EventName=PolicyVersionChanged ActorUserId={adminId} Version={version}", StringComparison.Ordinal));
        Assert.Contains(logs.Messages, line =>
            line.Contains($"RBAC audit EventName=SnapshotReloaded Version={version}", StringComparison.Ordinal));
    }

    [Fact]
    public async Task NoSecrets_DescriptionOrBody_InAnyLine()
    {
        const string marker = "secret-description-marker";
        var (app, logs) = Create();
        using var _ = app;
        using var client = AuthTestKit.CreateClient(app);
        var (_, cookie) = await AdminAsync(app, client);
        var jwt = cookie["access_token=".Length..];

        await CreateAsync(client, cookie, Roles, new { name = UniqueName("role"), description = marker });
        using (var rejected = await SendAsync(client, HttpMethod.Post, Roles, cookie, new { name = "1abc", description = marker }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        }

        Assert.NotEmpty(AdminLines(logs));
        Assert.All(logs.Messages, line =>
        {
            Assert.DoesNotContain(marker, line, StringComparison.Ordinal);
            Assert.DoesNotContain("access_token", line, StringComparison.Ordinal);
            Assert.DoesNotContain(jwt, line, StringComparison.Ordinal);
        });
    }

    private (WebApplicationFactory<Program> App, CapturingLoggerProvider Logs) Create()
    {
        var logs = new CapturingLoggerProvider();
        var app = factory.WithWebHostBuilder(builder => builder.ConfigureLogging(logging =>
        {
            logging.ClearProviders();
            logging.AddProvider(logs);
        }));
        return (app, logs);
    }

    private static async Task<(Guid Id, string Cookie)> AdminAsync(WebApplicationFactory<Program> app, HttpClient client)
    {
        var admin = await EnsureAdminAsync(app.Services);
        return (admin.Id, await AccessCookieAsync(client, admin.Email));
    }

    private static async Task<Guid> CreateAsync(HttpClient client, string cookie, string path, object body)
    {
        using var response = await SendAsync(client, HttpMethod.Post, path, cookie, body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    // a new role with an all-actions grant on a new permission that has the single action "read"
    private static async Task<(Guid GrantId, Guid ReadActionId)> NewAllActionsGrantAsync(WebApplicationFactory<Program> app,
        HttpClient client, string cookie)
    {
        var permissionId = await CreateAsync(client, cookie, "/admin/rbac/permissions", new { name = UniqueName("perm"), actions = new[] { "read" } });
        var roleId = await CreateAsync(client, cookie, Roles, new { name = UniqueName("role") });
        var grantId = await CreateAsync(client, cookie, "/admin/rbac/grants", new { roleId, permissionId });
        using var scope = app.Services.CreateScope();
        var readActionId = await scope.ServiceProvider.GetRequiredService<AppDbContext>().PermissionActions
            .Where(action => action.PermissionId == permissionId)
            .Select(action => action.Id)
            .SingleAsync();
        return (grantId, readActionId);
    }

    private static async Task ExecuteWithVersionBumpAsync(WebApplicationFactory<Program> app, FormattableString sql)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlInterpolatedAsync(sql);
        await db.Database.ExecuteSqlRawAsync("""UPDATE "RbacPolicyStates" SET "Version" = "Version" + 1""");
        await transaction.CommitAsync();
    }

    private static List<string> AdminLines(CapturingLoggerProvider logs) =>
        [.. logs.Messages.Where(line => line.Contains("RBAC audit EventName=AdminOperation", StringComparison.Ordinal))];
}
