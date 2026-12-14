using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Repositories;

public sealed class RegistrationChallengeRepository(AppDbContext db) : IRegistrationChallengeRepository
{
    // row lock: FOR UPDATE serializes concurrent confirms so the 5-attempt cap holds
    public Task<RegistrationChallenge?> LockByIdAsync(Guid id, CancellationToken ct) =>
        db.RegistrationChallenges
            .FromSqlInterpolated($"SELECT * FROM \"registration_challenges\" WHERE \"id\" = {id} FOR UPDATE")
            .SingleOrDefaultAsync(ct);

    public Task<RegistrationChallenge> LockByUserIdAsync(Guid userId, CancellationToken ct) =>
        db.RegistrationChallenges
            .FromSqlInterpolated($"SELECT * FROM \"registration_challenges\" WHERE \"user_id\" = {userId} FOR UPDATE")
            .SingleAsync(ct);

    // row lock: FOR UPDATE makes a concurrent double submit activate once
    public Task<RegistrationChallenge?> LockMagicLinkBySecretHashAsync(string secretHash, CancellationToken ct) =>
        db.RegistrationChallenges
            .FromSqlInterpolated($"SELECT * FROM \"registration_challenges\" WHERE \"secret_hash\" = {secretHash} AND \"method\" = {nameof(ChallengeMethod.MagicLink)} FOR UPDATE")
            .SingleOrDefaultAsync(ct);

    public void Add(RegistrationChallenge challenge) => db.RegistrationChallenges.Add(challenge);
}
