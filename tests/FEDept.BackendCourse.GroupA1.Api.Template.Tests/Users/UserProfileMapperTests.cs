using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using FEDept.BackendCourse.GroupA1.Api.Template.Users;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Users;

public sealed class UserProfileMapperTests
{
    private static UserProfileRow Row(UserStatus status, string? photoKey) => new(
        Guid.NewGuid(), "user@example.com", null, photoKey, status,
        new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(3)), DateTimeOffset.UnixEpoch);

    [Fact]
    public void TrailingSlashBaseUrl_NoDoubleSlash()
    {
        var row = Row(UserStatus.Active, "a.webp");

        var profile = UserProfileMapper.ToResponse(row, PublicApiOptions.Normalize("https://api.example.test/"));

        Assert.Equal($"https://api.example.test/users/{row.Id:D}/photo", profile.PhotoUrl);
    }

    [Theory]
    [InlineData(UserStatus.Deleting)]
    [InlineData(UserStatus.Deleted)]
    public void DeletingWithKey_PhotoUrlNull(UserStatus status)
    {
        Assert.Null(UserProfileMapper.ToResponse(Row(status, "a.webp"), "https://api.example.test").PhotoUrl);
    }

    [Fact]
    public void Timestamps_AreUtc()
    {
        var profile = UserProfileMapper.ToResponse(Row(UserStatus.Active, null), "https://api.example.test");

        Assert.Equal(TimeSpan.Zero, profile.CreatedAt.Offset);
        Assert.Equal(new DateTimeOffset(2026, 1, 2, 0, 4, 5, TimeSpan.Zero), profile.CreatedAt);
    }
}
