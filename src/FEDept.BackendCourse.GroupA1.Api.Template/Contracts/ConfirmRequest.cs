using System.ComponentModel.DataAnnotations;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Contracts;

public sealed record ConfirmRequest(Guid? AttemptId, string? Code, string? Token = null) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        // a malformed code is a format error, not a wrong guess, so it must not use up an attempt
        var isOtp = AttemptId is not null && Code is { Length: 6 } && Code.All(char.IsAsciiDigit) && Token is null;
        // 32 random bytes in base64url are always 43 chars
        var isLink = AttemptId is null && Code is null && Token is { Length: 43 };
        if (!isOtp && !isLink)
        {
            yield return new ValidationResult(
                "Provide either attemptId and a 6-digit code, or token.",
                [nameof(AttemptId), nameof(Code), nameof(Token)]);
        }
    }
}
