using FEDept.BackendCourse.GroupA1.Api.Template.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Authorization;

// writes the standard error bodies for 403 and 503; every other result keeps the default behavior
public sealed class RbacAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _default = new();

    public async Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult)
    {
        if (!authorizeResult.Forbidden)
        {
            await _default.HandleAsync(next, context, policy, authorizeResult);
            return;
        }

        var unavailable = authorizeResult.AuthorizationFailure?.FailureReasons
            .Any(reason => reason.Message == PermissionAuthorizationHandler.UnavailableReason) == true;
        context.Response.StatusCode = unavailable ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status403Forbidden;
        await context.Response.WriteAsJsonAsync(unavailable ? ErrorResponses.AuthorizationUnavailable : ErrorResponses.PermissionDenied,
            context.RequestAborted);
    }
}
