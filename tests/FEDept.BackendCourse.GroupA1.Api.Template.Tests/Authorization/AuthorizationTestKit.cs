using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Authentication;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Repositories;
using FEDept.BackendCourse.GroupA1.Api.Template.Tests.Auth;
using FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Authorization;

// create users and roles through the plain factory: every app made from it shares its database and JWT keys
internal static class AuthorizationTestKit
{
    public const string ForeignOrigin = "https://evil.example";

    public static WebApplicationFactory<Program> WithLogs(this RegistrationTestFactory factory, CapturingLoggerProvider logs) =>
        factory.WithTestServices(logs, _ => { });

    // reading the user status fails
    public static WebApplicationFactory<Program> WithUsersDown(this RegistrationTestFactory factory, CapturingLoggerProvider? logs = null) =>
        factory.WithTestServices(logs, services =>
        {
            services.RemoveAll<IUserRepository>();
            services.AddScoped<IUserRepository, UnavailableUserRepository>();
        });

    // reading the policy version, or else loading the snapshot, fails
    public static WebApplicationFactory<Program> WithPolicyDown(this RegistrationTestFactory factory, bool failVersion,
        CapturingLoggerProvider? logs = null) =>
        factory.WithTestServices(logs, services =>
        {
            services.RemoveAll<IRbacPolicyRepository>();
            services.AddScoped<IRbacPolicyRepository>(provider =>
                new FailingPolicyRepository(new RbacPolicyRepository(provider.GetRequiredService<AppDbContext>()), failVersion));
        });

    // reading the user's roles fails
    public static WebApplicationFactory<Program> WithUserRolesDown(this RegistrationTestFactory factory, CapturingLoggerProvider logs) =>
        factory.WithTestServices(logs, services =>
        {
            services.RemoveAll<IUserRoleRepository>();
            services.AddScoped<IUserRoleRepository, UnavailableUserRoleRepository>();
        });

    public static WebApplicationFactory<Program> WithTestServices(this RegistrationTestFactory factory, CapturingLoggerProvider? logs,
        Action<IServiceCollection> configure) =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureTestServices(services =>
            {
                services.AddControllers().AddApplicationPart(typeof(RbacProtectedTestController).Assembly);
                configure(services);
            });
            if (logs is not null)
            {
                builder.ConfigureLogging(logging => logging.AddProvider(logs));
            }
        });

    public static string AccessCookie(this RegistrationTestFactory factory, Guid userId) =>
        $"access_token={factory.Services.GetRequiredService<ITokenService>().Issue(userId).AccessToken}";

    public static Task<HttpResponseMessage> PostAsync(HttpClient client, string path, string? cookie, string? origin = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        if (cookie is not null)
        {
            request.Headers.Add("Cookie", cookie);
        }

        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        return client.SendAsync(request);
    }

    public static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(["code", "message"], body.EnumerateObject().Select(property => property.Name));
        Assert.Equal(code, body.GetProperty("code").GetString());
    }
}

// not a database error on purpose: every failed read must close access
internal sealed class UnavailableUserRepository : IUserRepository
{
    private static TimeoutException Down => new("users down");

    public Task<User?> FindByEmailAsync(string normalizedEmail, CancellationToken ct) => throw Down;

    public Task<User?> FindByIdAsync(Guid id, CancellationToken ct) => throw Down;

    public Task<UserProfileRow?> FindProfileAsync(Guid id, CancellationToken ct) => throw Down;

    public Task<UserPhotoRow?> FindPhotoAsync(Guid id, CancellationToken ct) => throw Down;

    public Task<bool> IsActiveAsync(Guid id, CancellationToken ct) => throw Down;

    public Task<bool> IsPendingAsync(Guid id, CancellationToken ct) => throw Down;

    public Task<User?> LockAsync(Guid id, CancellationToken ct) => throw Down;

    public Task<bool> TryActivateAsync(Guid id, DateTimeOffset now, CancellationToken ct) => throw Down;

    public void Add(User user) => throw Down;
}

internal sealed class UnavailableUserRoleRepository : IUserRoleRepository
{
    private static TimeoutException Down => new("user roles down");

    public Task<IReadOnlyList<Guid>> GetRoleIdsAsync(Guid userId, CancellationToken ct) => throw Down;

    public Task ReplaceAsync(Guid userId, IReadOnlyCollection<Guid> roleIds, CancellationToken ct) => throw Down;

    public Task AssignIfMissingAsync(Guid userId, string roleName, CancellationToken ct) => throw Down;

    public Task AssignToActiveUsersWithoutRolesAsync(Guid roleId, CancellationToken ct) => throw Down;

    public void Add(UserRole link) => throw Down;
}

internal sealed class FailingPolicyRepository(IRbacPolicyRepository inner, bool failVersion) : IRbacPolicyRepository
{
    public Task<long> GetVersionAsync(CancellationToken ct) =>
        failVersion ? throw new TimeoutException("policy down") : inner.GetVersionAsync(ct);

    public Task<long> LockVersionAsync(CancellationToken ct) => inner.LockVersionAsync(ct);

    public Task<long> IncrementVersionAsync(DateTimeOffset now, CancellationToken ct) => inner.IncrementVersionAsync(now, ct);

    public Task<RbacPolicySnapshot> LoadSnapshotAsync(CancellationToken ct) =>
        failVersion ? inner.LoadSnapshotAsync(ct) : throw new TimeoutException("policy down");

    public Task<bool> IsConfigurationEmptyAsync(CancellationToken ct) => inner.IsConfigurationEmptyAsync(ct);

    public Task<bool> AnyUserHasPermissionAsync(string permission, string action, CancellationToken ct) =>
        inner.AnyUserHasPermissionAsync(permission, action, ct);
}
