namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Users;

public static class UserIds
{
    // exact text match with the caller's lowercase id: any other spelling of the same id counts as foreign
    public static bool IsSelf(string targetUserId, Guid actorUserId) =>
        string.Equals(targetUserId, actorUserId.ToString("D"), StringComparison.Ordinal);
}
