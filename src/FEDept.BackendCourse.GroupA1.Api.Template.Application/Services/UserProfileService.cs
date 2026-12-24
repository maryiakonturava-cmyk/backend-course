using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Storage;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Users;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Services;

public sealed class UserProfileService(IUserRepository users, IRbacAuthorizer authorizer, IPhotoStorage photos)
    : IUserProfileService
{
    public async Task<ProfileReadResult> GetProfileAsync(Guid actorUserId, string targetUserId, CancellationToken ct)
    {
        var isSelf = UserIds.IsSelf(targetUserId, actorUserId);
        switch (await CheckForeignAsync(isSelf, actorUserId, ct))
        {
            case AccessDecision.Denied:
                return new ProfileReadResult.Denied(isSelf);
            case AccessDecision.Unavailable:
                return new ProfileReadResult.Unavailable(isSelf);
        }

        var row = Guid.TryParseExact(targetUserId, "D", out var id) ? await users.FindProfileAsync(id, ct) : null;
        return row is null ? new ProfileReadResult.NotFound(isSelf) : new ProfileReadResult.Found(isSelf, row);
    }

    public async Task<PhotoReadResult> GetPhotoAsync(Guid actorUserId, string targetUserId, CancellationToken ct)
    {
        var isSelf = UserIds.IsSelf(targetUserId, actorUserId);
        switch (await CheckForeignAsync(isSelf, actorUserId, ct))
        {
            case AccessDecision.Denied:
                return new PhotoReadResult.Denied(isSelf);
            case AccessDecision.Unavailable:
                return new PhotoReadResult.RbacUnavailable(isSelf);
        }

        var row = Guid.TryParseExact(targetUserId, "D", out var id) ? await users.FindPhotoAsync(id, ct) : null;
        if (row?.PhotoKey is null || row.Status is UserStatus.Deleting or UserStatus.Deleted)
        {
            return new PhotoReadResult.NotFound(isSelf);
        }

        return await photos.ReadAsync(row.PhotoKey, ct) switch
        {
            PhotoObjectRead.Found found => new PhotoReadResult.Found(isSelf, found.Content),
            PhotoObjectRead.NotFound => new PhotoReadResult.ObjectMissing(isSelf),
            _ => new PhotoReadResult.StorageUnavailable(isSelf)
        };
    }

    // rights before any lookup: a caller without read_any learns nothing about whether the id exists
    private async Task<AccessDecision?> CheckForeignAsync(bool isSelf, Guid actorUserId, CancellationToken ct) =>
        isSelf ? null : await authorizer.AuthorizeAsync(actorUserId, RbacCatalog.UsersPermission, RbacCatalog.ReadAnyAction, ct);
}
