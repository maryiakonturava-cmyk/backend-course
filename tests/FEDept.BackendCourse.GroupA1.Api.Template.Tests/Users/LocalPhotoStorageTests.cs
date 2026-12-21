using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Storage;
using Microsoft.Extensions.Options;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Users;

public sealed class LocalPhotoStorageTests : IDisposable
{
    private readonly string _parent = Directory.CreateTempSubdirectory("photo-storage-tests-").FullName;
    private readonly string _root;

    public LocalPhotoStorageTests()
    {
        _root = Directory.CreateDirectory(Path.Combine(_parent, "root")).FullName;
    }

    public void Dispose() => Directory.Delete(_parent, recursive: true);

    private LocalPhotoStorage Storage() =>
        new(Options.Create(new PhotoStorageOptions { Backend = PhotoStorageBackend.Local, LocalRoot = _root }));

    [Fact]
    public async Task ExistingFile_ReturnsFoundWithBytes()
    {
        byte[] bytes = [1, 2, 3, 4];
        await File.WriteAllBytesAsync(Path.Combine(_root, "photo-1.webp"), bytes);

        var read = Assert.IsType<PhotoObjectRead.Found>(await Storage().ReadAsync("photo-1.webp", CancellationToken.None));
        await using var content = read.Content;
        using var copy = new MemoryStream();
        await content.CopyToAsync(copy);

        Assert.Equal(bytes, copy.ToArray());
    }

    [Fact]
    public async Task MissingFile_ReturnsNotFound()
    {
        Assert.IsType<PhotoObjectRead.NotFound>(await Storage().ReadAsync("missing.webp", CancellationToken.None));
    }

    [Theory]
    [InlineData("../outside.webp")]
    [InlineData("root/../../outside.webp")]
    [InlineData("a/b.webp")]
    [InlineData("a\\b.webp")]
    [InlineData("..")]
    [InlineData(".")]
    [InlineData("")]
    public async Task KeyLeavingRoot_ReturnsNotFound(string key)
    {
        // a real file next to the root: a key that escapes the root would find it
        await File.WriteAllBytesAsync(Path.Combine(_parent, "outside.webp"), [9]);

        Assert.IsType<PhotoObjectRead.NotFound>(await Storage().ReadAsync(key, CancellationToken.None));
    }

    [Fact]
    public async Task KeyNamesAFolder_ReturnsUnavailable()
    {
        // the file cannot be opened although something is there: an I/O fault, not a missing photo
        Directory.CreateDirectory(Path.Combine(_root, "photo.webp"));

        Assert.IsType<PhotoObjectRead.Unavailable>(await Storage().ReadAsync("photo.webp", CancellationToken.None));
    }
}
