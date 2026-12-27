using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Security;

public static class ChallengeSecretGenerator
{
    public static string Generate(ChallengeMethod method) =>
        method == ChallengeMethod.MagicLink ? MagicLinkTokenGenerator.Generate() : OtpGenerator.Generate();
}
