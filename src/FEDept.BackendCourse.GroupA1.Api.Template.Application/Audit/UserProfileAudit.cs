using Microsoft.Extensions.Logging;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Audit;

// never pass the email, display name, photo URL, photo key or any token here; RequestId comes from the logging scope
public sealed class UserProfileAudit(ILogger<UserProfileAudit> logger)
{
    public void ProfileRead(string operation, bool? isSelf, Guid? actorUserId, string? targetUserId, string result,
        string? category, double durationMs) =>
        logger.Log(
            result == "inconsistent" ? LogLevel.Error : LogLevel.Information,
            "UserProfile audit EventName={EventName} Operation={Operation} Scope={Scope} ActorUserId={ActorUserId} TargetUserId={TargetUserId} Result={Result} Category={Category} DurationMs={DurationMs}",
            "ProfileRead", operation, isSelf switch { true => "self", false => "foreign", null => null }, actorUserId,
            targetUserId, result, category, Math.Round(durationMs, 1));
}
