using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Authentication;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Authentication;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Security;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Security;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Tests;

public sealed class MigrationTests(PostgresFixture factory) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task Migrations_Apply_And_UsersTable_Exists()
    {
        await using var db = factory.CreateDbContext();
        Assert.True(await db.Database.CanConnectAsync());
        await db.Users.AnyAsync();
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task LoginChallenges_AllowOnlyOneUnconsumedAttemptPerUser()
    {
        await using var db = factory.CreateDbContext();
        var now = DateTimeOffset.UtcNow;
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = $"migration-{Guid.NewGuid():N}@example.com",
            PasswordHash = "hash",
            Status = UserStatus.Active,
            CreatedAt = now,
            UpdatedAt = now
        };
        LoginChallenge Challenge(DateTimeOffset? consumedAt) => new()
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            Method = ChallengeMethod.Otp,
            SecretHash = "hash",
            LastSentAt = now,
            CreatedAt = now,
            ConsumedAt = consumedAt,
            ConsumedReason = consumedAt is null ? null : ConsumedReason.Replaced
        };
        db.Users.Add(user);
        db.LoginChallenges.AddRange(Challenge(now), Challenge(now), Challenge(null));
        await db.SaveChangesAsync();

        db.LoginChallenges.Add(Challenge(null));

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        var postgresException = Assert.IsType<PostgresException>(exception.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, postgresException.SqlState);
    }
}
