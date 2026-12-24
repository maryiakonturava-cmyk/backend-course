using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;

public interface IRbacPolicyRepository
{
    Task<long> GetVersionAsync(CancellationToken ct);

    // SELECT ... FOR UPDATE on the single row, so policy writes run one at a time; call inside a transaction
    Task<long> LockVersionAsync(CancellationToken ct);

    // Version + 1 and UpdatedAt = now; returns the new version
    Task<long> IncrementVersionAsync(DateTimeOffset now, CancellationToken ct);

    // reads version, permissions and grants in one REPEATABLE READ transaction; throws when the data is inconsistent;
    // never call inside another transaction
    Task<RbacPolicySnapshot> LoadSnapshotAsync(CancellationToken ct);

    // no roles and no permissions
    Task<bool> IsConfigurationEmptyAsync(CancellationToken ct);

    // true when some user holds a role whose grant on the permission covers the action, and the action exists;
    // sees the current transaction's saved changes
    Task<bool> AnyUserHasPermissionAsync(string permission, string action, CancellationToken ct);
}
