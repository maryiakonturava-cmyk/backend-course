namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;

public sealed class RbacOptions
{
    public const string BootstrapAdminUserIdKey = "RBAC_BOOTSTRAP_ADMIN_USER_ID";

    // empty or a GUID
    public string? BootstrapAdminUserId { get; set; }
}
