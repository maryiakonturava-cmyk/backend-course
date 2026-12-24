using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Storage;
using Microsoft.Extensions.Options;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Storage;

public sealed class S3PhotoStorage(IAmazonS3 s3, IOptions<PhotoStorageOptions> options) : IPhotoStorage
{
    private readonly string _bucket = options.Value.S3.Bucket;

    public async Task<PhotoObjectRead> ReadAsync(string key, CancellationToken ct)
    {
        try
        {
            // the response stream goes to the caller as is, so the object is streamed, never buffered
            var response = await s3.GetObjectAsync(_bucket, key, ct);
            return new PhotoObjectRead.Found(response.ResponseStream);
        }
        catch (AmazonS3Exception exception) when (exception.ErrorCode == "NoSuchKey")
        {
            return new PhotoObjectRead.NotFound();
        }
        // NoSuchBucket lands here too: a missing bucket is a configuration fault, not a missing photo
        catch (Exception exception) when (
            exception is AmazonServiceException or AmazonClientException or HttpRequestException
            || (exception is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return new PhotoObjectRead.Unavailable();
        }
    }

    public static AmazonS3Client CreateClient(S3StorageOptions s3)
    {
        var config = new AmazonS3Config
        {
            ForcePathStyle = s3.ForcePathStyle,
            Timeout = TimeSpan.FromSeconds(s3.TimeoutSeconds),
            MaxErrorRetry = s3.MaxErrorRetry
        };
        if (string.IsNullOrEmpty(s3.ServiceUrl))
        {
            config.RegionEndpoint = RegionEndpoint.GetBySystemName(s3.Region);
        }
        else
        {
            config.ServiceURL = s3.ServiceUrl;
            config.AuthenticationRegion = s3.Region;
        }

        return new AmazonS3Client(new BasicAWSCredentials(s3.AccessKey, s3.SecretKey), config);
    }
}
