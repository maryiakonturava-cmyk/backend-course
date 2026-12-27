using System.Diagnostics.CodeAnalysis;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;

// value object: always trimmed and lowercase; the full format is checked at the request boundary ([EmailAddress])
public sealed record EmailAddress
{
    private EmailAddress(string value) => Value = value;

    public string Value { get; }

    public static bool TryCreate(string? raw, [NotNullWhen(true)] out EmailAddress? email)
    {
        var normalized = raw?.Trim().ToLowerInvariant();
        email = normalized is not null && normalized.Contains('@') ? new EmailAddress(normalized) : null;
        return email is not null;
    }

    public static EmailAddress Create(string raw) =>
        TryCreate(raw, out var email) ? email : throw new ArgumentException("Not an email address.", nameof(raw));

    public override string ToString() => Value;
}
