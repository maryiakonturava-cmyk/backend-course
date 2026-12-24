namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;

public class Permission
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public List<PermissionAction> Actions { get; set; } = [];
}
