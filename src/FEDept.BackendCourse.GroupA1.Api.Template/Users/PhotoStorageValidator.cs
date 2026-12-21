using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Storage;
using Microsoft.Extensions.Options;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Users;

public sealed class PhotoStorageValidator(IHostEnvironment environment) : IValidateOptions<PhotoStorageOptions>
{
    public ValidateOptionsResult Validate(string? name, PhotoStorageOptions options)
    {
        var errors = Errors(options, environment.IsDevelopment()).ToList();
        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }

    private static IEnumerable<string> Errors(PhotoStorageOptions options, bool isDevelopment)
    {
        if (options.Backend == PhotoStorageBackend.Local)
        {
            // local disk serves one instance only, so it stays a development tool
            if (!isDevelopment)
            {
                yield return "PhotoStorage:Backend Local is allowed only in Development; use S3.";
            }

            if (string.IsNullOrWhiteSpace(options.LocalRoot))
            {
                yield return "PhotoStorage:LocalRoot is required for the Local backend.";
            }

            yield break;
        }

        (string Name, string Value)[] required =
        [
            ("PhotoStorage:S3:Bucket", options.S3.Bucket),
            ("PhotoStorage:S3:AccessKey", options.S3.AccessKey),
            ("PhotoStorage:S3:SecretKey", options.S3.SecretKey)
        ];
        foreach (var setting in required.Where(setting => string.IsNullOrWhiteSpace(setting.Value)))
        {
            yield return $"{setting.Name} is required for the S3 backend.";
        }
    }
}
