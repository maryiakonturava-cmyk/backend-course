namespace FEDept.BackendCourse.GroupA1.Api.Template.Contracts;

// Ответ 202 «нужно подтверждение по email» — общий для регистрации (register, register/resend) и входа (login).
public sealed record ConfirmationRequiredResponse(
    bool ConfirmationRequired,
    string Method,
    Guid AttemptId,
    int ExpiresInSeconds,
    int ResendAfterSeconds);
