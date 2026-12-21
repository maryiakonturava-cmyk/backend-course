using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Services;

public interface IUserProfileService
{
    // users@read is already checked by the route; this checks users@read_any for a foreign id, then looks up
    Task<ProfileReadResult> GetProfileAsync(Guid actorUserId, string targetUserId, CancellationToken ct);
}
