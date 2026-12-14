using System.Collections.Frozen;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;

public sealed class RbacPolicySnapshot
{
    // roleId -> permission name -> allowed action names; all-actions grants are expanded at build time
    private readonly FrozenDictionary<Guid, FrozenDictionary<string, FrozenSet<string>>> _grants;

    private RbacPolicySnapshot(long version, FrozenDictionary<Guid, FrozenDictionary<string, FrozenSet<string>>> grants)
    {
        Version = version;
        _grants = grants;
    }

    public long Version { get; }

    public static RbacPolicySnapshot Create(long version, IReadOnlyCollection<Permission> permissions, IReadOnlyCollection<Grant> grants)
    {
        var permissionsById = permissions.ToDictionary(permission => permission.Id);
        var roles = new Dictionary<Guid, Dictionary<string, FrozenSet<string>>>();
        foreach (var grant in grants)
        {
            if (!permissionsById.TryGetValue(grant.PermissionId, out var permission)
                || grant.AllActions != (grant.Actions.Count == 0))
            {
                throw Inconsistent();
            }

            var actionNames = permission.Actions.ToDictionary(action => action.Id, action => action.Name);
            var allowed = grant.AllActions
                ? actionNames.Values
                : grant.Actions.Select(action =>
                    actionNames.TryGetValue(action.PermissionActionId, out var name) ? name : throw Inconsistent());

            if (!roles.TryGetValue(grant.RoleId, out var rolePermissions))
            {
                rolePermissions = [];
                roles[grant.RoleId] = rolePermissions;
            }

            rolePermissions[permission.Name] = allowed.ToFrozenSet(StringComparer.Ordinal);
        }

        return new RbacPolicySnapshot(version, roles.ToFrozenDictionary(
            role => role.Key,
            role => role.Value.ToFrozenDictionary(StringComparer.Ordinal)));
    }

    public bool Allows(IReadOnlyCollection<Guid> roleIds, string permission, string action) =>
        roleIds.Any(roleId => _grants.TryGetValue(roleId, out var permissions)
            && permissions.TryGetValue(permission, out var actions)
            && actions.Contains(action));

    private static InvalidOperationException Inconsistent() => new("RBAC policy is inconsistent.");
}
