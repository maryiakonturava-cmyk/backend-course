using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac;

public sealed class RoleTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_SetsNormalizedFieldsAndTimes()
    {
        var role = Role.Create(RbacName.Create(" Editor "), "  Edits things ", Now);

        Assert.NotEqual(Guid.Empty, role.Id);
        Assert.Equal("editor", role.Name);
        Assert.Equal("Edits things", role.Description);
        Assert.Equal(Now, role.CreatedAt);
        Assert.Equal(Now, role.UpdatedAt);
    }

    [Fact]
    public void Change_ReplacesNameAndDescription_KeepsCreatedAt()
    {
        var role = Role.Create(RbacName.Create("editor"), "Edits things", Now);

        role.Change(RbacName.Create("writer"), "   ", Now.AddMinutes(1));

        Assert.Equal("writer", role.Name);
        Assert.Null(role.Description);
        Assert.Equal(Now, role.CreatedAt);
        Assert.Equal(Now.AddMinutes(1), role.UpdatedAt);
    }
}
