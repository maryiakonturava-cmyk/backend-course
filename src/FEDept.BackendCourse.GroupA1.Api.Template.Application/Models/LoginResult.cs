using FEDept.BackendCourse.GroupA1.Api.Template.Application.Authentication;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;

public abstract record LoginResult
{
    public sealed record SignedIn(TokenPair Tokens) : LoginResult;

    public sealed record ChallengeSent(Guid AttemptId, ChallengeMethod Method) : LoginResult;

    public sealed record ChallengeNotSent(Guid AttemptId, ChallengeMethod Method, int RetryAfterSeconds) : LoginResult;

    public sealed record InvalidCredentials : LoginResult
    {
        public static InvalidCredentials Instance { get; } = new();
    }

    public sealed record TooManyRequests(int RetryAfterSeconds) : LoginResult;
}
