namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;

public class PermissionAction
{
    public Guid Id { get; set; }

    public Guid PermissionId { get; set; }

    public string Name { get; set; } = string.Empty;
}
