namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;

public sealed record RoleDetails(Guid Id, string Name, string? Description, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);
