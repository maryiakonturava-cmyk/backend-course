using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Repositories;

public sealed class PermissionRepository(AppDbContext db) : IPermissionRepository
{
    public async Task<IReadOnlyList<Permission>> ListAsync(CancellationToken ct) =>
        await db.Permissions.AsNoTracking()
            .Include(permission => permission.Actions.OrderBy(action => action.Name))
            .OrderBy(permission => permission.Name)
            .ToListAsync(ct);

    public Task<Permission?> FindAsync(Guid id, CancellationToken ct) =>
        db.Permissions.Include(permission => permission.Actions)
            .SingleOrDefaultAsync(permission => permission.Id == id, ct);

    public Task<bool> HasGrantsAsync(Guid id, CancellationToken ct) =>
        db.Grants.AnyAsync(grant => grant.PermissionId == id, ct);

    public Task<bool> AnyExplicitlyGrantedAsync(IReadOnlyCollection<Guid> actionIds, CancellationToken ct)
    {
        var idList = actionIds.ToArray();
        return db.GrantActions.AnyAsync(action => idList.Contains(action.PermissionActionId), ct);
    }

    public void Add(Permission permission) => db.Permissions.Add(permission);

    public void Remove(Permission permission) => db.Permissions.Remove(permission);
}
