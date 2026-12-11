using FEDept.BackendCourse.GroupA1.Api.Template.Application.Registration;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Users;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;

public interface IRegistrationRepository
{
    Task<User?> FindUserByEmailAsync(string normalizedEmail, CancellationToken ct);
    Task<User?> FindUserByIdAsync(Guid userId, CancellationToken ct);
    Task<bool> TryCreateAsync(User user, RegistrationChallenge? challenge, CancellationToken ct);
    Task<bool> IsPendingAsync(Guid userId, CancellationToken ct);
    Task<RegistrationChallenge> LockChallengeByUserAsync(Guid userId, CancellationToken ct);
    Task<RegistrationChallenge?> LockChallengeByIdAsync(Guid attemptId, CancellationToken ct);
    Task<RegistrationChallenge?> LockMagicLinkChallengeAsync(string secretHash, CancellationToken ct);
    Task<bool> TryActivateAsync(Guid userId, DateTimeOffset now, CancellationToken ct);
}
