using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;

// only the columns a profile read needs; PhotoKey never leaves the server
public sealed record UserProfileRow(
    Guid Id,
    string Email,
    string? DisplayName,
    string? PhotoKey,
    UserStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);
