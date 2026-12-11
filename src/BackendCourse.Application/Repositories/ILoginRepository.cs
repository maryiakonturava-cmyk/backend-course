using FEDept.BackendCourse.GroupA1.Api.Template.Application.Authentication;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Users;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;

public interface ILoginRepository
{
    Task<User?> FindCredentialsAsync(string normalizedEmail, CancellationToken ct);
    Task<bool> IsActiveUserAsync(Guid userId, CancellationToken ct);
    Task<Guid?> FindChallengeOwnerAsync(Guid attemptId, CancellationToken ct);
    Task<DateTimeOffset?> FindLastActiveChallengeTimeAsync(Guid userId, CancellationToken ct);
    Task<User?> LockUserAsync(Guid userId, CancellationToken ct);
    Task<LoginChallenge?> LockChallengeAsync(Guid attemptId, CancellationToken ct);
    Task<LoginChallenge?> LockActiveChallengeAsync(Guid userId, CancellationToken ct);
    void AddChallenge(LoginChallenge challenge);
}
