namespace FEDept.BackendCourse.GroupA1.Api.Template.Contracts;

public sealed record ErrorResponse(string Code, string Message);

public sealed record RetryAfterResponse(string Code, string Message, int RetryAfterSeconds);

public static class ErrorResponses
{
    public static readonly ErrorResponse InvalidCredentials = new("invalid_credentials", "Email or password is incorrect.");
    public static readonly ErrorResponse InvalidSession = new("invalid_session", "The session is missing or no longer valid.");
    public static readonly ErrorResponse InvalidChallenge = new("invalid_challenge", "The code or link is invalid or expired.");
    public static readonly ErrorResponse AttemptsExhausted = new("too_many_requests", "Too many incorrect codes. Sign in again.");
    public static readonly ErrorResponse CsrfRejected = new("csrf_rejected", "The request origin is not allowed.");
    public static readonly ErrorResponse HttpsRequired = new("https_required", "Use HTTPS.");
    public static readonly ErrorResponse PermissionDenied = new("permission_denied", "You do not have permission to perform this operation.");
    public static readonly ErrorResponse OwnershipDenied = new("ownership_denied", "You do not have access to this resource.");
    public static readonly ErrorResponse AuthorizationUnavailable = new("authorization_unavailable", "Access cannot be checked right now. Try again later.");
    public static readonly ErrorResponse NotFound = new("not_found", "The requested item was not found.");
    public static readonly ErrorResponse NameTaken = new("name_taken", "The name is already taken.");
    public static readonly ErrorResponse GrantExists = new("grant_exists", "The role already has a grant for this permission.");
    public static readonly ErrorResponse InUse = new("in_use", "The item is in use and cannot be deleted.");
    public static readonly ErrorResponse ActionInUse = new("action_in_use", "An action being removed belongs to a role grant.");
    public static readonly ErrorResponse LastAdmin = new("last_admin", "The change would leave no user who can manage access control.");
    public static readonly ErrorResponse UserNotActive = new("user_not_active", "Roles can be changed only for an active user.");
    public static readonly ErrorResponse ServiceUnavailable = new("service_unavailable", "The service is temporarily unavailable. Try again later.");

    public static RetryAfterResponse TooManyRequests(int retryAfterSeconds) =>
        new("too_many_requests", "Too many requests. Try again later.", retryAfterSeconds);
}
