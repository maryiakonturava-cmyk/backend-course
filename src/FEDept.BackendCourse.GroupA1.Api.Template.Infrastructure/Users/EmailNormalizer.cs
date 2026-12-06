namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Users;

public static class EmailNormalizer
{
    public static string Normalize(string email) => email.Trim().ToLowerInvariant();
}
