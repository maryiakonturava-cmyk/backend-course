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

    public void AccessRejected(Guid actorUserId, string? permission, string? action, string? operation, long? policyVersion,
        string result, string category) =>
        logger.LogInformation(
            "RBAC audit EventName={EventName} ActorUserId={ActorUserId} Permission={Permission} Action={Action} Operation={Operation} PolicyVersion={PolicyVersion} Result={Result} Category={Category}",
            "AccessRejected", actorUserId, permission, action, operation, policyVersion, result, category);

    public void AccessAllowed(Guid actorUserId, string permission, string action, string? operation, long policyVersion) =>
        logger.LogInformation(
            "RBAC audit EventName={EventName} ActorUserId={ActorUserId} Permission={Permission} Action={Action} Operation={Operation} PolicyVersion={PolicyVersion} Result={Result}",
            "AccessAllowed", actorUserId, permission, action, operation, policyVersion, "allowed");

    public void OwnershipDenied(Guid actorUserId, string? operation, Guid resourceId) =>
        logger.LogInformation(
            "RBAC audit EventName={EventName} ActorUserId={ActorUserId} Operation={Operation} ResourceId={ResourceId} Category={Category}",
            "OwnershipDenied", actorUserId, operation, resourceId, "ownership_denied");

    public void RouteDeclarationInvalid(string? operation, string reason) =>
        logger.LogError("RBAC audit EventName={EventName} Operation={Operation} Reason={Reason}",
            "RouteDeclarationInvalid", operation, reason);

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
