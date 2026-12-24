using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Repositories;

public sealed class RoleRepository(AppDbContext db) : IRoleRepository
{
    public async Task<IReadOnlyList<Role>> ListAsync(CancellationToken ct) =>
        await db.Roles.AsNoTracking().OrderBy(role => role.Name).ToListAsync(ct);

    public Task<Role?> FindAsync(Guid id, CancellationToken ct) =>
        db.Roles.SingleOrDefaultAsync(role => role.Id == id, ct);

    public Task<int> CountExistingAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var idList = ids.ToArray();
        return db.Roles.CountAsync(role => idList.Contains(role.Id), ct);
    }

    public async Task<bool> IsInUseAsync(Guid id, CancellationToken ct) =>
        await db.Grants.AnyAsync(grant => grant.RoleId == id, ct)
        || await db.UserRoles.AnyAsync(link => link.RoleId == id, ct);

    public void Add(Role role) => db.Roles.Add(role);

    public void Remove(Role role) => db.Roles.Remove(role);
}
