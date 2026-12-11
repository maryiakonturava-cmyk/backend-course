namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Authentication;

public enum TokenUse
{
    Access,
    Refresh
}

public sealed record TokenPair(string AccessToken, string RefreshToken);

public static class TokenLifetimes
{
    public static readonly TimeSpan Access = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan Refresh = TimeSpan.FromDays(30);
}

public abstract record TokenValidation
{
    public sealed record Ok(Guid UserId) : TokenValidation;

    public sealed record Fail(string Category) : TokenValidation;
}

public sealed class TokenSigningException(Exception innerException) : Exception("Token signing failed.", innerException);
