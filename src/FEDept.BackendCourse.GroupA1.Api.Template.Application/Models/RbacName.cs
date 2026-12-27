using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;

// value object for role, permission and action names: trimmed, lowercase, a letter then up to 63 of [a-z0-9._-]
public sealed partial record RbacName
{
    private RbacName(string value) => Value = value;

    public string Value { get; }

    public static bool TryCreate(string? raw, [NotNullWhen(true)] out RbacName? name)
    {
        var normalized = raw?.Trim().ToLowerInvariant() ?? string.Empty;
        name = NamePattern().IsMatch(normalized) ? new RbacName(normalized) : null;
        return name is not null;
    }

    public static RbacName Create(string raw) =>
        TryCreate(raw, out var name) ? name : throw new ArgumentException("Not a valid RBAC name.", nameof(raw));

    public override string ToString() => Value;

    [GeneratedRegex(@"^[a-z][a-z0-9._-]{0,63}\z")]
    private static partial Regex NamePattern();
}
