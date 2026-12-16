using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;

public interface IGrantRepository
{
    // ordered by CreatedAt, Id; action names sorted ordinal
    Task<IReadOnlyList<GrantDetails>> ListAsync(CancellationToken ct);

    // tracked, with Actions
    Task<Grant?> FindAsync(Guid id, CancellationToken ct);

    void Add(Grant grant);

    void Remove(Grant grant);
}
