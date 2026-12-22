using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Repositories;

public sealed class UserRoleRepository(AppDbContext db) : IUserRoleRepository
{
    public async Task<IReadOnlyList<Guid>> GetRoleIdsAsync(Guid userId, CancellationToken ct) =>
        await db.UserRoles.AsNoTracking()
            .Where(link => link.UserId == userId)
            .Select(link => link.RoleId)
            .ToListAsync(ct);

    public async Task ReplaceAsync(Guid userId, IReadOnlyCollection<Guid> roleIds, CancellationToken ct)
    {
        await db.UserRoles.Where(link => link.UserId == userId).ExecuteDeleteAsync(ct);
        db.UserRoles.AddRange(roleIds.Select(roleId => new UserRole { UserId = userId, RoleId = roleId }));
    }

    public async Task AssignIfMissingAsync(Guid userId, string roleName, CancellationToken ct)
    {
        // waits for a running bootstrap (FOR UPDATE on this row); a separate statement, so the insert's
        // snapshot is taken after that commit and sees the new roles
        await db.Database.ExecuteSqlRawAsync("""SELECT 1 FROM "RbacPolicyStates" WHERE "Id" = 1 FOR SHARE""", ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "UserRoles" ("UserId", "RoleId")
            SELECT {userId}, "Id" FROM "Roles" WHERE "Name" = {roleName}
            ON CONFLICT DO NOTHING
            """, ct);
    }

    public Task AssignToActiveUsersWithoutRolesAsync(Guid roleId, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "UserRoles" ("UserId", "RoleId")
            SELECT u."Id", {roleId} FROM "Users" u
            WHERE u."Status" = {nameof(UserStatus.Active)}
              AND NOT EXISTS (SELECT 1 FROM "UserRoles" ur WHERE ur."UserId" = u."Id")
            """, ct);

    public void Add(UserRole link) => db.UserRoles.Add(link);
}
