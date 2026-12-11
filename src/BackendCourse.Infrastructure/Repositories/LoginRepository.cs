using FEDept.BackendCourse.GroupA1.Api.Template.Application.Authentication;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Users;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Repositories;

public sealed class LoginRepository(AppDbContext db) : ILoginRepository
{
    public Task<User?> FindCredentialsAsync(string normalizedEmail, CancellationToken ct) =>
        db.Users.AsNoTracking().SingleOrDefaultAsync(user => user.Email == normalizedEmail, ct);

    public Task<bool> IsActiveUserAsync(Guid userId, CancellationToken ct) =>
        db.Users.AsNoTracking().AnyAsync(user => user.Id == userId && user.Status == UserStatus.Active, ct);

    public Task<Guid?> FindChallengeOwnerAsync(Guid attemptId, CancellationToken ct) =>
        db.LoginChallenges.AsNoTracking()
            .Where(challenge => challenge.Id == attemptId)
            .Select(challenge => (Guid?)challenge.UserId)
            .SingleOrDefaultAsync(ct);

    public Task<DateTimeOffset?> FindLastActiveChallengeTimeAsync(Guid userId, CancellationToken ct) =>
        db.LoginChallenges.AsNoTracking()
            .Where(challenge => challenge.UserId == userId && challenge.ConsumedAt == null)
            .Select(challenge => (DateTimeOffset?)challenge.LastSentAt)
            .SingleOrDefaultAsync(ct);

    public Task<User?> LockUserAsync(Guid userId, CancellationToken ct) =>
        db.Users.FromSqlInterpolated($"SELECT * FROM \"Users\" WHERE \"Id\" = {userId} FOR UPDATE")
            .SingleOrDefaultAsync(ct);

    public Task<LoginChallenge?> LockChallengeAsync(Guid attemptId, CancellationToken ct) =>
        db.LoginChallenges.FromSqlInterpolated($"SELECT * FROM login_challenges WHERE id = {attemptId} FOR UPDATE")
            .SingleOrDefaultAsync(ct);

    public Task<LoginChallenge?> LockActiveChallengeAsync(Guid userId, CancellationToken ct) =>
        db.LoginChallenges
            .FromSqlInterpolated($"SELECT * FROM login_challenges WHERE user_id = {userId} AND consumed_at IS NULL FOR UPDATE")
            .SingleOrDefaultAsync(ct);

    public void AddChallenge(LoginChallenge challenge) => db.LoginChallenges.Add(challenge);
}
