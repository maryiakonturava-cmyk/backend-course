using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Repositories;

public sealed class GrantRepository(AppDbContext db) : IGrantRepository
{
    public async Task<IReadOnlyList<GrantDetails>> ListAsync(CancellationToken ct)
    {
        // one statement: a grant never names an action this read cannot see, even during a change
        var rows = await db.Grants.AsNoTracking()
            .OrderBy(grant => grant.CreatedAt)
            .ThenBy(grant => grant.Id)
            .Select(grant => new
            {
                grant.Id,
                grant.RoleId,
                grant.PermissionId,
                grant.AllActions,
                grant.CreatedAt,
                grant.UpdatedAt,
                Actions = db.PermissionActions
                    .Where(known => grant.Actions.Any(listed => listed.PermissionActionId == known.Id))
                    .Select(known => known.Name)
                    .ToList()
            })
            .ToListAsync(ct);
        return [.. rows.Select(row => new GrantDetails(row.Id, row.RoleId, row.PermissionId, row.AllActions,
            [.. row.Actions.Order(StringComparer.Ordinal)], row.CreatedAt, row.UpdatedAt))];
    }

    public Task<Grant?> FindAsync(Guid id, CancellationToken ct) =>
        db.Grants.Include(grant => grant.Actions).SingleOrDefaultAsync(grant => grant.Id == id, ct);

    public void Add(Grant grant) => db.Grants.Add(grant);

    public void Remove(Grant grant) => db.Grants.Remove(grant);
}
