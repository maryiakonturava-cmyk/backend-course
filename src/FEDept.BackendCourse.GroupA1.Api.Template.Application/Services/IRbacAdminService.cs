using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Services;

// every change locks the policy row, bumps the version and writes an audit line, in one transaction
public interface IRbacAdminService
{
    // ordered by name
    Task<IReadOnlyList<RoleDetails>> ListRolesAsync(CancellationToken ct);

    Task<RbacResult<RoleDetails>> CreateRoleAsync(Guid actorUserId, string name, string? description, CancellationToken ct);

    Task<RbacResult<RoleDetails>> ReplaceRoleAsync(Guid actorUserId, Guid roleId, string name, string? description, CancellationToken ct);

    // Conflict(InUse) while a grant or a user link uses the role
    Task<RbacResult<Guid>> DeleteRoleAsync(Guid actorUserId, Guid roleId, CancellationToken ct);

    // ordered by name
    Task<IReadOnlyList<PermissionDetails>> ListPermissionsAsync(CancellationToken ct);

    Task<RbacResult<PermissionDetails>> CreatePermissionAsync(Guid actorUserId, string name, string? description,
        IReadOnlyList<string?> actions, CancellationToken ct);

    // kept actions keep their ids; Conflict(ActionInUse) when a removed action is listed by a grant
    Task<RbacResult<PermissionDetails>> ReplacePermissionAsync(Guid actorUserId, Guid permissionId, string name, string? description,
        IReadOnlyList<string?> actions, CancellationToken ct);

    // Conflict(InUse) while any grant uses the permission
    Task<RbacResult<Guid>> DeletePermissionAsync(Guid actorUserId, Guid permissionId, CancellationToken ct);

    // ordered by CreatedAt, then Id
    Task<IReadOnlyList<GrantDetails>> ListGrantsAsync(CancellationToken ct);

    // null or empty actions = all actions; Conflict(GrantExists) when the role already has a grant on the permission
    Task<RbacResult<GrantDetails>> CreateGrantAsync(Guid actorUserId, Guid roleId, Guid permissionId,
        IReadOnlyList<string?>? actions, CancellationToken ct);

    // replaces the role, permission and actions
    Task<RbacResult<GrantDetails>> ReplaceGrantAsync(Guid actorUserId, Guid grantId, Guid roleId, Guid permissionId,
        IReadOnlyList<string?>? actions, CancellationToken ct);

    Task<RbacResult<Guid>> DeleteGrantAsync(Guid actorUserId, Guid grantId, CancellationToken ct);

    // read only: no version change
    Task<RbacResult<UserRolesDetails>> GetUserRolesAsync(Guid actorUserId, Guid userId, CancellationToken ct);

    // replaces every link of the user; an empty list removes all roles
    Task<RbacResult<UserRolesDetails>> ReplaceUserRolesAsync(Guid actorUserId, Guid userId, IReadOnlyList<Guid> roleIds,
        CancellationToken ct);
}
