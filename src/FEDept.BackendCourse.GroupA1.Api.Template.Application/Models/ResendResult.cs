using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;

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
