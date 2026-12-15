using Microsoft.AspNetCore.Authorization;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Authorization;

public sealed class PermissionRequirement(string permission, string action) : IAuthorizationRequirement
{
    public string Permission { get; } = permission.ToLowerInvariant();

    public string Action { get; } = action.ToLowerInvariant();
}
