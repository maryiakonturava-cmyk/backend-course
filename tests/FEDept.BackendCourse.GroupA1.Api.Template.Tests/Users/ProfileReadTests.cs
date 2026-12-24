using System.Net;
using System.Text.Json;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Services;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Repositories;
using FEDept.BackendCourse.GroupA1.Api.Template.Tests.Auth;
using FEDept.BackendCourse.GroupA1.Api.Template.Tests.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Xunit;
using static FEDept.BackendCourse.GroupA1.Api.Template.Tests.Users.UserProfileTestKit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Users;

public sealed class ProfileReadTests(RegistrationTestFactory factory) : IClassFixture<RegistrationTestFactory>
{
    private static readonly string[] ProfileFields = ["createdAt", "displayName", "email", "id", "photoUrl", "status", "updatedAt"];

    [Fact]
    public async Task Own_WithRead_Returns200WithExactlySevenFields()
    {
        var (id, cookie) = await CreateCallerAsync(factory, "read");
        var key = $"{Guid.NewGuid():N}.webp";
        await SetProfileAsync(factory.Services, id, "Ann Lee", key);
        using var client = factory.CreateClient();

        using var response = await GetAsync(client, $"/users/{id}", cookie);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var raw = await response.Content.ReadAsStringAsync();
        var body = JsonDocument.Parse(raw).RootElement;
        Assert.Equal(ProfileFields, body.EnumerateObject().Select(property => property.Name).Order());
        Assert.Equal(id.ToString("D"), body.GetProperty("id").GetString());
        Assert.Equal(await EmailAsync(factory.Services, id), body.GetProperty("email").GetString());
        Assert.Equal("Ann Lee", body.GetProperty("displayName").GetString());
        Assert.Equal("active", body.GetProperty("status").GetString());
        Assert.EndsWith("+00:00", body.GetProperty("createdAt").GetString());
        Assert.EndsWith("+00:00", body.GetProperty("updatedAt").GetString());
        Assert.DoesNotContain("passwordHash", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("photoKey", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(key, raw);
    }

    [Fact]
    public async Task Own_NoNameNoPhoto_KeepsNullFields()
    {
        var (id, cookie) = await CreateCallerAsync(factory, "read");
        using var client = factory.CreateClient();

        using var response = await GetAsync(client, $"/users/{id}", cookie);

        var body = await JsonAsync(response);
        Assert.Equal(ProfileFields, body.EnumerateObject().Select(property => property.Name).Order());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("displayName").ValueKind);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("photoUrl").ValueKind);
    }

    [Fact]
    public async Task Own_WithPhoto_PhotoUrlIsApiUrl()
    {
        var (id, cookie) = await CreateCallerAsync(factory, "read");
        await SetProfileAsync(factory.Services, id, null, $"{Guid.NewGuid():N}.webp");
        using var client = factory.CreateClient();

        using var response = await GetAsync(client, $"/users/{id}", cookie);

        Assert.Equal($"https://api.example.test/users/{id:D}/photo", (await JsonAsync(response)).GetProperty("photoUrl").GetString());
    }

    [Fact]
    public async Task Foreign_WithReadAndReadAny_Returns200SameFields()
    {
        var (_, cookie) = await CreateCallerAsync(factory, "read", "read_any");
        var (target, _) = await CreateCallerAsync(factory);
        using var client = factory.CreateClient();

        using var response = await GetAsync(client, $"/users/{target}", cookie);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await JsonAsync(response);
        Assert.Equal(ProfileFields, body.EnumerateObject().Select(property => property.Name).Order());
        Assert.Equal(target.ToString("D"), body.GetProperty("id").GetString());
    }

    [Theory]
    [InlineData("own")]
    [InlineData("foreign")]
    [InlineData("invented")]
    public async Task NoRead_Returns403(string target)
    {
        var (id, cookie) = await CreateCallerAsync(factory, "read_any");
        var (other, _) = await CreateCallerAsync(factory);
        var targetId = target switch { "own" => id, "foreign" => other, _ => Guid.NewGuid() };
        using var client = factory.CreateClient();

        using var response = await GetAsync(client, $"/users/{targetId}", cookie);

        await AuthorizationTestKit.AssertErrorAsync(response, HttpStatusCode.Forbidden, "permission_denied");
    }

