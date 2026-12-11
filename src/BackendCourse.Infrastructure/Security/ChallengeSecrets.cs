using FEDept.BackendCourse.GroupA1.Api.Template.Application.Security;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Security;

public sealed class ChallengeSecrets : IChallengeSecrets
{
    public string Generate(ChallengeMethod method) =>
        method == ChallengeMethod.MagicLink ? MagicLinkTokenGenerator.Generate() : OtpGenerator.Generate();

    public string Hash(string secret, string key) => new SecretHasher(key).Hash(secret);

    public bool Matches(string secret, string hash, string key) => new SecretHasher(key).Matches(secret, hash);
}
