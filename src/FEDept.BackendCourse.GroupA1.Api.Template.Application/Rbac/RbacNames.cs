using System.Text.RegularExpressions;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;

public static partial class RbacNames
{
    public const int MaxDescriptionLength = 500;
    public const int MaxActions = 64;

    public static bool TryNormalize(string? value, out string normalized)
    {
        normalized = value?.Trim().ToLowerInvariant() ?? string.Empty;
        return NamePattern().IsMatch(normalized);
    }

    public static string? NormalizeDescription(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    [GeneratedRegex(@"^[a-z][a-z0-9._-]{0,63}\z")]
    private static partial Regex NamePattern();
}
