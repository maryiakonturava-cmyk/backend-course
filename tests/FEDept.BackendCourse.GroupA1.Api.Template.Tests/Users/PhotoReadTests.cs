using System.Net;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Storage;
using FEDept.BackendCourse.GroupA1.Api.Template.Tests.Auth;
using FEDept.BackendCourse.GroupA1.Api.Template.Tests.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;
using static FEDept.BackendCourse.GroupA1.Api.Template.Tests.Users.UserProfileTestKit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Users;

public sealed class PhotoReadTests(RegistrationTestFactory factory) : IClassFixture<RegistrationTestFactory>
{
    private static readonly byte[] Webp = [82, 73, 70, 70, 4, 0, 0, 0, 87, 69, 66, 80];

    private async Task<string> GivePhotoAsync(Guid userId)
    {
        var key = $"{Guid.NewGuid():N}.webp";
        WritePhoto(factory, key, Webp);
        await SetProfileAsync(factory.Services, userId, null, key);
        return key;
    }

    [Fact]
    public async Task Own_WithPhoto_ReturnsBytesAndHeaders()
    {
        var (id, cookie) = await CreateCallerAsync(factory, "read");
        await GivePhotoAsync(id);
        using var client = factory.CreateClient();

        using var response = await GetAsync(client, $"/users/{id}/photo", cookie);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(Webp, await response.Content.ReadAsByteArrayAsync());
        Assert.Equal("image/webp", response.Content.Headers.ContentType?.ToString());
        Assert.Equal(["nosniff"], response.Headers.GetValues("X-Content-Type-Options"));
        // raw text: the parsed CacheControl value reorders its parts
        Assert.Equal("private, max-age=300", response.Headers.NonValidated["Cache-Control"].ToString());
        Assert.Equal(["Cookie"], response.Headers.Vary);
        Assert.Null(response.Content.Headers.ContentDisposition);
        Assert.Null(response.Headers.ETag);
        Assert.DoesNotContain(response.Headers, header => header.Key.StartsWith("x-amz-", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Foreign_WithReadAndReadAny_ReturnsPhoto()
    {
        var (_, cookie) = await CreateCallerAsync(factory, "read", "read_any");
        var (target, _) = await CreateCallerAsync(factory);
        await GivePhotoAsync(target);
        using var client = factory.CreateClient();

        using var response = await GetAsync(client, $"/users/{target}/photo", cookie);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(Webp, await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task ReadOnly_Foreign_Returns403SameBodyAsInvented()
    {
        var (_, cookie) = await CreateCallerAsync(factory, "read");
        var (target, _) = await CreateCallerAsync(factory);
        await GivePhotoAsync(target);
        using var client = factory.CreateClient();

        using var existing = await GetAsync(client, $"/users/{target}/photo", cookie);
        using var invented = await GetAsync(client, $"/users/{Guid.NewGuid()}/photo", cookie);

        await AuthorizationTestKit.AssertErrorAsync(existing, HttpStatusCode.Forbidden, "permission_denied");
        Assert.Equal(await existing.Content.ReadAsStringAsync(), await invented.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task NoRead_Own_Returns403()
    {
        var (id, cookie) = await CreateCallerAsync(factory);
        await GivePhotoAsync(id);
        using var client = factory.CreateClient();

        using var response = await GetAsync(client, $"/users/{id}/photo", cookie);

        await AuthorizationTestKit.AssertErrorAsync(response, HttpStatusCode.Forbidden, "permission_denied");
    }

    [Fact]
    public async Task NoKey_Returns404()
    {
        var (id, cookie) = await CreateCallerAsync(factory, "read");
        using var client = factory.CreateClient();

        using var response = await GetAsync(client, $"/users/{id}/photo", cookie);

        await AuthorizationTestKit.AssertErrorAsync(response, HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task InventedUser_Returns404()
    {
        var (_, cookie) = await CreateCallerAsync(factory, "read", "read_any");
        using var client = factory.CreateClient();

        using var response = await GetAsync(client, $"/users/{Guid.NewGuid()}/photo", cookie);

        await AuthorizationTestKit.AssertErrorAsync(response, HttpStatusCode.NotFound, "not_found");
    }

    [Theory]
    [InlineData(UserStatus.Deleting)]
    [InlineData(UserStatus.Deleted)]
    public async Task DeletingOrDeleted_Returns404WithoutStorage(UserStatus status)
    {
        var (_, cookie) = await CreateCallerAsync(factory, "read", "read_any");
        var target = await AuthTestKit.CreateUserAsync(factory.Services, AuthTestKit.NewEmail(), status);
        // the file is there: a 404 proves storage was never asked
        await GivePhotoAsync(target);
        using var client = factory.CreateClient();

        using var response = await GetAsync(client, $"/users/{target}/photo", cookie);

        await AuthorizationTestKit.AssertErrorAsync(response, HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task KeyWithoutObject_Returns503AndInconsistentEvent()
    {
        var (id, cookie) = await CreateCallerAsync(factory, "read");
        await SetProfileAsync(factory.Services, id, null, $"{Guid.NewGuid():N}.webp");
        var logs = new CapturingLoggerProvider();
        using var app = factory.WithLogs(logs);
        using var client = AuthTestKit.CreateClient(app);

        using var response = await GetAsync(client, $"/users/{id}/photo", cookie);

        await AuthorizationTestKit.AssertErrorAsync(response, HttpStatusCode.ServiceUnavailable, "service_unavailable");
        Assert.Contains(AuditLines(logs), line => line.Contains("Operation=photo Scope=self")
            && line.Contains($"TargetUserId={id} Result=inconsistent Category=photo_object_missing"));
    }

    [Fact]
    public async Task StorageUnavailable_Returns503()
    {
        var (id, cookie) = await CreateCallerAsync(factory, "read");
        await GivePhotoAsync(id);
        var logs = new CapturingLoggerProvider();
        using var app = factory.WithTestServices(logs, services =>
        {
            services.RemoveAll<IPhotoStorage>();
            services.AddSingleton<IPhotoStorage, UnavailablePhotoStorage>();
        });
        using var client = AuthTestKit.CreateClient(app);

        using var response = await GetAsync(client, $"/users/{id}/photo", cookie);

        await AuthorizationTestKit.AssertErrorAsync(response, HttpStatusCode.ServiceUnavailable, "service_unavailable");
        Assert.Contains(AuditLines(logs), line => line.Contains($"TargetUserId={id} Result=unavailable Category=storage"));
    }

    [Fact]
    public async Task MalformedId_WithRead_Returns400()
    {
        var (_, cookie) = await CreateCallerAsync(factory, "read");
        using var client = factory.CreateClient();

        using var response = await GetAsync(client, "/users/a%20b/photo", cookie);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Audit_ForeignPhotoSuccess_IsLogged_NoKeyInLogs()
    {
        var (adminId, cookie) = await CreateCallerAsync(factory, "read", "read_any");
        var (target, _) = await CreateCallerAsync(factory);
        var key = await GivePhotoAsync(target);
        var logs = new CapturingLoggerProvider();
        using var app = factory.WithLogs(logs);
        using var client = AuthTestKit.CreateClient(app);

        (await GetAsync(client, $"/users/{target}/photo", cookie)).Dispose();

        Assert.Contains(AuditLines(logs), line => line.Contains("EventName=ProfileRead Operation=photo Scope=foreign")
            && line.Contains($"ActorUserId={adminId} TargetUserId={target} Result=success"));
        Assert.All(logs.Messages, line => Assert.DoesNotContain(key, line));
    }
}

internal sealed class UnavailablePhotoStorage : IPhotoStorage
{
    public Task<PhotoObjectRead> ReadAsync(string key, CancellationToken ct) =>
        Task.FromResult<PhotoObjectRead>(new PhotoObjectRead.Unavailable());
}
