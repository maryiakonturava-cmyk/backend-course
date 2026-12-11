using FEDept.BackendCourse.GroupA1.Api.Template.Application.Security;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Security;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Tests.Security;

public sealed class OtpGeneratorTests
{
    [Fact]
    public void Generate_ReturnsExactlySixAsciiDigits()
    {
        var otps = Enumerable.Range(0, 100).Select(_ => OtpGenerator.Generate());

        Assert.All(otps, otp => Assert.Matches("^[0-9]{6}$", otp));
    }
}
