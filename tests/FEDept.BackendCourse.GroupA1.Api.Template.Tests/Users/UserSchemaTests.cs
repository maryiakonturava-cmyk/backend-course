using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence;
using FEDept.BackendCourse.GroupA1.Api.Template.Tests.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Users;

public sealed class UserSchemaTests(RegistrationTestFactory factory) : IClassFixture<RegistrationTestFactory>
{
    private const string CheckViolation = "23514";
    private const string TooLong = "22001";
    private const string UniqueViolation = "23505";

    [Fact]
    public async Task DisplayName_81Characters_IsRejected()
    {
        var error = await SetProfileExpectingErrorAsync(new string('a', 81), photoKey: null);

        Assert.Contains(error, new[] { CheckViolation, TooLong });
    }

    [Theory]
    [InlineData("a\u0007b")]
    [InlineData("a\u0085b")]
    public async Task DisplayName_WithControlCharacter_IsRejected(string displayName)
    {
        Assert.Equal(CheckViolation, await SetProfileExpectingErrorAsync(displayName, photoKey: null));
    }

    [Fact]
    public async Task DisplayName_Empty_IsRejected()
    {
        Assert.Equal(CheckViolation, await SetProfileExpectingErrorAsync(string.Empty, photoKey: null));
    }

    [Fact]
    public async Task DisplayName_80CharactersAndNull_AreAccepted()
    {
        await SetProfileAsync(await NewUserAsync(), new string('ж', 80), photoKey: null);
        await SetProfileAsync(await NewUserAsync(), displayName: null, photoKey: null);
    }

    [Fact]
    public async Task Status_UnknownValue_IsRejected()
    {
        var id = await NewUserAsync();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var error = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync($"UPDATE \"Users\" SET \"Status\" = 'Archived' WHERE \"Id\" = {id}"));

        Assert.Equal(CheckViolation, error.SqlState);
    }

    [Fact]
    public async Task PhotoKey_SameKeyForTwoUsers_IsRejected()
    {
        var key = $"{Guid.NewGuid():N}.webp";
        await SetProfileAsync(await NewUserAsync(), displayName: null, key);

        Assert.Equal(UniqueViolation, await SetProfileExpectingErrorAsync(displayName: null, key));
    }

    [Fact]
    public async Task PhotoKey_NullForManyUsers_IsAccepted()
    {
        await SetProfileAsync(await NewUserAsync(), displayName: null, photoKey: null);
        await SetProfileAsync(await NewUserAsync(), displayName: null, photoKey: null);
    }

    private Task<Guid> NewUserAsync() => AuthTestKit.CreateUserAsync(factory.Services, AuthTestKit.NewEmail());

    private async Task SetProfileAsync(Guid id, string? displayName, string? photoKey)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = await db.Users.SingleAsync(item => item.Id == id);
        user.DisplayName = displayName;
        user.PhotoKey = photoKey;
        await db.SaveChangesAsync();
    }

    private async Task<string> SetProfileExpectingErrorAsync(string? displayName, string? photoKey)
    {
        var id = await NewUserAsync();
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => SetProfileAsync(id, displayName, photoKey));
        return Assert.IsType<PostgresException>(error.InnerException).SqlState;
    }
}
