namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Security;

public interface IChallengeSecrets
{
    string Generate(ChallengeMethod method);
    string Hash(string secret, string key);
    bool Matches(string secret, string hash, string key);
}
