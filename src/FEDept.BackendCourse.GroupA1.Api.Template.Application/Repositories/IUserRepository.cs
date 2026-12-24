using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;

public interface IUserRepository
{
    // read-only: the returned user is not tracked, so a later LockAsync reads the row fresh
    Task<User?> FindByEmailAsync(string normalizedEmail, CancellationToken ct);

    Task<User?> FindByIdAsync(Guid id, CancellationToken ct);

    // only the profile columns, read without tracking
    Task<UserProfileRow?> FindProfileAsync(Guid id, CancellationToken ct);

    Task<UserPhotoRow?> FindPhotoAsync(Guid id, CancellationToken ct);

    Task<bool> IsActiveAsync(Guid id, CancellationToken ct);

    Task<bool> IsPendingAsync(Guid id, CancellationToken ct);

    // SELECT ... FOR UPDATE; call inside a transaction
    Task<User?> LockAsync(Guid id, CancellationToken ct);

    // flips Pending to Active in one statement; false when the user is no longer pending
    Task<bool> TryActivateAsync(Guid id, DateTimeOffset now, CancellationToken ct);

    void Add(User user);
}
