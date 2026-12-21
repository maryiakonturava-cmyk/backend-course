using System.Text.RegularExpressions;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Storage;
using Microsoft.Extensions.Options;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Storage;

// development only: one API instance reading photos from a local folder
public sealed partial class LocalPhotoStorage(IOptions<PhotoStorageOptions> options) : IPhotoStorage
{
    private readonly string _root = options.Value.LocalRoot;

    public Task<PhotoObjectRead> ReadAsync(string key, CancellationToken ct)
    {
        // a key is a plain file name, so it can never point outside the root
        if (!FileName().IsMatch(key) || key is "." or "..")
        {
            return Task.FromResult<PhotoObjectRead>(new PhotoObjectRead.NotFound());
        }

        try
        {
            var stream = new FileStream(
                Path.Combine(_root, key), FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 4096, useAsync: true);
            return Task.FromResult<PhotoObjectRead>(new PhotoObjectRead.Found(stream));
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return Task.FromResult<PhotoObjectRead>(new PhotoObjectRead.NotFound());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Task.FromResult<PhotoObjectRead>(new PhotoObjectRead.Unavailable());
        }
    }

    [GeneratedRegex("^[A-Za-z0-9_.-]+$")]
    private static partial Regex FileName();
}
