using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;

public interface IGrantRepository
{
    // no tracking, with Actions, ordered by CreatedAt, Id
    Task<IReadOnlyList<Grant>> ListAsync(CancellationToken ct);

    // tracked, with Actions
    Task<Grant?> FindAsync(Guid id, CancellationToken ct);

    void Add(Grant grant);

    void Remove(Grant grant);
}
