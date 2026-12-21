namespace FEDept.BackendCourse.GroupA1.Api.Template.Users;

public sealed class PublicApiOptions
{
    // a flat env var, not a section, so it is copied by hand
    public const string Key = "PUBLIC_API_BASE_URL";

    public string BaseUrl { get; set; } = string.Empty;

    public static string Normalize(string? value) => (value ?? string.Empty).TrimEnd('/');

    // https everywhere: photo URLs are handed to browsers that send the session cookie
    public static bool IsValid(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.Query.Length == 0
        && uri.Fragment.Length == 0
        && !value.Contains('?')
        && !value.Contains('#');
}
