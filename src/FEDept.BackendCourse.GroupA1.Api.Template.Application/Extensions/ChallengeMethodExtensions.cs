using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Extensions;

public static class ChallengeMethodExtensions
{
    public static string ToContractName(this ChallengeMethod method) => method switch
    {
        ChallengeMethod.Otp => "otp",
        ChallengeMethod.MagicLink => "magic_link",
        _ => throw new ArgumentOutOfRangeException(nameof(method), method, null)
    };
}
