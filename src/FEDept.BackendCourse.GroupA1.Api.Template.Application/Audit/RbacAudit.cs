using Microsoft.Extensions.Logging;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Audit;

// never pass descriptions, request bodies or tokens here; RequestId comes from the logging scope
public sealed class RbacAudit(ILogger<RbacAudit> logger)
{
    public void AdminOperation(Guid actorUserId, string operation, string? entityType, Guid? entityId, long? policyVersion,
        string result, string? category) =>
        logger.LogInformation(
            "RBAC audit EventName={EventName} ActorUserId={ActorUserId} Operation={Operation} EntityType={EntityType} EntityId={EntityId} PolicyVersion={PolicyVersion} Result={Result} Category={Category}",
            "AdminOperation", actorUserId, operation, entityType, entityId, policyVersion, result, category);

    public void AccessRejected(Guid actorUserId, string permission, string action, string? operation, string result) =>
        logger.LogInformation(
            "RBAC audit EventName={EventName} ActorUserId={ActorUserId} Permission={Permission} Action={Action} Operation={Operation} Result={Result}",
            "AccessRejected", actorUserId, permission, action, operation, result);

    public void PolicyVersionChanged(Guid? actorUserId, long version) =>
        logger.LogInformation("RBAC audit EventName={EventName} ActorUserId={ActorUserId} Version={Version}",
            "PolicyVersionChanged", actorUserId, version);

    public void SnapshotReloaded(long version) =>
        logger.LogInformation("RBAC audit EventName={EventName} Version={Version}", "SnapshotReloaded", version);

    public void SnapshotReloadFailed(string errorType) =>
        logger.LogError("RBAC audit EventName={EventName} ErrorType={ErrorType}", "SnapshotReloadFailed", errorType);

    public void BootstrapSkipped(string reason, string? errorType = null) =>
        logger.LogWarning("RBAC audit EventName={EventName} Reason={Reason} ErrorType={ErrorType}", "BootstrapSkipped", reason, errorType);
}
