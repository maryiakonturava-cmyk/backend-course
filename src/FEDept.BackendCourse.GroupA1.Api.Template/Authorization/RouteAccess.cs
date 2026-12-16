using Microsoft.AspNetCore.Authorization;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Authorization;

// the only code that interprets access declarations
public static class RouteAccess
{
    // true when the request must prove a session
    public static bool RequiresSession(HttpContext context)
    {
        // FallbackPolicy is not supported.
        return context.GetEndpoint() is { } endpoint
            && (endpoint.Metadata.GetMetadata<IAuthorizeData>() is not null
                || endpoint.Metadata.GetMetadata<AuthorizationPolicy>() is not null)
            && endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null;
    }

    public static bool IsStateChanging(HttpRequest request) =>
        !HttpMethods.IsGet(request.Method)
        && !HttpMethods.IsHead(request.Method)
        && !HttpMethods.IsOptions(request.Method)
        && !HttpMethods.IsTrace(request.Method);
}
