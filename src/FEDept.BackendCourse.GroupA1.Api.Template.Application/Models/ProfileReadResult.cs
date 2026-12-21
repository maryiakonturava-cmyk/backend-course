namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;

public abstract record ProfileReadResult(bool IsSelf)
{
    public sealed record Found(bool IsSelf, UserProfileRow Row) : ProfileReadResult(IsSelf);

    // a foreign id without users@read_any
    public sealed record Denied(bool IsSelf) : ProfileReadResult(IsSelf);

    public sealed record NotFound(bool IsSelf) : ProfileReadResult(IsSelf);

    // users@read_any could not be checked
    public sealed record Unavailable(bool IsSelf) : ProfileReadResult(IsSelf);
}
