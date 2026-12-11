using FEDept.BackendCourse.GroupA1.Api.Template.Application.Registration;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Security;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Users;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Repositories;

public sealed class RegistrationRepository(AppDbContext db) : IRegistrationRepository
{
    public Task<User?> FindUserByEmailAsync(string normalizedEmail, CancellationToken ct) =>
        db.Users.SingleOrDefaultAsync(user => user.Email == normalizedEmail, ct);

    public Task<User?> FindUserByIdAsync(Guid userId, CancellationToken ct) =>
        db.Users.SingleOrDefaultAsync(user => user.Id == userId, ct);

    public async Task<bool> TryCreateAsync(User user, RegistrationChallenge? challenge, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            db.Users.Add(user);
            if (challenge is not null)
            {
                db.RegistrationChallenges.Add(challenge);
            }

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return true;
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            await transaction.RollbackAsync(ct);
            await transaction.DisposeAsync();
            db.ChangeTracker.Clear();
            var conflictingUser = await db.Users.SingleOrDefaultAsync(item => item.Email == user.Email, ct);
            if (conflictingUser is null)
            {
                throw;
            }

            return false;
        }
    }

    public Task<bool> IsPendingAsync(Guid userId, CancellationToken ct) =>
        db.Users.AnyAsync(user => user.Id == userId && user.Status == UserStatus.Pending, ct);

    public Task<RegistrationChallenge> LockChallengeByUserAsync(Guid userId, CancellationToken ct) =>
        db.RegistrationChallenges
            .FromSqlInterpolated($"SELECT * FROM \"registration_challenges\" WHERE \"user_id\" = {userId} FOR UPDATE")
            .SingleAsync(ct);

    public Task<RegistrationChallenge?> LockChallengeByIdAsync(Guid attemptId, CancellationToken ct) =>
        db.RegistrationChallenges
            .FromSqlInterpolated($"SELECT * FROM \"registration_challenges\" WHERE \"id\" = {attemptId} FOR UPDATE")
            .SingleOrDefaultAsync(ct);

    public Task<RegistrationChallenge?> LockMagicLinkChallengeAsync(string secretHash, CancellationToken ct) =>
        db.RegistrationChallenges
            .FromSqlInterpolated($"SELECT * FROM \"registration_challenges\" WHERE \"secret_hash\" = {secretHash} AND \"method\" = {nameof(ChallengeMethod.MagicLink)} FOR UPDATE")
            .SingleOrDefaultAsync(ct);

    public async Task<bool> TryActivateAsync(Guid userId, DateTimeOffset now, CancellationToken ct) =>
        await db.Users.Where(user => user.Id == userId && user.Status == UserStatus.Pending)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(user => user.Status, UserStatus.Active)
                .SetProperty(user => user.UpdatedAt, now), ct) != 0;
}
