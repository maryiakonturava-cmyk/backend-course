using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;

public sealed record UserPhotoRow(Guid Id, UserStatus Status, string? PhotoKey);
