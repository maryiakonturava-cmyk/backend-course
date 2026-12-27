using Microsoft.Extensions.Logging;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Audit;

internal static class RegistrationAudit
{
    public static void RegistrationAttempt(ILogger logger, string emailRef, string outcome) =>
        logger.LogInformation("Registration audit EventName={EventName} EmailRef={EmailRef} Outcome={Outcome}",
            nameof(RegistrationAttempt), emailRef, outcome);

    public static void RegistrationCodeSent(ILogger logger, string emailRef, string method, string outcome) =>
        logger.LogInformation("Registration audit EventName={EventName} EmailRef={EmailRef} Method={Method} Outcome={Outcome}",
            nameof(RegistrationCodeSent), emailRef, method, outcome);

    public static void RegistrationConfirm(ILogger logger, string? emailRef, string outcome) =>
        logger.LogInformation("Registration audit EventName={EventName} EmailRef={EmailRef} Outcome={Outcome}",
            nameof(RegistrationConfirm), emailRef, outcome);
}
