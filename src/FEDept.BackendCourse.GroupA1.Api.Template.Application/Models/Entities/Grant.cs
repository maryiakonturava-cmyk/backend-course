namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;

public class Grant
{
    public Guid Id { get; set; }

    public Guid RoleId { get; set; }

    public Guid PermissionId { get; set; }

    // true exactly when Actions is empty
    public bool AllActions { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public List<GrantAction> Actions { get; set; } = [];
}
