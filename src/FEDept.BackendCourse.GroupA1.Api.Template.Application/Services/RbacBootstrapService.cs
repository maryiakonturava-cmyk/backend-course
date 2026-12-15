using FEDept.BackendCourse.GroupA1.Api.Template.Application.Audit;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Services;

public sealed class RbacBootstrapService(
    IUnitOfWork unitOfWork,
    IRbacPolicyRepository policy,
    IUserRepository users,
    IRoleRepository roles,
    IPermissionRepository permissions,
    IGrantRepository grants,
    IUserRoleRepository userRoles,
    RbacAudit audit,
    TimeProvider timeProvider) : IRbacBootstrapService
{
    public async Task<RbacBootstrapResult> BootstrapAsync(Guid? adminUserId, CancellationToken ct)
    {
        // returning without a commit rolls back, so the skips write nothing
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        await policy.LockVersionAsync(ct);
        if (!await policy.IsConfigurationEmptyAsync(ct))
        {
            return RbacBootstrapResult.NotNeeded;
        }

        if (adminUserId is null)
        {
            audit.BootstrapSkipped("no_admin_configured");
            return RbacBootstrapResult.NoAdminConfigured;
        }

        if (await users.FindByIdAsync(adminUserId.Value, ct) is null)
        {
            audit.BootstrapSkipped("admin_not_found");
            return RbacBootstrapResult.AdminNotFound;
        }

        var now = timeProvider.GetUtcNow();
        var rbac = NewPermission(RbacCatalog.RbacPermission, [RbacCatalog.ManageAction], now);
        var usersPermission = NewPermission(RbacCatalog.UsersPermission, RbacCatalog.UsersActions, now);
        var adminRole = NewRole(RbacCatalog.AdminRole, now);
        var userRole = NewRole(RbacCatalog.UserRole, now);
        permissions.Add(rbac);
        permissions.Add(usersPermission);
        roles.Add(adminRole);
        roles.Add(userRole);
        grants.Add(NewGrant(adminRole, rbac, [RbacCatalog.ManageAction], now));
        grants.Add(NewGrant(adminRole, usersPermission, [], now));
        grants.Add(NewGrant(userRole, usersPermission, RbacCatalog.UserRoleActions, now));
        userRoles.Add(new UserRole { UserId = adminUserId.Value, RoleId = adminRole.Id });
        // saved first, so the admin already has a role and does not also get `user` below
        await unitOfWork.SaveChangesAsync(ct);
        await userRoles.AssignToActiveUsersWithoutRolesAsync(userRole.Id, ct);
        var version = await policy.IncrementVersionAsync(now, ct);
        await transaction.CommitAsync(ct);

        audit.PolicyVersionChanged(null, version);
        return RbacBootstrapResult.Completed;
    }

    private static Permission NewPermission(string name, IEnumerable<string> actions, DateTimeOffset now)
    {
        var id = Guid.NewGuid();
        return new Permission
        {
            Id = id,
            Name = name,
            CreatedAt = now,
            UpdatedAt = now,
            Actions = [.. actions.Select(action => new PermissionAction { Id = Guid.NewGuid(), PermissionId = id, Name = action })]
        };
    }

    private static Role NewRole(string name, DateTimeOffset now) =>
        new() { Id = Guid.NewGuid(), Name = name, CreatedAt = now, UpdatedAt = now };

    // an empty action list means all actions of the permission
    private static Grant NewGrant(Role role, Permission permission, IReadOnlyCollection<string> actions, DateTimeOffset now)
    {
        var id = Guid.NewGuid();
        return new Grant
        {
            Id = id,
            RoleId = role.Id,
            PermissionId = permission.Id,
            AllActions = actions.Count == 0,
            CreatedAt = now,
            UpdatedAt = now,
            Actions = [.. actions.Select(action => new GrantAction
            {
                GrantId = id,
                PermissionActionId = permission.Actions.Single(item => item.Name == action).Id
            })]
        };
    }
}
