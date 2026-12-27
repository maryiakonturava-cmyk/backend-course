using FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac;

public sealed class RbacNamesTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void NormalizeDescription_EmptyBecomesNull(string? value)
    {
        Assert.Null(RbacNames.NormalizeDescription(value));
    }

    [Fact]
    public void NormalizeDescription_Trims()
    {
        Assert.Equal("Full access", RbacNames.NormalizeDescription("  Full access "));
    }
}
