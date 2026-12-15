using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Repositories;

public sealed class GrantRepository(AppDbContext db) : IGrantRepository
{
    public async Task<IReadOnlyList<Grant>> ListAsync(CancellationToken ct) =>
        await db.Grants.AsNoTracking()
            .Include(grant => grant.Actions)
            .OrderBy(grant => grant.CreatedAt)
            .ThenBy(grant => grant.Id)
            .ToListAsync(ct);

    public Task<Grant?> FindAsync(Guid id, CancellationToken ct) =>
        db.Grants.Include(grant => grant.Actions).SingleOrDefaultAsync(grant => grant.Id == id, ct);

    public void Add(Grant grant) => db.Grants.Add(grant);

    public void Remove(Grant grant) => db.Grants.Remove(grant);
}
