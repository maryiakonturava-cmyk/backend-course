namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;

// part of the Permission aggregate: built and removed only through Permission
public class PermissionAction
{
    private PermissionAction()
    {
    }

    internal PermissionAction(string name) => Name = name;

    internal PermissionAction(Guid id, Guid permissionId, string name)
    {
        Id = id;
        PermissionId = permissionId;
        Name = name;
    }

    public Guid Id { get; private set; }

    public Guid PermissionId { get; private set; }

    public string Name { get; private set; } = string.Empty;
}
