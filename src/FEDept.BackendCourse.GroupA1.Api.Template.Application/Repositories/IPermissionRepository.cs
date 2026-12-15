using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;

public interface IPermissionRepository
{
    // no tracking, with Actions, ordered by Name
    Task<IReadOnlyList<Permission>> ListAsync(CancellationToken ct);

    // tracked, with Actions
    Task<Permission?> FindAsync(Guid id, CancellationToken ct);

    Task<bool> HasGrantsAsync(Guid id, CancellationToken ct);

    // true when any grant lists one of these actions explicitly
    Task<bool> AnyExplicitlyGrantedAsync(IReadOnlyCollection<Guid> actionIds, CancellationToken ct);

    void Add(Permission permission);

    void Remove(Permission permission);
}
