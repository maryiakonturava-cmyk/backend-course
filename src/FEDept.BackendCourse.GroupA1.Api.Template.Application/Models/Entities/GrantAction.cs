namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;

// part of the Grant aggregate: built and removed only through Grant
public class GrantAction
{
    private GrantAction()
    {
    }

    internal GrantAction(Guid grantId, Guid permissionActionId)
    {
        GrantId = grantId;
        PermissionActionId = permissionActionId;
    }

    public Guid GrantId { get; private set; }

    public Guid PermissionActionId { get; private set; }
}
