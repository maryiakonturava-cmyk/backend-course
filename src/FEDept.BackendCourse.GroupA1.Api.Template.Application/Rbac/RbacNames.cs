namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;

public static class RbacNames
{
    public const int MaxDescriptionLength = 500;
    public const int MaxActions = 64;

    public static string? NormalizeDescription(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }
}
