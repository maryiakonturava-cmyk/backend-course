using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac;

public sealed class RbacNameTests
{
    [Fact]
    public void TryCreate_TrimsAndLowercases()
    {
        Assert.True(RbacName.TryCreate("  Admin ", out var name));
        Assert.Equal("admin", name.Value);
    }

    [Fact]
    public void TryCreate_Accepts64Characters_Rejects65()
    {
        Assert.True(RbacName.TryCreate(new string('a', 64), out _));
        Assert.False(RbacName.TryCreate(new string('a', 65), out _));
    }

    [Theory]
    [InlineData("1admin")]
    [InlineData("ad@min")]
    [InlineData("ad min")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void TryCreate_RejectsInvalidNames(string? value)
    {
        Assert.False(RbacName.TryCreate(value, out var name));
        Assert.Null(name);
    }

    [Theory]
    [InlineData("read_any")]
    [InlineData("users.v2")]
    [InlineData("user-role")]
    public void TryCreate_AcceptsDigitsDotsUnderscoresAndDashesAfterFirstLetter(string value)
    {
        Assert.True(RbacName.TryCreate(value, out var name));
        Assert.Equal(value, name.Value);
    }

    [Fact]
    public void Create_EqualsByValue()
    {
        Assert.Equal(RbacName.Create("users"), RbacName.Create(" USERS "));
    }

    [Fact]
    public void Create_ThrowsForInvalidName()
    {
        Assert.Throws<ArgumentException>(() => RbacName.Create("1admin"));
    }
}
