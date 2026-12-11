namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Users;

public static class EmailNormalizer
{
    public static string Normalize(string email) => email.Trim().ToLowerInvariant();
}
