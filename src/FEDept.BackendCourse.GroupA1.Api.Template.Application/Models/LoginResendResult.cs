using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;

public abstract record LoginResendResult
{
    public sealed record Sent(Guid AttemptId, ChallengeMethod Method) : LoginResendResult;

    public sealed record NotSent(Guid AttemptId, ChallengeMethod Method) : LoginResendResult;

    public sealed record TooSoon(int RetryAfterSeconds) : LoginResendResult;

    public sealed record Invalid : LoginResendResult
    {
        public static Invalid Instance { get; } = new();
    }

    public sealed record Exhausted : LoginResendResult
    {
        public static Exhausted Instance { get; } = new();
    }

    public sealed record InvalidCredentials : LoginResendResult
    {
        public static InvalidCredentials Instance { get; } = new();
    }
}
