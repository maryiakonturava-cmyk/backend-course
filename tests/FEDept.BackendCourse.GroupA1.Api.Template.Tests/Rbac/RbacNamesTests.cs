using FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac;

public sealed class RbacNamesTests
{
    [Fact]
    public void TryNormalize_TrimsAndLowercases()
    {
        Assert.True(RbacNames.TryNormalize("  Admin ", out var normalized));
        Assert.Equal("admin", normalized);
    }

    [Fact]
    public void TryNormalize_Accepts64Characters_Rejects65()
    {
        Assert.True(RbacNames.TryNormalize(new string('a', 64), out _));
        Assert.False(RbacNames.TryNormalize(new string('a', 65), out _));
    }

    [Theory]
    [InlineData("1admin")]
    [InlineData("ad@min")]
    [InlineData("ad min")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void TryNormalize_RejectsInvalidNames(string? value)
    {
        Assert.False(RbacNames.TryNormalize(value, out _));
    }

    [Theory]
    [InlineData("read_any")]
    [InlineData("users.v2")]
    [InlineData("user-role")]
    public void TryNormalize_AcceptsDigitsDotsUnderscoresAndDashesAfterFirstLetter(string value)
    {
        Assert.True(RbacNames.TryNormalize(value, out var normalized));
        Assert.Equal(value, normalized);
    }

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
