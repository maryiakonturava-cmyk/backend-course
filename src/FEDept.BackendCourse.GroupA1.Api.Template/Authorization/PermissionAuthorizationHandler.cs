using FEDept.BackendCourse.GroupA1.Api.Template.Application.Audit;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Services;
using Microsoft.AspNetCore.Authorization;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Authorization;

// scoped: IRbacAuthorizer reads the database
public sealed class PermissionAuthorizationHandler(IRbacAuthorizer authorizer, RbacAudit audit)
    : AuthorizationHandler<PermissionRequirement>
{
    public const string DeniedReason = "denied";
    public const string UnavailableReason = "unavailable";

    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        // no session: leave it to the deny-anonymous requirement, which gives the 401 challenge
        if (context.User.Identity?.IsAuthenticated != true || !Guid.TryParse(context.User.FindFirst("sub")?.Value, out var userId))
        {
            return;
        }

        var http = context.Resource as HttpContext;
        var decision = await authorizer.AuthorizeAsync(userId, requirement.Permission, requirement.Action,
            http?.RequestAborted ?? CancellationToken.None);
        if (decision == AccessDecision.Allowed)
        {
            context.Succeed(requirement);
            return;
        }

        var reason = decision == AccessDecision.Unavailable ? UnavailableReason : DeniedReason;
        audit.AccessRejected(userId, requirement.Permission, requirement.Action, http?.GetEndpoint()?.DisplayName, reason);
        context.Fail(new AuthorizationFailureReason(this, reason));
    }
}
