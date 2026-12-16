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
        var receipts = endpoint.Metadata.OfType<AcceptReceiptAttribute>().ToList();

        // [AllowAnonymous] wins over any [Authorize], a permission and a receipt included, so this pair would open the route
        if (isPublic && endpoint.Metadata.GetMetadata<IAuthorizeData>() is not null)
        {
            return "public and protected at the same time";
        }

        if (permissions.Count == 0 && receipts.Count == 0)
        {
            return isPublic ? null : "no access declaration";
        }

        // it would refuse the request after the permission was already logged as allowed
        if (endpoint.Metadata.OfType<IAuthorizeData>().Any(data => data.Roles is not null || data.Policy is not null))
        {
            return "roles or a named policy beside the declaration";
        }

        if (permissions.Count > 1 || receipts.Count > 1)
        {
            return "more than one permission or receipt";
        }

        if (receipts.Any(receipt => string.IsNullOrWhiteSpace(receipt.HeaderName)))
        {
            return "empty receipt header name";
        }

        return permissions.All(permission => IsName(permission.Permission) && IsName(permission.Action))
            ? null
            : "invalid permission or action name";
    }

    // true when the endpoint declares a receipt and the request carries that header
    public static bool HasReceipt(HttpContext context) =>
        context.GetEndpoint()?.Metadata.GetMetadata<AcceptReceiptAttribute>() is { } receipt
        && context.Request.Headers[receipt.HeaderName].Any(value => !string.IsNullOrWhiteSpace(value));

    // true when the request must prove a session
    public static bool RequiresSession(HttpContext context)
    {
        // FallbackPolicy is not supported.
        return context.GetEndpoint() is { } endpoint
            && (endpoint.Metadata.GetMetadata<IAuthorizeData>() is not null
                || endpoint.Metadata.GetMetadata<AuthorizationPolicy>() is not null)
            && endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null
            && !HasReceipt(context);
    }

    public static bool IsStateChanging(HttpRequest request) =>
        !HttpMethods.IsGet(request.Method)
        && !HttpMethods.IsHead(request.Method)
        && !HttpMethods.IsOptions(request.Method)
        && !HttpMethods.IsTrace(request.Method);

    // the policy stores normalized names, so any other spelling could never match a grant
    private static bool IsName(string value) => RbacNames.TryNormalize(value, out var normalized) && normalized == value;
}
