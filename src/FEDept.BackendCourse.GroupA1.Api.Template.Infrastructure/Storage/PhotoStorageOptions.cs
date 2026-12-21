namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Storage;

public enum PhotoStorageBackend
{
    S3,
    Local
}

public sealed class PhotoStorageOptions
{
    public PhotoStorageBackend Backend { get; set; } = PhotoStorageBackend.S3;

    public string LocalRoot { get; set; } = string.Empty;

    public S3StorageOptions S3 { get; set; } = new();
}

public sealed class S3StorageOptions
{
    // empty means AWS itself; set it for an S3-compatible server such as Floci
    public string ServiceUrl { get; set; } = string.Empty;

    public string Region { get; set; } = "us-east-1";

    public string Bucket { get; set; } = string.Empty;

    public string AccessKey { get; set; } = string.Empty;

    public string SecretKey { get; set; } = string.Empty;

    public bool ForcePathStyle { get; set; }

    public int TimeoutSeconds { get; set; } = 5;

    public int MaxErrorRetry { get; set; } = 2;
}
