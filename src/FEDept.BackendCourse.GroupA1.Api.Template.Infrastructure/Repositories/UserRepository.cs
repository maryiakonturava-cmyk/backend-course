using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Repositories;

public sealed class UserRepository(AppDbContext db) : IUserRepository
{
    public Task<User?> FindByEmailAsync(string normalizedEmail, CancellationToken ct) =>
        db.Users.AsNoTracking().SingleOrDefaultAsync(user => user.Email == normalizedEmail, ct);

    public Task<User?> FindByIdAsync(Guid id, CancellationToken ct) =>
        db.Users.AsNoTracking().SingleOrDefaultAsync(user => user.Id == id, ct);

    public Task<UserProfileRow?> FindProfileAsync(Guid id, CancellationToken ct) =>
        db.Users.AsNoTracking()
            .Where(user => user.Id == id)
            .Select(user => new UserProfileRow(
                user.Id, user.Email, user.DisplayName, user.PhotoKey, user.Status, user.CreatedAt, user.UpdatedAt))
            .SingleOrDefaultAsync(ct);

    public Task<UserPhotoRow?> FindPhotoAsync(Guid id, CancellationToken ct) =>
        db.Users.AsNoTracking()
            .Where(user => user.Id == id)
            .Select(user => new UserPhotoRow(user.Id, user.Status, user.PhotoKey))
            .SingleOrDefaultAsync(ct);

    public Task<bool> IsActiveAsync(Guid id, CancellationToken ct) =>
        db.Users.AsNoTracking().AnyAsync(user => user.Id == id && user.Status == UserStatus.Active, ct);

    public Task<bool> IsPendingAsync(Guid id, CancellationToken ct) =>
        db.Users.AnyAsync(user => user.Id == id && user.Status == UserStatus.Pending, ct);

    public Task<User?> LockAsync(Guid id, CancellationToken ct) =>
        db.Users.FromSqlInterpolated($"SELECT * FROM \"Users\" WHERE \"Id\" = {id} FOR UPDATE").SingleOrDefaultAsync(ct);

    public async Task<bool> TryActivateAsync(Guid id, DateTimeOffset now, CancellationToken ct)
    {
        // Check and update together so confirmation cannot overwrite a concurrent block or deletion.
        var activated = await db.Users.Where(user => user.Id == id && user.Status == UserStatus.Pending)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(user => user.Status, UserStatus.Active)
                .SetProperty(user => user.UpdatedAt, now), ct);
        return activated > 0;
    }

    public void Add(User user) => db.Users.Add(user);
}
