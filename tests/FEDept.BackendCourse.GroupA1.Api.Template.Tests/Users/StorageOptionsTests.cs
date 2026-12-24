using FEDept.BackendCourse.GroupA1.Api.Template.Tests.Auth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Options;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Users;

public sealed class StorageOptionsTests(RegistrationTestFactory factory) : IClassFixture<RegistrationTestFactory>
{
    [Fact]
    public void LocalBackendOutsideDevelopment_FailsAtStart()
    {
        using var app = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production"));

        var exception = Assert.Throws<OptionsValidationException>(() => app.CreateClient());

        Assert.Contains("PhotoStorage:Backend", exception.Message);
    }

    [Fact]
    public void S3BackendWithoutBucket_FailsAtStart()
    {
        using var app = factory.WithSettings(new Dictionary<string, string?>
        {
            ["PhotoStorage:Backend"] = "S3",
            ["PhotoStorage:S3:AccessKey"] = "test",
            ["PhotoStorage:S3:SecretKey"] = "test"
        });

        var exception = Assert.Throws<OptionsValidationException>(() => app.CreateClient());

        Assert.Contains("PhotoStorage:S3:Bucket", exception.Message);
    }

    [Fact]
    public void LocalBackendWithoutRoot_FailsAtStart()
    {
        using var app = factory.WithSettings(new Dictionary<string, string?> { ["PhotoStorage:LocalRoot"] = "" });

        var exception = Assert.Throws<OptionsValidationException>(() => app.CreateClient());

        Assert.Contains("PhotoStorage:LocalRoot", exception.Message);
    }
}
