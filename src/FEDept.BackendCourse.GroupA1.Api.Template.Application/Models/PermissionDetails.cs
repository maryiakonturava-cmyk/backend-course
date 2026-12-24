namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;

// Actions sorted by ordinal value
public sealed record PermissionDetails(Guid Id, string Name, string? Description, IReadOnlyList<string> Actions,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);
