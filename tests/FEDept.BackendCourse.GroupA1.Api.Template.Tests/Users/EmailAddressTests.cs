using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Users;

public sealed class EmailAddressTests
{
    [Fact]
    public void Create_TrimsAndLowercasesEmail()
    {
        Assert.Equal("user@example.com", EmailAddress.Create(" User@Example.com ").Value);
    }

    [Fact]
    public void Create_EqualsByValue()
    {
        Assert.Equal(EmailAddress.Create("user@example.com"), EmailAddress.Create(" USER@example.com"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-an-email")]
    public void TryCreate_RejectsValueWithoutAt(string? raw)
    {
        Assert.False(EmailAddress.TryCreate(raw, out var email));
        Assert.Null(email);
    }

    [Fact]
    public void Create_ThrowsForValueWithoutAt()
    {
        Assert.Throws<ArgumentException>(() => EmailAddress.Create("not-an-email"));
    }
}
