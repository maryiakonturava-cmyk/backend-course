using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;


namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Registration;

public sealed class RegistrationOptions
{
    public bool ConfirmationEnabled { get; set; }

    public ChallengeMethod ConfirmationMethod { get; set; } = ChallengeMethod.Otp;

    public string MagicLinkBaseUrl { get; set; } = string.Empty;

    public string HmacKey { get; set; } = string.Empty;

    public int RegisterPermitPerMinute { get; set; } = 5;

    public int ResendPermitPerMinute { get; set; } = 5;

    public int ConfirmPermitPerMinute { get; set; } = 5;
}
