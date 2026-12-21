using System.Net.Http.Json;
using System.Text.Json;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Services;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence;
using FEDept.BackendCourse.GroupA1.Api.Template.Tests.Authorization;
using FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Users;

internal static class UserProfileTestKit
{
    // an active user whose only role grants exactly these users actions; none means no role at all
    public static async Task<(Guid Id, string Cookie)> CreateCallerAsync(RegistrationTestFactory factory, params string[] usersActions)
    {
        if (usersActions.Length == 0)
        {
            var plain = await Auth.AuthTestKit.CreateUserAsync(factory.Services, Auth.AuthTestKit.NewEmail());
            return (plain, factory.AccessCookie(plain));
        }

        var role = await RbacTestKit.CreateRoleAsync(factory.Services);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var roleId = await db.Roles.Where(item => item.Name == role).Select(item => item.Id).SingleAsync();
            var permissionId = await db.Permissions.Where(item => item.Name == RbacCatalog.UsersPermission)
                .Select(item => item.Id).SingleAsync();
            var actionIds = await db.PermissionActions
                .Where(action => action.PermissionId == permissionId && usersActions.Contains(action.Name))
                .Select(action => action.Id)
                .ToListAsync();
            var now = DateTimeOffset.UtcNow;
            var grantId = Guid.NewGuid();
            db.Grants.Add(new Grant
            {
                Id = grantId,
                RoleId = roleId,
                PermissionId = permissionId,
                AllActions = false,
                CreatedAt = now,
                UpdatedAt = now,
                Actions = [.. actionIds.Select(id => new GrantAction { GrantId = grantId, PermissionActionId = id })]
            });
            await db.SaveChangesAsync();
            // a new version makes every app instance reload its cached snapshot
            await db.Database.ExecuteSqlRawAsync("UPDATE \"RbacPolicyStates\" SET \"Version\" = \"Version\" + 1 WHERE \"Id\" = 1");
        }

        var (id, _) = await RbacTestKit.CreateUserWithRolesAsync(factory.Services, role);
        return (id, factory.AccessCookie(id));
    }

    public static async Task SetProfileAsync(IServiceProvider services, Guid userId, string? displayName, string? photoKey)
    {
        using var scope = services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users
            .Where(user => user.Id == userId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(user => user.DisplayName, displayName)
                .SetProperty(user => user.PhotoKey, photoKey));
    }

    public static async Task<string> EmailAsync(IServiceProvider services, Guid userId)
    {
        using var scope = services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users
            .Where(user => user.Id == userId).Select(user => user.Email).SingleAsync();
    }

    public static void WritePhoto(RegistrationTestFactory factory, string key, byte[] bytes) =>
        File.WriteAllBytes(Path.Combine(factory.PhotoRoot, key), bytes);

    public static Task<HttpResponseMessage> GetAsync(HttpClient client, string path, string? cookie) =>
        RbacTestKit.SendAsync(client, HttpMethod.Get, path, cookie);

    public static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();

    // the audit text only, without the category and the scopes (which carry the request path)
    public static IEnumerable<string> AuditLines(Auth.CapturingLoggerProvider logs) =>
        logs.Messages.Select(line => line.Split(" | ")[1]).Where(line => line.StartsWith("UserProfile audit", StringComparison.Ordinal));
}

// read_any cannot be checked; every other check goes to the real authorizer
internal sealed class ReadAnyDownAuthorizer(IRbacAuthorizer inner) : IRbacAuthorizer
{
    public Task<AccessDecision> AuthorizeAsync(Guid userId, string permission, string action, CancellationToken ct) =>
        action == "read_any"
            ? Task.FromResult<AccessDecision>(new AccessDecision.Unavailable("rbac_snapshot", null))
            : inner.AuthorizeAsync(userId, permission, action, ct);

    public Task<bool> IsPolicyAvailableAsync(CancellationToken ct) => inner.IsPolicyAvailableAsync(ct);
}

// the profile and photo lookups fail like a lost connection; the session check still works
internal sealed class LookupDownUserRepository(IUserRepository inner) : IUserRepository
{
    private static NpgsqlException Down => new("lookup down");

    public Task<UserProfileRow?> FindProfileAsync(Guid id, CancellationToken ct) => throw Down;

    public Task<UserPhotoRow?> FindPhotoAsync(Guid id, CancellationToken ct) => throw Down;

    public Task<User?> FindByEmailAsync(string normalizedEmail, CancellationToken ct) => inner.FindByEmailAsync(normalizedEmail, ct);

    public Task<User?> FindByIdAsync(Guid id, CancellationToken ct) => inner.FindByIdAsync(id, ct);

    public Task<bool> IsActiveAsync(Guid id, CancellationToken ct) => inner.IsActiveAsync(id, ct);

    public Task<bool> IsPendingAsync(Guid id, CancellationToken ct) => inner.IsPendingAsync(id, ct);

    public Task<User?> LockAsync(Guid id, CancellationToken ct) => inner.LockAsync(id, ct);

    public Task<bool> TryActivateAsync(Guid id, DateTimeOffset now, CancellationToken ct) => inner.TryActivateAsync(id, now, ct);

    public void Add(User user) => inner.Add(user);
}
