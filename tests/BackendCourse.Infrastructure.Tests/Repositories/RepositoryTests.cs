using FEDept.BackendCourse.GroupA1.Api.Template.Application.Authentication;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Registration;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Security;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Users;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Tests.Repositories;

public sealed class RepositoryTests(PostgresFixture factory) : IClassFixture<PostgresFixture>
{
    private static User NewUser() => new()
    {
        Id = Guid.NewGuid(),
        Email = $"repository-{Guid.NewGuid():N}@example.com",
        PasswordHash = "hash",
        Status = UserStatus.Pending,
        CreatedAt = DateTimeOffset.UtcNow,
        UpdatedAt = DateTimeOffset.UtcNow
    };

    [Fact]
    public async Task Registration_CreateConflict_RollsBackAndLeavesContextUsable()
    {
        await using var db = factory.CreateDbContext();
        var repository = new RegistrationRepository(db);
        var user = NewUser();
        Assert.True(await repository.TryCreateAsync(user, null, default));
        var duplicate = NewUser();
        duplicate.Email = user.Email;

        Assert.False(await repository.TryCreateAsync(duplicate, null, default));

        Assert.Equal(user.Id, (await repository.FindUserByEmailAsync(user.Email, default))!.Id);
        Assert.Null(await repository.FindUserByIdAsync(duplicate.Id, default));
        Assert.Equal(EntityState.Detached, db.Entry(duplicate).State);
        Assert.True(await repository.TryCreateAsync(NewUser(), null, default));
    }

    [Fact]
    public async Task Registration_CreateAndLockChallenge_ActivatesOnlyPendingUser()
    {
        await using var db = factory.CreateDbContext();
        var repository = new RegistrationRepository(db);
        var user = NewUser();
        var now = DateTimeOffset.UtcNow;
        var challenge = new RegistrationChallenge
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            Method = ChallengeMethod.MagicLink,
            SecretHash = $"hash-{Guid.NewGuid():N}",
            LastSentAt = now,
            ExpiresAt = now.AddMinutes(10)
        };
        Assert.True(await repository.TryCreateAsync(user, challenge, default));
        db.ChangeTracker.Clear();
        var unitOfWork = new UnitOfWork(db);
        await using var transaction = await unitOfWork.BeginTransactionAsync(default);

        Assert.True(await repository.IsPendingAsync(user.Id, default));
        Assert.Equal(challenge.Id, (await repository.LockChallengeByUserAsync(user.Id, default)).Id);
        Assert.Equal(challenge.Id, (await repository.LockChallengeByIdAsync(challenge.Id, default))!.Id);
        Assert.Equal(challenge.Id, (await repository.LockMagicLinkChallengeAsync(challenge.SecretHash, default))!.Id);
        Assert.True(await repository.TryActivateAsync(user.Id, now, default));
        Assert.False(await repository.TryActivateAsync(user.Id, now, default));
        await transaction.CommitAsync(default);

        await using var verification = factory.CreateDbContext();
        Assert.Equal(UserStatus.Active, (await verification.Users.SingleAsync(item => item.Id == user.Id)).Status);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Login_ChallengeTransaction_CommitsOrRollsBackOnDispose(bool commit)
    {
        var user = NewUser();
        user.Status = UserStatus.Active;
        var challenge = new LoginChallenge
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            Method = ChallengeMethod.Otp,
            SecretHash = "hash",
            LastSentAt = DateTimeOffset.UtcNow,
            CreatedAt = DateTimeOffset.UtcNow
        };
        await using (var db = factory.CreateDbContext())
        {
            Assert.True(await new RegistrationRepository(db).TryCreateAsync(user, null, default));
            db.ChangeTracker.Clear();
            var repository = new LoginRepository(db);
            var credentials = await repository.FindCredentialsAsync(user.Email, default);
            Assert.Equal(user.Id, credentials!.Id);
            Assert.Empty(db.ChangeTracker.Entries());
            Assert.True(await repository.IsActiveUserAsync(user.Id, default));
            var unitOfWork = new UnitOfWork(db);
            await using (var transaction = await unitOfWork.BeginTransactionAsync(default))
            {
                Assert.Equal(user.Id, (await repository.LockUserAsync(user.Id, default))!.Id);
                repository.AddChallenge(challenge);
                await unitOfWork.SaveChangesAsync(default);
                Assert.Equal(user.Id, await repository.FindChallengeOwnerAsync(challenge.Id, default));
                Assert.Equal(challenge.Id, (await repository.LockChallengeAsync(challenge.Id, default))!.Id);
                Assert.Equal(challenge.Id, (await repository.LockActiveChallengeAsync(user.Id, default))!.Id);
                var sentAt = await repository.FindLastActiveChallengeTimeAsync(user.Id, default);
                Assert.NotNull(sentAt);
                Assert.InRange((sentAt.Value - challenge.LastSentAt).Duration(), TimeSpan.Zero, TimeSpan.FromMilliseconds(1));
                if (commit)
                {
                    await transaction.CommitAsync(default);
                }
            }
        }

        await using var verification = factory.CreateDbContext();
        Assert.Equal(commit, await verification.LoginChallenges.AnyAsync(item => item.Id == challenge.Id));
    }
}
