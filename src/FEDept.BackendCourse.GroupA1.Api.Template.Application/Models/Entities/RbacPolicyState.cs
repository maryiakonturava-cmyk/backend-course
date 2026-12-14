namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;

// single row, Id = 1; Version grows on every RBAC change
public class RbacPolicyState
{
    public int Id { get; set; }

    public long Version { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
