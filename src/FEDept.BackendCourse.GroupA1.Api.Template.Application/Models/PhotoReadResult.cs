namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;

public abstract record PhotoReadResult(bool IsSelf)
{
    // an open stream; whoever writes the response disposes it
    public sealed record Found(bool IsSelf, Stream Content) : PhotoReadResult(IsSelf);

    public sealed record Denied(bool IsSelf) : PhotoReadResult(IsSelf);

    // no user, no photo, or a user being deleted
    public sealed record NotFound(bool IsSelf) : PhotoReadResult(IsSelf);

    public sealed record RbacUnavailable(bool IsSelf) : PhotoReadResult(IsSelf);

    public sealed record StorageUnavailable(bool IsSelf) : PhotoReadResult(IsSelf);

    // the database names a key whose object is gone
    public sealed record ObjectMissing(bool IsSelf) : PhotoReadResult(IsSelf);
}
