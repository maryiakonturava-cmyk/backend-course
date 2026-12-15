using System.Data;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Repositories;

public sealed class RbacPolicyRepository(AppDbContext db) : IRbacPolicyRepository
{
    private const int StateId = 1;

    public Task<long> GetVersionAsync(CancellationToken ct) =>
        db.RbacPolicyStates.AsNoTracking()
            .Where(state => state.Id == StateId)
            .Select(state => state.Version)
            .SingleAsync(ct);

    public async Task<long> LockVersionAsync(CancellationToken ct) =>
        (await db.RbacPolicyStates
            .FromSqlInterpolated($"SELECT * FROM \"RbacPolicyStates\" WHERE \"Id\" = {StateId} FOR UPDATE")
            .AsNoTracking()
            .SingleAsync(ct)).Version;

    public async Task<long> IncrementVersionAsync(DateTimeOffset now, CancellationToken ct)
    {
        // one statement, so the read and the write cannot drift apart
        var versions = await db.Database.SqlQuery<long>($"""
            UPDATE "RbacPolicyStates" SET "Version" = "Version" + 1, "UpdatedAt" = {now}
            WHERE "Id" = {StateId}
            RETURNING "Version" AS "Value"
            """).ToListAsync(ct);
        return versions.Single();
    }

    public async Task<RbacPolicySnapshot> LoadSnapshotAsync(CancellationToken ct)
    {
        // repeatable read: the version, permissions and grants come from one point in time
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var version = await GetVersionAsync(ct);
        var permissions = await db.Permissions.AsNoTracking().Include(permission => permission.Actions).ToListAsync(ct);
        var grants = await db.Grants.AsNoTracking().Include(grant => grant.Actions).ToListAsync(ct);
        await transaction.CommitAsync(ct);
        return RbacPolicySnapshot.Create(version, permissions, grants);
    }

    public async Task<bool> IsConfigurationEmptyAsync(CancellationToken ct) =>
        !await db.Roles.AnyAsync(ct) && !await db.Permissions.AnyAsync(ct);

    public Task<bool> AnyUserHasPermissionAsync(string permission, string action, CancellationToken ct) =>
        (from link in db.UserRoles
         join grant in db.Grants on link.RoleId equals grant.RoleId
         join granted in db.Permissions on grant.PermissionId equals granted.Id
         where granted.Name == permission
             && db.PermissionActions.Any(known => known.PermissionId == granted.Id
                 && known.Name == action
                 && (grant.AllActions
                     || db.GrantActions.Any(listed => listed.GrantId == grant.Id && listed.PermissionActionId == known.Id)))
         select link).AnyAsync(ct);
}
