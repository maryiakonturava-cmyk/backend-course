using FEDept.BackendCourse.GroupA1.Api.Template.Application.Audit;
using Microsoft.AspNetCore.Authorization;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Authorization;

// never calls Fail: an unmet requirement already gives 401 to a guest and 403 to a signed-in user
public sealed class ReceiptAuthorizationHandler(RbacAudit audit) : IAuthorizationHandler
{
    public Task HandleAsync(AuthorizationHandlerContext context)
    {
        if (context.Resource is not HttpContext http
            || context.Requirements.OfType<ReceiptRequirement>().FirstOrDefault() is not { } receipt)
        {
            return Task.CompletedTask;
        }

        if (RouteAccess.HasReceipt(http))
        {
            // the receipt replaces the session and the permission; the handler checks the receipt itself.
            // copied, because Succeed changes the collection
            foreach (var requirement in context.PendingRequirements.ToArray())
            {
                context.Succeed(requirement);
            }
        }
        else if (context.Requirements.OfType<PermissionRequirement>().Any())
        {
            // no receipt: the permission decides
            context.Succeed(receipt);
        }
        else if (Guid.TryParse(context.User.FindFirst("sub")?.Value, out var userId))
        {
            audit.AccessRejected(userId, null, null, http.GetEndpoint()?.DisplayName, null, "denied", "permission_denied");
        }

        return Task.CompletedTask;
    }
}