    [Fact]
    public async Task ReadOnly_ForeignExistingAndInvented_SameBody403()
    {
        var (_, cookie) = await CreateCallerAsync(factory, "read");
        var (other, _) = await CreateCallerAsync(factory);
        using var client = factory.CreateClient();

        using var existing = await GetAsync(client, $"/users/{other}", cookie);
        using var invented = await GetAsync(client, $"/users/{Guid.NewGuid()}", cookie);

        await AuthorizationTestKit.AssertErrorAsync(existing, HttpStatusCode.Forbidden, "permission_denied");
        Assert.Equal(HttpStatusCode.Forbidden, invented.StatusCode);
        Assert.Equal(await existing.Content.ReadAsStringAsync(), await invented.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ReadOnly_OwnIdUppercase_Returns403()
    {
        var (id, cookie) = await CreateCallerAsync(factory, "read");
        using var client = factory.CreateClient();

        using var response = await GetAsync(client, $"/users/{id.ToString("D").ToUpperInvariant()}", cookie);

        await AuthorizationTestKit.AssertErrorAsync(response, HttpStatusCode.Forbidden, "permission_denied");
    }

    [Theory]
    [InlineData("invented-guid")]
    [InlineData("abc_1")]
    public async Task BothRights_UnknownId_Returns404(string target)
    {
        var (_, cookie) = await CreateCallerAsync(factory, "read", "read_any");
        using var client = factory.CreateClient();
        var id = target == "invented-guid" ? Guid.NewGuid().ToString() : target;

        using var response = await GetAsync(client, $"/users/{id}", cookie);

        await AuthorizationTestKit.AssertErrorAsync(response, HttpStatusCode.NotFound, "not_found");
    }

    public static TheoryData<string> MalformedIds => ["a%20b", "a%2Fb", "a%2e%2e", "a..b", "%C3%BC", new string('a', 129)];

    [Theory]
    [MemberData(nameof(MalformedIds))]
    public async Task MalformedId_WithRead_Returns400(string id)
    {
        var (_, cookie) = await CreateCallerAsync(factory, "read", "read_any");
        using var client = factory.CreateClient();

        using var response = await GetAsync(client, $"/users/{id}", cookie);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await JsonAsync(response)).TryGetProperty("errors", out _));
    }

