using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Services;

public sealed class RbacAuthorizer(IRbacPolicyRepository policy, IUserRoleRepository userRoles, RbacPolicyCache cache)
    : IRbacAuthorizer
{
    public async Task<AccessDecision> AuthorizeAsync(Guid userId, string permission, string action, CancellationToken ct)
    {
        // fail closed: a policy that cannot be read never allows
        long version;
        try
        {
            version = await policy.GetVersionAsync(ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return new AccessDecision.Unavailable("rbac_version", null);
        }

        try
        {
            var snapshot = await cache.GetAsync(version, policy.LoadSnapshotAsync, ct);
            if (snapshot is null)
            {
                return new AccessDecision.Unavailable("rbac_snapshot", version);
            }

            // read live on every check, so role changes apply at once (DP-1)
            var roleIds = await userRoles.GetRoleIdsAsync(userId, ct);
            return snapshot.Allows(roleIds, permission, action)
                ? new AccessDecision.Allowed(snapshot.Version)
                : new AccessDecision.Denied(snapshot.Version);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return new AccessDecision.Unavailable("rbac_snapshot", version);
        }
    }

    public async Task<bool> IsPolicyAvailableAsync(CancellationToken ct)
    {
        try
        {
            var version = await policy.GetVersionAsync(ct);
            return await cache.GetAsync(version, policy.LoadSnapshotAsync, ct) is not null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return false;
        }
    }
}
