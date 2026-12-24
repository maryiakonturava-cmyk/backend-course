using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;

public interface IUserRoleRepository
{
    // no tracking, ordered
    Task<IReadOnlyList<Guid>> GetRoleIdsAsync(Guid userId, CancellationToken ct);

    // deletes the user's links at once and stages the new ones for IUnitOfWork.SaveChangesAsync; call inside a transaction
    Task ReplaceAsync(Guid userId, IReadOnlyCollection<Guid> roleIds, CancellationToken ct);

    // links the role with this name to the user if the link is missing; no-op when the role does not exist;
    // first takes a shared lock on the policy row, so it waits for a running bootstrap; call inside a transaction
    Task AssignIfMissingAsync(Guid userId, string roleName, CancellationToken ct);

    // links roleId to every Active user that has no role yet
    Task AssignToActiveUsersWithoutRolesAsync(Guid roleId, CancellationToken ct);

    void Add(UserRole link);
}
