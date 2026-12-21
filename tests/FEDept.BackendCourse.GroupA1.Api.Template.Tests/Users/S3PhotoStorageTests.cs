using System.Diagnostics;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Storage;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Users;

public sealed class S3PhotoStorageTests(FlociFixture floci) : IClassFixture<FlociFixture>
{
    private static S3PhotoStorage Storage(S3StorageOptions s3) =>
        new(S3PhotoStorage.CreateClient(s3), Microsoft.Extensions.Options.Options.Create(new PhotoStorageOptions { S3 = s3 }));

    [Fact]
    public async Task ExistingObject_ReturnsFoundWithBytes()
    {
        var key = $"{Guid.NewGuid():N}.webp";
        byte[] bytes = [82, 73, 70, 70, 1, 2, 3];
        await floci.PutAsync(key, bytes);

        var read = Assert.IsType<PhotoObjectRead.Found>(await Storage(floci.Options()).ReadAsync(key, CancellationToken.None));
        await using var content = read.Content;
        using var copy = new MemoryStream();
        await content.CopyToAsync(copy);

        Assert.Equal(bytes, copy.ToArray());
    }

    [Fact]
    public async Task MissingKey_ReturnsNotFound()
    {
        Assert.IsType<PhotoObjectRead.NotFound>(
            await Storage(floci.Options()).ReadAsync("missing.webp", CancellationToken.None));
    }

    [Fact]
    public async Task MissingBucket_ReturnsUnavailable()
    {
        Assert.IsType<PhotoObjectRead.Unavailable>(
            await Storage(floci.Options(bucket: "no-such-bucket")).ReadAsync("photo.webp", CancellationToken.None));
    }

    [Fact]
    public async Task ServerDown_ReturnsUnavailable()
    {
        var timer = Stopwatch.StartNew();

        var read = await Storage(floci.Options(serviceUrl: "http://127.0.0.1:1")).ReadAsync("photo.webp", CancellationToken.None);

        Assert.IsType<PhotoObjectRead.Unavailable>(read);
        Assert.True(timer.Elapsed < TimeSpan.FromSeconds(15), $"took {timer.Elapsed}");
    }
}
