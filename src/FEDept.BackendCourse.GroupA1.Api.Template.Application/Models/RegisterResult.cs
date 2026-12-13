using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;

public abstract record RegisterResult
{
    public sealed record Active(Guid Id, string Email) : RegisterResult;

    public sealed record ConfirmationRequired(Guid AttemptId, ChallengeMethod Method) : RegisterResult;

    public sealed record Conflict : RegisterResult
    {
        public static Conflict Instance { get; } = new();
    }
}