    [Fact]
    public async Task DotSegmentId_NeverReachesTheProfileRoute()
    {
        // URL handling collapses /users/%2e%2e to / before routing, so no user route answers
        var (_, cookie) = await CreateCallerAsync(factory, "read", "read_any");
        using var client = factory.CreateClient();

        using var response = await GetAsync(client, "/users/%2e%2e", cookie);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(string.Empty, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task MalformedId_Guest_Returns401()
    {
        using var client = factory.CreateClient();

        using var response = await GetAsync(client, "/users/a%20b", null);

        await AuthorizationTestKit.AssertErrorAsync(response, HttpStatusCode.Unauthorized, "invalid_session");
    }

    [Fact]
    public async Task MalformedId_NoRead_Returns403()
    {
        var (_, cookie) = await CreateCallerAsync(factory);
        using var client = factory.CreateClient();

        using var response = await GetAsync(client, "/users/a%20b", cookie);

        await AuthorizationTestKit.AssertErrorAsync(response, HttpStatusCode.Forbidden, "permission_denied");
    }

    [Theory]
    [InlineData(UserStatus.Pending)]
    [InlineData(UserStatus.Active)]
    [InlineData(UserStatus.Blocked)]
    [InlineData(UserStatus.Deleting)]
    [InlineData(UserStatus.Deleted)]
    public async Task TargetInAnyStatus_IsVisible(UserStatus status)
    {
        var (_, cookie) = await CreateCallerAsync(factory, "read", "read_any");
        var target = await AuthTestKit.CreateUserAsync(factory.Services, AuthTestKit.NewEmail(), status);
        await SetProfileAsync(factory.Services, target, null, $"{Guid.NewGuid():N}.webp");
        using var client = factory.CreateClient();

        using var response = await GetAsync(client, $"/users/{target}", cookie);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await JsonAsync(response);
        Assert.Equal(status.ToString().ToLowerInvariant(), body.GetProperty("status").GetString());
        var hidden = status is UserStatus.Deleting or UserStatus.Deleted;
        Assert.Equal(hidden ? JsonValueKind.Null : JsonValueKind.String, body.GetProperty("photoUrl").ValueKind);
    }

    [Theory]
    [InlineData(UserStatus.Pending)]
    [InlineData(UserStatus.Blocked)]
    [InlineData(UserStatus.Deleting)]
    [InlineData(UserStatus.Deleted)]
    public async Task CallerNotActive_Returns401(UserStatus status)
    {
        var (id, cookie) = await CreateCallerAsync(factory, "read", "read_any");
        await AuthTestKit.SetStatusAsync(factory.Services, id, status);
        using var client = factory.CreateClient();

        using var response = await GetAsync(client, $"/users/{id}", cookie);

        await AuthorizationTestKit.AssertErrorAsync(response, HttpStatusCode.Unauthorized, "invalid_session");
    }

    [Fact]
    public async Task CallerDoesNotExist_Returns401()
    {
        var id = Guid.NewGuid();
        using var client = factory.CreateClient();

        using var response = await GetAsync(client, $"/users/{id}", factory.AccessCookie(id));

        await AuthorizationTestKit.AssertErrorAsync(response, HttpStatusCode.Unauthorized, "invalid_session");
    }

    [Fact]
    public async Task ReadAnyUnavailable_Returns503()
    {
        var (_, cookie) = await CreateCallerAsync(factory, "read", "read_any");
        var (target, _) = await CreateCallerAsync(factory);
        using var app = factory.WithTestServices(null, ReadAnyDown);
        using var client = AuthTestKit.CreateClient(app);

        using var response = await GetAsync(client, $"/users/{target}", cookie);

        await AuthorizationTestKit.AssertErrorAsync(response, HttpStatusCode.ServiceUnavailable, "authorization_unavailable");
    }

    [Fact]
    public async Task LookupDatabaseDown_Returns503()
    {
        var (id, cookie) = await CreateCallerAsync(factory, "read");
        using var app = factory.WithTestServices(null, services =>
        {
            services.RemoveAll<IUserRepository>();
            services.AddScoped<IUserRepository>(provider =>
                new LookupDownUserRepository(new UserRepository(provider.GetRequiredService<AppDbContext>())));
        });
        using var client = AuthTestKit.CreateClient(app);

        using var response = await GetAsync(client, $"/users/{id}", cookie);

        await AuthorizationTestKit.AssertErrorAsync(response, HttpStatusCode.ServiceUnavailable, "service_unavailable");
    }

    [Fact]
    public async Task Audit_LogsForeignReadsAndFailures_WithoutPersonalData()
    {
        var (readerId, readerCookie) = await CreateCallerAsync(factory, "read");
        var (adminId, adminCookie) = await CreateCallerAsync(factory, "read", "read_any");
        var (target, _) = await CreateCallerAsync(factory);
        await SetProfileAsync(factory.Services, target, "Secret Name", "secret-key.webp");
        var logs = new CapturingLoggerProvider();
        using var app = factory.WithLogs(logs);
        using var client = AuthTestKit.CreateClient(app);
        var invented = Guid.NewGuid();

        (await GetAsync(client, $"/users/{readerId}", readerCookie)).Dispose();
        (await GetAsync(client, $"/users/{target}", adminCookie)).Dispose();
        (await GetAsync(client, $"/users/{target}", readerCookie)).Dispose();
        (await GetAsync(client, $"/users/{invented}", adminCookie)).Dispose();
        using (var down = factory.WithTestServices(logs, ReadAnyDown))
        using (var downClient = AuthTestKit.CreateClient(down))
        {
            (await GetAsync(downClient, $"/users/{target}", adminCookie)).Dispose();
        }

        var lines = AuditLines(logs).ToList();
        Assert.DoesNotContain(lines, line => line.Contains($"ActorUserId={readerId} TargetUserId={readerId}"));
        Assert.Contains(lines, line => line.Contains("EventName=ProfileRead Operation=profile Scope=foreign")
            && line.Contains($"ActorUserId={adminId} TargetUserId={target} Result=success"));
        var denied = Assert.Single(lines, line => line.Contains($"ActorUserId={readerId}") && line.Contains("Result=denied Category=read_any"));
        Assert.DoesNotContain(target.ToString(), denied);
        Assert.Contains(lines, line => line.Contains($"TargetUserId={invented} Result=not_found"));
        Assert.Contains(lines, line => line.Contains($"ActorUserId={adminId}") && line.Contains("Result=unavailable Category=rbac"));
        var email = await EmailAsync(factory.Services, target);
        Assert.All(logs.Messages, line =>
        {
            Assert.DoesNotContain(email, line);
            Assert.DoesNotContain("Secret Name", line);
            Assert.DoesNotContain("secret-key", line);
            Assert.DoesNotContain("access_token=", line);
        });
    }

    [Fact]
    public void PublicApiBaseUrlNotHttps_FailsAtStart()
    {
        using var app = factory.WithSettings(new Dictionary<string, string?> { ["PUBLIC_API_BASE_URL"] = "http://api.example.test" });

        var exception = Assert.Throws<OptionsValidationException>(() => app.CreateClient());

        Assert.Contains("PUBLIC_API_BASE_URL", exception.Message);
    }

    private static void ReadAnyDown(IServiceCollection services)
    {
        services.RemoveAll<IRbacAuthorizer>();
        services.AddScoped<IRbacAuthorizer>(provider =>
            new ReadAnyDownAuthorizer(ActivatorUtilities.CreateInstance<RbacAuthorizer>(provider)));
    }
}
