using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;

// Lock* methods run SELECT ... FOR UPDATE; call them inside a transaction
public interface IRegistrationChallengeRepository
{
    Task<RegistrationChallenge?> LockByIdAsync(Guid id, CancellationToken ct);

    // every pending user has exactly one challenge; throws when it is missing
    Task<RegistrationChallenge> LockByUserIdAsync(Guid userId, CancellationToken ct);

    Task<RegistrationChallenge?> LockMagicLinkBySecretHashAsync(string secretHash, CancellationToken ct);

    void Add(RegistrationChallenge challenge);
}
