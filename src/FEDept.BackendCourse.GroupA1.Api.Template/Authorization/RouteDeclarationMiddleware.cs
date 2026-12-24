using FEDept.BackendCourse.GroupA1.Api.Template.Application.Audit;
using FEDept.BackendCourse.GroupA1.Api.Template.Contracts;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Authorization;

// an endpoint that does not say who may call it is closed
public sealed class RouteDeclarationMiddleware(RequestDelegate next, AuthAudit audit)
{
    public async Task InvokeAsync(HttpContext context)
    {
        // only RouteEndpoint: routing answers a wrong method with a generated Endpoint without metadata, and that 405 must stay
        if (context.GetEndpoint() is RouteEndpoint endpoint && RouteAccess.FindError(endpoint) is not null)
        {
            audit.DependencyUnavailable("route_configuration");
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            await context.Response.WriteAsJsonAsync(ErrorResponses.AuthorizationUnavailable);
            return;
        }

        await next(context);
    }
}
