using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using FEDept.BackendCourse.GroupA1.Api.Template.Contracts;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Users;

public static class UserProfileMapper
{
    // publicApiBaseUrl comes from PublicApiOptions, already without a trailing slash
    public static UserProfileResponse ToResponse(UserProfileRow row, string publicApiBaseUrl) => new(
        row.Id.ToString("D"),
        row.Email,
        row.DisplayName,
        HasPhoto(row) ? $"{publicApiBaseUrl}/users/{row.Id:D}/photo" : null,
        row.Status.ToString().ToLowerInvariant(),
        row.CreatedAt.ToUniversalTime(),
        row.UpdatedAt.ToUniversalTime());

    private static bool HasPhoto(UserProfileRow row) =>
        row.PhotoKey is not null && row.Status is not (UserStatus.Deleting or UserStatus.Deleted);
}
