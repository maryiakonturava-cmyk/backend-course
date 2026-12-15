namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;

// AllActions => Actions is []; otherwise Actions sorted by ordinal value
public sealed record GrantDetails(Guid Id, Guid RoleId, Guid PermissionId, bool AllActions, IReadOnlyList<string> Actions,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);
