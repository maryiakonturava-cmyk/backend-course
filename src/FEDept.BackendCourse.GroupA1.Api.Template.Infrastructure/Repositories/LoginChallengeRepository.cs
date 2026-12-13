using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Repositories;

public sealed class LoginChallengeRepository(AppDbContext db) : ILoginChallengeRepository
{
    public Task<Guid?> FindUserIdAsync(Guid id, CancellationToken ct) =>
        db.LoginChallenges.AsNoTracking()
            .Where(challenge => challenge.Id == id)
            .Select(challenge => (Guid?)challenge.UserId)
            .SingleOrDefaultAsync(ct);

    public Task<DateTimeOffset?> FindPendingLastSentAtAsync(Guid userId, CancellationToken ct) =>
        db.LoginChallenges.AsNoTracking()
            .Where(challenge => challenge.UserId == userId && challenge.ConsumedAt == null)
            .Select(challenge => (DateTimeOffset?)challenge.LastSentAt)
            .SingleOrDefaultAsync(ct);

    public Task<LoginChallenge?> LockByIdAsync(Guid id, CancellationToken ct) =>
        db.LoginChallenges
            .FromSqlInterpolated($"SELECT * FROM login_challenges WHERE id = {id} FOR UPDATE")
            .SingleOrDefaultAsync(ct);

    public Task<LoginChallenge?> LockPendingByUserIdAsync(Guid userId, CancellationToken ct) =>
        db.LoginChallenges
            .FromSqlInterpolated($"SELECT * FROM login_challenges WHERE user_id = {userId} AND consumed_at IS NULL FOR UPDATE")
            .SingleOrDefaultAsync(ct);

    public void Add(LoginChallenge challenge) => db.LoginChallenges.Add(challenge);
}
