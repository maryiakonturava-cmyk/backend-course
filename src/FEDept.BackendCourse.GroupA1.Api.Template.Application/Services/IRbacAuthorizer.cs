using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Services;

public interface IRbacAuthorizer
{
    // Unavailable when the version, the snapshot or the user's roles cannot be read
    Task<AccessDecision> AuthorizeAsync(Guid userId, string permission, string action, CancellationToken ct);

    // brings the snapshot up to date; false when it cannot be loaded
    Task<bool> IsPolicyAvailableAsync(CancellationToken ct);
}
