using FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;
using Microsoft.AspNetCore.Authorization;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Authorization;

// the only code that interprets access declarations
public static class RouteAccess
{
    // null when the declaration is valid, else a short reason for the log
    public static string? FindError(Endpoint endpoint)
    {
        var isPublic = endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null;
        var permissions = endpoint.Metadata.OfType<IAuthorizationRequirementData>()
            .SelectMany(data => data.GetRequirements())
            .OfType<PermissionRequirement>()
            .ToList();

        if (permissions.Count == 0)
        {
            return isPublic ? null : "no access declaration";
        }

        // [AllowAnonymous] wins over every requirement, so this pair would open the route
        if (isPublic)
        {
            return "public and protected at the same time";
        }

        if (permissions.Count > 1)
        {
            return "more than one permission";
        }

        return IsName(permissions[0].Permission) && IsName(permissions[0].Action) ? null : "invalid permission or action name";
    }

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

    // the policy stores normalized names, so any other spelling could never match a grant
    private static bool IsName(string value) => RbacNames.TryNormalize(value, out var normalized) && normalized == value;
}
