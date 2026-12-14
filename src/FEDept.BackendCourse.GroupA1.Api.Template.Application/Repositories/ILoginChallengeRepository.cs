using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;

// Lock* methods run SELECT ... FOR UPDATE; call them inside a transaction
public interface ILoginChallengeRepository
{
    Task<Guid?> FindUserIdAsync(Guid id, CancellationToken ct);

    // LastSentAt of the user's unconsumed challenge, if any
    Task<DateTimeOffset?> FindPendingLastSentAtAsync(Guid userId, CancellationToken ct);

    Task<LoginChallenge?> LockByIdAsync(Guid id, CancellationToken ct);

    Task<LoginChallenge?> LockPendingByUserIdAsync(Guid userId, CancellationToken ct);

    void Add(LoginChallenge challenge);
}
