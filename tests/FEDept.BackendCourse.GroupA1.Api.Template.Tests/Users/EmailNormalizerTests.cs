using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Users;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Users;

public sealed class EmailNormalizerTests
{
    [Fact]
    public void Normalize_TrimsAndLowercasesEmail()
    {
        Assert.Equal("user@example.com", EmailNormalizer.Normalize(" User@Example.com "));
    }
}
