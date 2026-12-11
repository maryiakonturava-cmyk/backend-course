using FEDept.BackendCourse.GroupA1.Api.Template.Application.Security;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Users;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Registration;

public abstract record RegisterResult
{
    public sealed record Active(Guid Id, string Email) : RegisterResult;

    public sealed record ConfirmationRequired(Guid AttemptId, ChallengeMethod Method) : RegisterResult;

    public sealed record Conflict : RegisterResult
    {
        public static Conflict Instance { get; } = new();
    }
}

public abstract record ResendResult
{
    public sealed record Sent(Guid AttemptId, ChallengeMethod Method) : ResendResult;

    public sealed record TooSoon : ResendResult
    {
        public static TooSoon Instance { get; } = new();
    }

    public sealed record NotFound : ResendResult
    {
        public static NotFound Instance { get; } = new();
    }
}

public sealed class EmailDeliveryException(Exception innerException) : Exception("Email delivery failed.", innerException);

public abstract record ConfirmResult
{
    public sealed record Success(User User) : ConfirmResult;

    public sealed record Invalid : ConfirmResult
    {
        public static Invalid Instance { get; } = new();
    }

    public sealed record Exhausted : ConfirmResult
    {
        public static Exhausted Instance { get; } = new();
    }
}
