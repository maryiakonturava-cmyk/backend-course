using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;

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
