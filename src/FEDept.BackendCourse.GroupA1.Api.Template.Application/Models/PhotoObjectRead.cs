namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;

public abstract record PhotoObjectRead
{
    public sealed record Found(Stream Content) : PhotoObjectRead;

    public sealed record NotFound : PhotoObjectRead;

    public sealed record Unavailable : PhotoObjectRead;
}
