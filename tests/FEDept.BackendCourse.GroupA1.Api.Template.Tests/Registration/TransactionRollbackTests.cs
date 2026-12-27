using System.Net;
using System.Net.Http.Json;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;
using FEDept.BackendCourse.GroupA1.Api.Template.Contracts;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Repositories;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Registration;

public sealed class TransactionRollbackTests(RegistrationTestFactory factory) : IClassFixture<RegistrationTestFactory>
{
    [Fact]
    public async Task DisposeWithoutCommit_RollsBackSavedChanges()
    {
        var user = NewUser($"rollback-{Guid.NewGuid():N}@example.com");

        using (var scope = factory.Services.CreateScope())
        {
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var transaction = await unitOfWork.BeginTransactionAsync(CancellationToken.None);
            scope.ServiceProvider.GetRequiredService<IUserRepository>().Add(user);
            await unitOfWork.SaveChangesAsync(CancellationToken.None);

            Assert.True(await db.Users.AnyAsync(item => item.Id == user.Id));

            await transaction.DisposeAsync();

            Assert.False(await db.Users.AnyAsync(item => item.Id == user.Id));
        }

        using var checkScope = factory.Services.CreateScope();
        var checkDb = checkScope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await checkDb.Users.AnyAsync(item => item.Id == user.Id));
    }

    [Fact]
    public async Task Register_UniqueViolationAfterPreCheck_ReturnsConflictAndKeepsExistingUser()
    {
        var email = $"race-{Guid.NewGuid():N}@example.com";
        var existing = NewUser(email);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Users.Add(existing);
            await db.SaveChangesAsync();
        }

        using var client = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Registration:ConfirmationEnabled"] = "false"
                }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IUserRepository>();
                services.AddScoped<IUserRepository>(sp =>
                    new PreCheckMissesUserRepository(new UserRepository(sp.GetRequiredService<AppDbContext>())));
            });
        }).CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        using var response = await client.PostAsJsonAsync("/auth/register", new RegisterRequest(email, "abc12345"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var saved = await db.Users.Where(item => item.Email == email).ToListAsync();
            var single = Assert.Single(saved);
            Assert.Equal(existing.Id, single.Id);
            Assert.Equal(existing.PasswordHash, single.PasswordHash);
        }

        using var next = await client.PostAsJsonAsync(
            "/auth/register", new RegisterRequest($"after-race-{Guid.NewGuid():N}@example.com", "abc12345"));
        Assert.Equal(HttpStatusCode.Created, next.StatusCode);
    }

    private static User NewUser(string email)
    {
        var now = DateTimeOffset.UtcNow;
        return new User
        {
            Id = Guid.NewGuid(),
            Email = email,
            PasswordHash = "not-a-real-hash",
            Status = UserStatus.Active,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    private sealed class PreCheckMissesUserRepository(IUserRepository inner) : IUserRepository
    {
        private bool _preCheckDone;

        public Task<User?> FindByEmailAsync(string normalizedEmail, CancellationToken ct)
        {
            if (_preCheckDone)
            {
                return inner.FindByEmailAsync(normalizedEmail, ct);
            }

            _preCheckDone = true;
            return Task.FromResult<User?>(null);
        }

        public Task<User?> FindByIdAsync(Guid id, CancellationToken ct) => inner.FindByIdAsync(id, ct);

        public Task<UserProfileRow?> FindProfileAsync(Guid id, CancellationToken ct) => inner.FindProfileAsync(id, ct);

        public Task<UserPhotoRow?> FindPhotoAsync(Guid id, CancellationToken ct) => inner.FindPhotoAsync(id, ct);

        public Task<bool> IsActiveAsync(Guid id, CancellationToken ct) => inner.IsActiveAsync(id, ct);

        public Task<bool> IsPendingAsync(Guid id, CancellationToken ct) => inner.IsPendingAsync(id, ct);

        public Task<User?> LockAsync(Guid id, CancellationToken ct) => inner.LockAsync(id, ct);

        public Task<bool> TryActivateAsync(Guid id, DateTimeOffset now, CancellationToken ct) =>
            inner.TryActivateAsync(id, now, ct);

        public void Add(User user) => inner.Add(user);
    }
}
