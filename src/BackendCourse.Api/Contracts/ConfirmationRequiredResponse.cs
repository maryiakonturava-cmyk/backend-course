namespace FEDept.BackendCourse.GroupA1.Api.Template.Api.Contracts;

public sealed record ConfirmationRequiredResponse(
    bool ConfirmationRequired,
    string Method,
    Guid AttemptId,
    int ExpiresInSeconds,
    int ResendAfterSeconds);
