namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;

// RoleIds sorted by ordinal value of their text form
public sealed record UserRolesDetails(Guid UserId, IReadOnlyList<Guid> RoleIds);
