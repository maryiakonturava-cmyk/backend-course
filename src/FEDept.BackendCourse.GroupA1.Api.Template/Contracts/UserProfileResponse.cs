namespace FEDept.BackendCourse.GroupA1.Api.Template.Contracts;

// the whole public profile: add a field here only on purpose, never by serializing the User entity
public sealed record UserProfileResponse(
    string Id,
    string Email,
    string? DisplayName,
    string? PhotoUrl,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);
