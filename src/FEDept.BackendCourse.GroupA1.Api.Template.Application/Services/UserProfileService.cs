using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Users;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Services;

public sealed class UserProfileService(IUserRepository users, IRbacAuthorizer authorizer) : IUserProfileService
{
    public async Task<ProfileReadResult> GetProfileAsync(Guid actorUserId, string targetUserId, CancellationToken ct)
    {
        var isSelf = UserIds.IsSelf(targetUserId, actorUserId);
        // rights first: a caller without read_any learns nothing about whether the id exists
        if (!isSelf)
        {
            switch (await authorizer.AuthorizeAsync(actorUserId, RbacCatalog.UsersPermission, RbacCatalog.ReadAnyAction, ct))
            {
                case AccessDecision.Denied:
                    return new ProfileReadResult.Denied(isSelf);
                case AccessDecision.Unavailable:
                    return new ProfileReadResult.Unavailable(isSelf);
            }
        }

        if (!Guid.TryParseExact(targetUserId, "D", out var id))
        {
            return new ProfileReadResult.NotFound(isSelf);
        }

        var row = await users.FindProfileAsync(id, ct);
        return row is null ? new ProfileReadResult.NotFound(isSelf) : new ProfileReadResult.Found(isSelf, row);
    }
}
