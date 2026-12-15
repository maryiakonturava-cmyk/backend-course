using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Services;

public sealed class RbacAuthorizer(IRbacPolicyRepository policy, IUserRoleRepository userRoles, RbacPolicyCache cache)
    : IRbacAuthorizer
{
    public async Task<AccessDecision> AuthorizeAsync(Guid userId, string permission, string action, CancellationToken ct)
    {
        try
        {
            var snapshot = await GetSnapshotAsync(ct);
            if (snapshot is null)
            {
                return AccessDecision.Unavailable;
            }

            // read live on every check, so role changes apply at once (DP-1)
            var roleIds = await userRoles.GetRoleIdsAsync(userId, ct);
            return snapshot.Allows(roleIds, permission, action) ? AccessDecision.Allowed : AccessDecision.Denied;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // fail closed: a policy that cannot be read never allows
            return AccessDecision.Unavailable;
        }
    }

    public async Task<bool> IsPolicyAvailableAsync(CancellationToken ct)
    {
        try
        {
            return await GetSnapshotAsync(ct) is not null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return false;
        }
    }

    private async Task<RbacPolicySnapshot?> GetSnapshotAsync(CancellationToken ct)
    {
        var version = await policy.GetVersionAsync(ct);
        return await cache.GetAsync(version, policy.LoadSnapshotAsync, ct);
    }
}
