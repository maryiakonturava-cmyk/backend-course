using Amazon.S3;
using Amazon.S3.Model;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Storage;
using Floci.Testcontainers.Aws;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Users;

// one Floci (local S3 emulator) container per test class that needs real S3
public sealed class FlociFixture : IAsyncLifetime
{
    public const string Bucket = "profile-photos";

    private readonly FlociContainer _floci = new FlociBuilder("floci/floci:2.7.0").Build();

    public string ServiceUrl => _floci.GetEndpoint().ToString();

    public string AccessKey => _floci.AccessKey;

    public string SecretKey => _floci.SecretKey;

    public string Region => _floci.Region;

    public S3StorageOptions Options(string bucket = Bucket, string? serviceUrl = null) => new()
    {
        ServiceUrl = serviceUrl ?? ServiceUrl,
        Region = Region,
        Bucket = bucket,
        AccessKey = AccessKey,
        SecretKey = SecretKey,
        ForcePathStyle = true
    };

    public async Task PutAsync(string key, byte[] bytes)
    {
        using var s3 = S3PhotoStorage.CreateClient(Options());
        await s3.PutObjectAsync(new PutObjectRequest { BucketName = Bucket, Key = key, InputStream = new MemoryStream(bytes) });
    }

    public async Task InitializeAsync()
    {
        await _floci.StartAsync();
        using var s3 = S3PhotoStorage.CreateClient(Options());
        await s3.PutBucketAsync(Bucket);
    }

    public Task DisposeAsync() => _floci.DisposeAsync().AsTask();
}
