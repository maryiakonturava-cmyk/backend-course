using FEDept.BackendCourse.GroupA1.Api.Template.Application.Security;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Authentication;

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

public abstract record LoginConfirmResult
{
    public sealed record SignedIn(TokenPair Tokens) : LoginConfirmResult;

    public sealed record Invalid : LoginConfirmResult
    {
        public static Invalid Instance { get; } = new();
    }

    public sealed record Exhausted : LoginConfirmResult
    {
        public static Exhausted Instance { get; } = new();
    }

    public sealed record InvalidCredentials : LoginConfirmResult
    {
        public static InvalidCredentials Instance { get; } = new();
    }
}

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
