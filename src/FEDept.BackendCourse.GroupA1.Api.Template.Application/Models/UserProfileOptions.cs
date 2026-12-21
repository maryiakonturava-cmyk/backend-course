namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;

public sealed class UserProfileOptions
{
    public int SelfReadPermitPerMinute { get; set; } = 120;

    public int ForeignReadPermitPerMinute { get; set; } = 60;
}
