using FEDept.BackendCourse.GroupA1.Api.Template.Application.Authentication;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;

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
