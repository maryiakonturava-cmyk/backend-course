using Microsoft.AspNetCore.Authorization;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Authorization;

// an AuthorizeAttribute, so AccessCookieAuthenticationHandler authenticates the endpoint (it looks for IAuthorizeData)
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false)]
public sealed class RequirePermissionAttribute(string permission, string action) : AuthorizeAttribute, IAuthorizationRequirementData
{
    public IEnumerable<IAuthorizationRequirement> GetRequirements() => [new PermissionRequirement(permission, action)];
}
