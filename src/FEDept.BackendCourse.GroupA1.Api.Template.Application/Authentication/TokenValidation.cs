namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Authentication;

public abstract record TokenValidation
{
    public sealed record Ok(Guid UserId) : TokenValidation;

    public sealed record Fail(string Category) : TokenValidation;
}
