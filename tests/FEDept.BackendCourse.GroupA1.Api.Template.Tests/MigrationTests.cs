using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests;

public sealed class MigrationTests(RegistrationTestFactory factory) : IClassFixture<RegistrationTestFactory>
{
    [Fact]
    public async Task Migrations_Apply_And_UsersTable_Exists()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.True(await db.Database.CanConnectAsync());
        await db.Users.AnyAsync();
    }

    [Fact]
    public async Task LoginChallenges_AllowOnlyOneUnconsumedAttemptPerUser()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTimeOffset.UtcNow;
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = $"migration-{Guid.NewGuid():N}@example.com",
            PasswordHash = "hash",
            Status = UserStatus.Active,
            CreatedAt = now,
            UpdatedAt = now
        };
        LoginChallenge Challenge(DateTimeOffset? consumedAt) => new()
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            Method = ChallengeMethod.Otp,
            SecretHash = "hash",
            LastSentAt = now,
            CreatedAt = now,
            ConsumedAt = consumedAt,
            ConsumedReason = consumedAt is null ? null : ConsumedReason.Replaced
        };
        db.Users.Add(user);
        db.LoginChallenges.AddRange(Challenge(now), Challenge(now), Challenge(null));
        await db.SaveChangesAsync();

        db.LoginChallenges.Add(Challenge(null));

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        var postgresException = Assert.IsType<PostgresException>(exception.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, postgresException.SqlState);
    }

    [Fact]
    public async Task Rbac_Tables_Exist_And_PolicyStateSeeded()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var state = Assert.Single(await db.RbacPolicyStates.ToListAsync());
        Assert.Equal(1, state.Id);
        Assert.Equal(0, state.Version);
    }

    [Fact]
    public async Task Roles_RejectDuplicateName()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var name = $"role{Guid.NewGuid():N}";
        db.Roles.Add(NewRole(name));
        await db.SaveChangesAsync();

        db.Roles.Add(NewRole(name));

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        var postgresException = Assert.IsType<PostgresException>(exception.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, postgresException.SqlState);
    }

    [Fact]
    public async Task Roles_InUse_CannotBeDeletedByCascade()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTimeOffset.UtcNow;
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = $"migration-{Guid.NewGuid():N}@example.com",
            PasswordHash = "hash",
            Status = UserStatus.Active,
            CreatedAt = now,
            UpdatedAt = now
        };
        var role = NewRole($"role{Guid.NewGuid():N}");
        db.Users.Add(user);
        db.Roles.Add(role);
        db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = role.Id });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        db.Roles.Remove(role);

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        var postgresException = Assert.IsType<PostgresException>(exception.InnerException);
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, postgresException.SqlState);
    }

    private static Role NewRole(string name)
    {
        var now = DateTimeOffset.UtcNow;
        return new Role { Id = Guid.NewGuid(), Name = name, CreatedAt = now, UpdatedAt = now };
    }
}
