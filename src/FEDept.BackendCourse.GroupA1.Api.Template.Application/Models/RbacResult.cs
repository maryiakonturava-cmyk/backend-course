namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;

public abstract record RbacResult<T>
{
    public sealed record Ok(T Value) : RbacResult<T>;

    // -> 400 with the field as the error key
    public sealed record Invalid(string Field, string Message) : RbacResult<T>;

    // -> 404
    public sealed record NotFound : RbacResult<T>
    {
        public static NotFound Instance { get; } = new();
    }

    // -> 409
    public sealed record Conflict(RbacConflict Reason) : RbacResult<T>;
}

public enum RbacConflict { NameTaken, GrantExists, InUse, ActionInUse, LastAdmin, UserNotActive }
