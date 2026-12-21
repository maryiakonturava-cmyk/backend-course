using System.Net;
using FEDept.BackendCourse.GroupA1.Api.Template.Tests.Auth;
using Xunit;
using static FEDept.BackendCourse.GroupA1.Api.Template.Tests.Users.UserProfileTestKit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Users;

public sealed class S3PhotoEndToEndTests(RegistrationTestFactory factory, FlociFixture floci)
    : IClassFixture<RegistrationTestFactory>, IClassFixture<FlociFixture>
{
    [Fact]
    public async Task Own_PhotoFromS3_ReturnsBytes()
    {
        var (id, cookie) = await CreateCallerAsync(factory, "read");
        var key = $"{Guid.NewGuid():N}.webp";
        byte[] bytes = [82, 73, 70, 70, 9, 8, 7];
        await floci.PutAsync(key, bytes);
        await SetProfileAsync(factory.Services, id, null, key);
        using var app = factory.WithSettings(new Dictionary<string, string?>
        {
            ["PhotoStorage:Backend"] = "S3",
            ["PhotoStorage:S3:ServiceUrl"] = floci.ServiceUrl,
            ["PhotoStorage:S3:Region"] = floci.Region,
            ["PhotoStorage:S3:Bucket"] = FlociFixture.Bucket,
            ["PhotoStorage:S3:AccessKey"] = floci.AccessKey,
            ["PhotoStorage:S3:SecretKey"] = floci.SecretKey,
            ["PhotoStorage:S3:ForcePathStyle"] = "true"
        });
        using var client = AuthTestKit.CreateClient(app);

        using var response = await GetAsync(client, $"/users/{id}/photo", cookie);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(bytes, await response.Content.ReadAsByteArrayAsync());
        Assert.Equal("image/webp", response.Content.Headers.ContentType?.ToString());
    }
}
