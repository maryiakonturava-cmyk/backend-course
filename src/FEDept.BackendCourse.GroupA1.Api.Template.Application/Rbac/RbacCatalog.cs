namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;

public static class RbacCatalog
{
    public const string RbacPermission = "rbac";
    public const string ManageAction = "manage";
    public const string UsersPermission = "users";
    public const string ReadAction = "read";
    public const string ReadAnyAction = "read_any";
    public static readonly string[] UsersActions = ["read", "read_any", "update", "update_any", "delete", "delete_any", "list"];
    public static readonly string[] UserRoleActions = ["read", "update", "delete"];
    public const string AdminRole = "admin";
    public const string UserRole = "user";
}
