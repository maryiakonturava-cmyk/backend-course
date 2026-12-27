namespace FEDept.BackendCourse.GroupA1.Api.Template.Contracts;

// Успешный ответ 202 на вход с подтверждением — ConfirmationRequiredResponse, общий с регистрацией. Раньше здесь был
// LoginChallengeResponse с теми же пятью полями: поле, добавленное в один из двух классов, легко забыть во втором.

// 503 after the attempt was committed but SMTP refused the email; never carries the secret
public sealed record LoginChallengeFailedResponse(
    bool ConfirmationRequired,
    string Method,
    Guid AttemptId,
    int RetryAfterSeconds);

public sealed record LoginResendResponse(
    string Method,
    Guid AttemptId,
    int ExpiresInSeconds,
    int ResendAfterSeconds);
