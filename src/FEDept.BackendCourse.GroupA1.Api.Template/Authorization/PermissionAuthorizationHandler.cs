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
        var operation = http?.GetEndpoint()?.DisplayName;
        switch (decision)
        {
            case AccessDecision.Allowed allowed:
                // reads would flood the log, so only critical operations are recorded
                if (http is not null && RouteAccess.IsStateChanging(http.Request))
                {
                    audit.AccessAllowed(userId, requirement.Permission, requirement.Action, operation, allowed.PolicyVersion);
                }

                context.Succeed(requirement);
                break;
            case AccessDecision.Denied denied:
                audit.AccessRejected(userId, requirement.Permission, requirement.Action, operation, denied.PolicyVersion,
                    DeniedReason, "permission_denied");
                context.Fail(new AuthorizationFailureReason(this, DeniedReason));
                break;
            case AccessDecision.Unavailable unavailable:
                audit.AccessRejected(userId, requirement.Permission, requirement.Action, operation, unavailable.PolicyVersion,
                    UnavailableReason, unavailable.Dependency);
                context.Fail(new AuthorizationFailureReason(this, UnavailableReason));
                break;
        }
    }
}
