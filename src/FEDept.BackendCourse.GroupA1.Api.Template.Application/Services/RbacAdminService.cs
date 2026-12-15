using FEDept.BackendCourse.GroupA1.Api.Template.Application.Audit;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Services;

public sealed class RbacAdminService(
    IUnitOfWork unitOfWork,
    IRbacPolicyRepository policy,
    IRoleRepository roles,
    IPermissionRepository permissions,
    IGrantRepository grants,
    IUserRoleRepository userRoles,
    IUserRepository users,
    RbacAudit audit,
    TimeProvider timeProvider) : IRbacAdminService
{
    private const string RoleEntity = "role";
    private const string PermissionEntity = "permission";
    private const string GrantEntity = "grant";
    private const string UserEntity = "user";

    public async Task<IReadOnlyList<RoleDetails>> ListRolesAsync(CancellationToken ct) =>
        [.. (await roles.ListAsync(ct)).Select(ToDetails)];

    public Task<RbacResult<RoleDetails>> CreateRoleAsync(Guid actorUserId, string name, string? description, CancellationToken ct)
    {
        const string operation = "CreateRole";
        if (ValidateNameAndDescription<RoleDetails>(name, description) is { } invalid)
        {
            return Task.FromResult(Rejected(actorUserId, operation, RoleEntity, null, invalid));
        }

        return ChangeAsync(actorUserId, operation, RoleEntity, null, RbacConflict.NameTaken, role => role.Id, _ =>
        {
            var now = timeProvider.GetUtcNow();
            RbacNames.TryNormalize(name, out var normalized);
            var role = new Role
            {
                Id = Guid.NewGuid(),
                Name = normalized,
                Description = RbacNames.NormalizeDescription(description),
                CreatedAt = now,
                UpdatedAt = now
            };
            roles.Add(role);
            return Task.FromResult<RbacResult<RoleDetails>>(new RbacResult<RoleDetails>.Ok(ToDetails(role)));
        }, ct);
    }

    public Task<RbacResult<RoleDetails>> ReplaceRoleAsync(Guid actorUserId, Guid roleId, string name, string? description, CancellationToken ct)
    {
        const string operation = "ReplaceRole";
        if (ValidateNameAndDescription<RoleDetails>(name, description) is { } invalid)
        {
            return Task.FromResult(Rejected(actorUserId, operation, RoleEntity, roleId, invalid));
        }

        return ChangeAsync<RoleDetails>(actorUserId, operation, RoleEntity, roleId, RbacConflict.NameTaken, role => role.Id, async token =>
        {
            if (await roles.FindAsync(roleId, token) is not { } role)
            {
                return RbacResult<RoleDetails>.NotFound.Instance;
            }

            RbacNames.TryNormalize(name, out var normalized);
            role.Name = normalized;
            role.Description = RbacNames.NormalizeDescription(description);
            role.UpdatedAt = timeProvider.GetUtcNow();
            return new RbacResult<RoleDetails>.Ok(ToDetails(role));
        }, ct);
    }

    public Task<RbacResult<Guid>> DeleteRoleAsync(Guid actorUserId, Guid roleId, CancellationToken ct) =>
        ChangeAsync<Guid>(actorUserId, "DeleteRole", RoleEntity, roleId, null, id => id, async token =>
        {
            if (await roles.FindAsync(roleId, token) is not { } role)
            {
                return RbacResult<Guid>.NotFound.Instance;
            }

            if (await roles.IsInUseAsync(roleId, token))
            {
                return new RbacResult<Guid>.Conflict(RbacConflict.InUse);
            }

            roles.Remove(role);
            return new RbacResult<Guid>.Ok(roleId);
        }, ct);

    public async Task<IReadOnlyList<PermissionDetails>> ListPermissionsAsync(CancellationToken ct) =>
        [.. (await permissions.ListAsync(ct)).Select(ToDetails)];

    public Task<RbacResult<PermissionDetails>> CreatePermissionAsync(Guid actorUserId, string name, string? description,
        IReadOnlyList<string?> actions, CancellationToken ct)
    {
        const string operation = "CreatePermission";
        var invalidActions = ValidateActions<PermissionDetails>(actions, out var actionNames);
        if ((ValidateNameAndDescription<PermissionDetails>(name, description) ?? invalidActions) is { } invalid)
        {
            return Task.FromResult(Rejected(actorUserId, operation, PermissionEntity, null, invalid));
        }

        return ChangeAsync(actorUserId, operation, PermissionEntity, null, RbacConflict.NameTaken, permission => permission.Id, _ =>
        {
            var now = timeProvider.GetUtcNow();
            RbacNames.TryNormalize(name, out var normalized);
            var permission = new Permission
            {
                Id = Guid.NewGuid(),
                Name = normalized,
                Description = RbacNames.NormalizeDescription(description),
                CreatedAt = now,
                UpdatedAt = now,
                Actions = [.. actionNames.Select(action => new PermissionAction { Name = action })]
            };
            permissions.Add(permission);
            return Task.FromResult<RbacResult<PermissionDetails>>(new RbacResult<PermissionDetails>.Ok(ToDetails(permission)));
        }, ct);
    }

    public Task<RbacResult<PermissionDetails>> ReplacePermissionAsync(Guid actorUserId, Guid permissionId, string name, string? description,
        IReadOnlyList<string?> actions, CancellationToken ct)
    {
        const string operation = "ReplacePermission";
        var invalidActions = ValidateActions<PermissionDetails>(actions, out var actionNames);
        if ((ValidateNameAndDescription<PermissionDetails>(name, description) ?? invalidActions) is { } invalid)
        {
            return Task.FromResult(Rejected(actorUserId, operation, PermissionEntity, permissionId, invalid));
        }

        return ChangeAsync<PermissionDetails>(actorUserId, operation, PermissionEntity, permissionId, RbacConflict.NameTaken,
            permission => permission.Id, async token =>
            {
                if (await permissions.FindAsync(permissionId, token) is not { } permission)
                {
                    return RbacResult<PermissionDetails>.NotFound.Instance;
                }

                var removed = permission.Actions.Where(action => !actionNames.Contains(action.Name)).ToList();
                if (removed.Count > 0
                    && await permissions.AnyExplicitlyGrantedAsync([.. removed.Select(action => action.Id)], token))
                {
                    return new RbacResult<PermissionDetails>.Conflict(RbacConflict.ActionInUse);
                }

                // kept actions keep their ids; all-actions grants follow the new set without changes
                permission.Actions.RemoveAll(removed.Contains);
                var kept = permission.Actions.Select(action => action.Name).ToHashSet(StringComparer.Ordinal);
                // no Id: a set key on an entity found through a navigation would be read as an existing row
                permission.Actions.AddRange(actionNames.Where(action => !kept.Contains(action))
                    .Select(action => new PermissionAction { Name = action }));

                RbacNames.TryNormalize(name, out var normalized);
                permission.Name = normalized;
                permission.Description = RbacNames.NormalizeDescription(description);
                permission.UpdatedAt = timeProvider.GetUtcNow();
                return new RbacResult<PermissionDetails>.Ok(ToDetails(permission));
            }, ct);
    }

    public Task<RbacResult<Guid>> DeletePermissionAsync(Guid actorUserId, Guid permissionId, CancellationToken ct) =>
        ChangeAsync<Guid>(actorUserId, "DeletePermission", PermissionEntity, permissionId, null, id => id, async token =>
        {
            if (await permissions.FindAsync(permissionId, token) is not { } permission)
            {
                return RbacResult<Guid>.NotFound.Instance;
            }

            if (await permissions.HasGrantsAsync(permissionId, token))
            {
                return new RbacResult<Guid>.Conflict(RbacConflict.InUse);
            }

            // the actions go with it (cascade)
            permissions.Remove(permission);
            return new RbacResult<Guid>.Ok(permissionId);
        }, ct);

    public async Task<IReadOnlyList<GrantDetails>> ListGrantsAsync(CancellationToken ct)
    {
        var actionNames = (await permissions.ListAsync(ct))
            .SelectMany(permission => permission.Actions)
            .ToDictionary(action => action.Id, action => action.Name);
        return [.. (await grants.ListAsync(ct)).Select(grant => ToDetails(grant, actionNames))];
    }

    public Task<RbacResult<GrantDetails>> CreateGrantAsync(Guid actorUserId, Guid roleId, Guid permissionId,
        IReadOnlyList<string?>? actions, CancellationToken ct)
    {
        const string operation = "CreateGrant";
        if (ValidateGrantActions<GrantDetails>(actions, out var actionNames) is { } invalid)
        {
            return Task.FromResult(Rejected(actorUserId, operation, GrantEntity, null, invalid));
        }

        return ChangeAsync<GrantDetails>(actorUserId, operation, GrantEntity, null, RbacConflict.GrantExists, grant => grant.Id, async token =>
        {
            if (await roles.FindAsync(roleId, token) is null || await permissions.FindAsync(permissionId, token) is not { } permission)
            {
                return RbacResult<GrantDetails>.NotFound.Instance;
            }

            if (ResolveActions(permission, actionNames) is not { } actionIds)
            {
                return ActionNotInPermission<GrantDetails>();
            }

            var now = timeProvider.GetUtcNow();
            var grantId = Guid.NewGuid();
            var grant = new Grant
            {
                Id = grantId,
                RoleId = roleId,
                PermissionId = permissionId,
                AllActions = actionIds.Count == 0,
                CreatedAt = now,
                UpdatedAt = now,
                Actions = [.. actionIds.Select(id => new GrantAction { GrantId = grantId, PermissionActionId = id })]
            };
            grants.Add(grant);
            return new RbacResult<GrantDetails>.Ok(ToDetails(grant, ActionNames(permission)));
        }, ct);
    }

    public Task<RbacResult<GrantDetails>> ReplaceGrantAsync(Guid actorUserId, Guid grantId, Guid roleId, Guid permissionId,
        IReadOnlyList<string?>? actions, CancellationToken ct)
    {
        const string operation = "ReplaceGrant";
        if (ValidateGrantActions<GrantDetails>(actions, out var actionNames) is { } invalid)
        {
            return Task.FromResult(Rejected(actorUserId, operation, GrantEntity, grantId, invalid));
        }

        return ChangeAsync<GrantDetails>(actorUserId, operation, GrantEntity, grantId, RbacConflict.GrantExists, grant => grant.Id, async token =>
        {
            if (await grants.FindAsync(grantId, token) is not { } grant
                || await roles.FindAsync(roleId, token) is null
                || await permissions.FindAsync(permissionId, token) is not { } permission)
            {
                return RbacResult<GrantDetails>.NotFound.Instance;
            }

            if (ResolveActions(permission, actionNames) is not { } actionIds)
            {
                return ActionNotInPermission<GrantDetails>();
            }

            grant.RoleId = roleId;
            grant.PermissionId = permissionId;
            grant.AllActions = actionIds.Count == 0;
            grant.UpdatedAt = timeProvider.GetUtcNow();
            // a diff, not clear-and-add: a new row with the key of a removed one would clash in the change tracker
            grant.Actions.RemoveAll(action => !actionIds.Contains(action.PermissionActionId));
            var kept = grant.Actions.Select(action => action.PermissionActionId).ToHashSet();
            grant.Actions.AddRange(actionIds.Where(id => !kept.Contains(id))
                .Select(id => new GrantAction { GrantId = grantId, PermissionActionId = id }));
            return new RbacResult<GrantDetails>.Ok(ToDetails(grant, ActionNames(permission)));
        }, ct);
    }

    public Task<RbacResult<Guid>> DeleteGrantAsync(Guid actorUserId, Guid grantId, CancellationToken ct) =>
        ChangeAsync<Guid>(actorUserId, "DeleteGrant", GrantEntity, grantId, null, id => id, async token =>
        {
            if (await grants.FindAsync(grantId, token) is not { } grant)
            {
                return RbacResult<Guid>.NotFound.Instance;
            }

            // its actions go with it (cascade); the last-admin check in ChangeAsync guards the admin grant
            grants.Remove(grant);
            return new RbacResult<Guid>.Ok(grantId);
        }, ct);

    public async Task<RbacResult<UserRolesDetails>> GetUserRolesAsync(Guid actorUserId, Guid userId, CancellationToken ct)
    {
        if (await users.FindByIdAsync(userId, ct) is null)
        {
            return Rejected(actorUserId, "GetUserRoles", UserEntity, userId, RbacResult<UserRolesDetails>.NotFound.Instance);
        }

        return new RbacResult<UserRolesDetails>.Ok(ToDetails(userId, await userRoles.GetRoleIdsAsync(userId, ct)));
    }

    public Task<RbacResult<UserRolesDetails>> ReplaceUserRolesAsync(Guid actorUserId, Guid userId, IReadOnlyList<Guid> roleIds,
        CancellationToken ct)
    {
        const string operation = "ReplaceUserRoles";
        if (roleIds.Distinct().Count() != roleIds.Count)
        {
            return Task.FromResult(Rejected(actorUserId, operation, UserEntity, userId,
                new RbacResult<UserRolesDetails>.Invalid("roleIds", "Role ids must not repeat.")));
        }

        return ChangeAsync<UserRolesDetails>(actorUserId, operation, UserEntity, userId, null, details => details.UserId, async token =>
        {
            if (await users.FindByIdAsync(userId, token) is null || await roles.CountExistingAsync(roleIds, token) != roleIds.Count)
            {
                return RbacResult<UserRolesDetails>.NotFound.Instance;
            }

            await userRoles.ReplaceAsync(userId, roleIds, token);
            return new RbacResult<UserRolesDetails>.Ok(ToDetails(userId, roleIds));
        }, ct);
    }

    // the admin change flow: lock, apply, save, last-admin check, version + 1, commit; any rejection rolls back
    private async Task<RbacResult<T>> ChangeAsync<T>(
        Guid actorUserId,
        string operation,
        string entityType,
        Guid? entityId,
        RbacConflict? uniqueConflict,
        Func<T, Guid> idOf,
        Func<CancellationToken, Task<RbacResult<T>>> apply,
        CancellationToken ct)
    {
        try
        {
            await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
            await policy.LockVersionAsync(ct);

            var result = await apply(ct);
            if (result is RbacResult<T>.Ok)
            {
                try
                {
                    await unitOfWork.SaveChangesAsync(ct);
                }
                catch (UniqueConstraintViolationException) when (uniqueConflict is { } conflict)
                {
                    result = new RbacResult<T>.Conflict(conflict);
                }
            }

            if (result is RbacResult<T>.Ok
                && !await policy.AnyUserHasPermissionAsync(RbacCatalog.RbacPermission, RbacCatalog.ManageAction, ct))
            {
                result = new RbacResult<T>.Conflict(RbacConflict.LastAdmin);
            }

            if (result is not RbacResult<T>.Ok ok)
            {
                // leaving without a commit rolls the transaction back
                unitOfWork.DiscardChanges();
                return Rejected(actorUserId, operation, entityType, entityId, result);
            }

            var version = await policy.IncrementVersionAsync(timeProvider.GetUtcNow(), ct);
            await transaction.CommitAsync(ct);

            audit.AdminOperation(actorUserId, operation, entityType, idOf(ok.Value), version, "success", null);
            audit.PolicyVersionChanged(actorUserId, version);
            return ok;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            unitOfWork.DiscardChanges();
            audit.AdminOperation(actorUserId, operation, entityType, entityId, null, "failure", null);
            throw;
        }
    }

    private RbacResult<T> Rejected<T>(Guid actorUserId, string operation, string entityType, Guid? entityId, RbacResult<T> result)
    {
        var (outcome, category) = result switch
        {
            RbacResult<T>.Invalid invalid => ("invalid", invalid.Field),
            RbacResult<T>.NotFound => ("not_found", (string?)null),
            RbacResult<T>.Conflict conflict => ("conflict", ConflictCode(conflict.Reason)),
            _ => throw new InvalidOperationException("Only a rejection is audited here.")
        };
        audit.AdminOperation(actorUserId, operation, entityType, entityId, null, outcome, category);
        return result;
    }

    private static RbacResult<T>.Invalid? ValidateNameAndDescription<T>(string name, string? description)
    {
        if (!RbacNames.TryNormalize(name, out _))
        {
            return new("name", "The name must start with a letter and use at most 64 lowercase letters, digits, '.', '_' or '-'.");
        }

        return RbacNames.NormalizeDescription(description)?.Length > RbacNames.MaxDescriptionLength
            ? new("description", $"The description must be at most {RbacNames.MaxDescriptionLength} characters.")
            : null;
    }

    // 1-64 actions, each a valid name, no repeats after normalization
    private static RbacResult<T>.Invalid? ValidateActions<T>(IReadOnlyList<string?> actions, out HashSet<string> normalized)
    {
        normalized = new HashSet<string>(StringComparer.Ordinal);
        if (actions.Count is 0 or > RbacNames.MaxActions)
        {
            return new("actions", $"Give between 1 and {RbacNames.MaxActions} actions.");
        }

        foreach (var action in actions)
        {
            if (!RbacNames.TryNormalize(action, out var name))
            {
                return new("actions", "Each action must start with a letter and use at most 64 lowercase letters, digits, '.', '_' or '-'.");
            }

            if (!normalized.Add(name))
            {
                return new("actions", "Actions must not repeat.");
            }
        }

        return null;
    }

    // null or empty = all actions; otherwise valid names without repeats
    private static RbacResult<T>.Invalid? ValidateGrantActions<T>(IReadOnlyList<string?>? actions, out HashSet<string> normalized)
    {
        normalized = new HashSet<string>(StringComparer.Ordinal);
        foreach (var action in actions ?? [])
        {
            if (!RbacNames.TryNormalize(action, out var name))
            {
                return new("actions", "Each action must start with a letter and use at most 64 lowercase letters, digits, '.', '_' or '-'.");
            }

            if (!normalized.Add(name))
            {
                return new("actions", "Actions must not repeat.");
            }
        }

        return null;
    }

    // the ids of the named actions; null when one does not belong to the permission
    private static HashSet<Guid>? ResolveActions(Permission permission, HashSet<string> actionNames)
    {
        var ids = permission.Actions.Where(action => actionNames.Contains(action.Name)).Select(action => action.Id).ToHashSet();
        return ids.Count == actionNames.Count ? ids : null;
    }

    private static RbacResult<T>.Invalid ActionNotInPermission<T>() =>
        new("actions", "Each action must be one of the permission's actions.");

    private static Dictionary<Guid, string> ActionNames(Permission permission) =>
        permission.Actions.ToDictionary(action => action.Id, action => action.Name);

    private static string ConflictCode(RbacConflict conflict) => conflict switch
    {
        RbacConflict.NameTaken => "name_taken",
        RbacConflict.GrantExists => "grant_exists",
        RbacConflict.InUse => "in_use",
        RbacConflict.ActionInUse => "action_in_use",
        RbacConflict.LastAdmin => "last_admin",
        _ => throw new ArgumentOutOfRangeException(nameof(conflict))
    };

    private static RoleDetails ToDetails(Role role) =>
        new(role.Id, role.Name, role.Description, role.CreatedAt, role.UpdatedAt);

    private static GrantDetails ToDetails(Grant grant, IReadOnlyDictionary<Guid, string> actionNames) =>
        new(grant.Id, grant.RoleId, grant.PermissionId, grant.AllActions,
            [.. grant.Actions.Select(action => actionNames[action.PermissionActionId]).Order(StringComparer.Ordinal)],
            grant.CreatedAt, grant.UpdatedAt);

    private static UserRolesDetails ToDetails(Guid userId, IEnumerable<Guid> roleIds) =>
        new(userId, [.. roleIds.OrderBy(id => id.ToString(), StringComparer.Ordinal)]);

    private static PermissionDetails ToDetails(Permission permission) =>
        new(permission.Id, permission.Name, permission.Description,
            [.. permission.Actions.Select(action => action.Name).Order(StringComparer.Ordinal)],
            permission.CreatedAt, permission.UpdatedAt);
}
