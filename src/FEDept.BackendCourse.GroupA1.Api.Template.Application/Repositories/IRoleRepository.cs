using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;

public interface IRoleRepository
{
    // no tracking, ordered by Name
    Task<IReadOnlyList<Role>> ListAsync(CancellationToken ct);

    // tracked
    Task<Role?> FindAsync(Guid id, CancellationToken ct);

    Task<int> CountExistingAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct);

    // true when any grant or user link uses the role
    Task<bool> IsInUseAsync(Guid id, CancellationToken ct);

    void Add(Role role);

    void Remove(Role role);
}
