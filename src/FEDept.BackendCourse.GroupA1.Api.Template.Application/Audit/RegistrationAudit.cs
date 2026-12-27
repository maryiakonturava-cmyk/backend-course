using Microsoft.Extensions.Logging;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Audit;

// Email в аудит-логи регистрации не попадает: вместо него пишется EmailRef — HMAC-отпечаток нормализованного адреса
// (AuthAudit.EmailRef, ключ Login:AuditHmacKey). Раньше здесь был открытый email: персональные данные оседали в логах,
// к которым доступ обычно шире, чем к базе, и это обесценивало защиту входа, который уже логирует только EmailRef.
// Отпечаток тот же, что у входа, поэтому события регистрации и входа одного адреса по-прежнему можно связать.
internal static class RegistrationAudit
{
    public static void RegistrationAttempt(ILogger logger, string emailRef, string outcome) =>
        logger.LogInformation("Registration audit EventName={EventName} EmailRef={EmailRef} Outcome={Outcome}",
            nameof(RegistrationAttempt), emailRef, outcome);

    public static void RegistrationCodeSent(ILogger logger, string emailRef, string method, string outcome) =>
        logger.LogInformation("Registration audit EventName={EventName} EmailRef={EmailRef} Method={Method} Outcome={Outcome}",
            nameof(RegistrationCodeSent), emailRef, method, outcome);

    // emailRef равен null, когда попытка подтверждения не нашлась и адрес неизвестен.
    public static void RegistrationConfirm(ILogger logger, string? emailRef, string outcome) =>
        logger.LogInformation("Registration audit EventName={EventName} EmailRef={EmailRef} Outcome={Outcome}",
            nameof(RegistrationConfirm), emailRef, outcome);
}
