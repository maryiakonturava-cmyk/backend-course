using System.Net;
using FEDept.BackendCourse.GroupA1.Api.Template.Tests.Auth;
using FEDept.BackendCourse.GroupA1.Api.Template.Tests.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Xunit;
using static FEDept.BackendCourse.GroupA1.Api.Template.Tests.Users.UserProfileTestKit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Users;

public sealed class ProfileRateLimitTests(RegistrationTestFactory factory) : IClassFixture<RegistrationTestFactory>
{
    private const int SelfLimit = 3;
    private const int ForeignLimit = 2;

    // a fresh app per test, so every test starts with full budgets
    private WebApplicationFactory<Program> Limited(CapturingLoggerProvider? logs = null) =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["UserProfile:SelfReadPermitPerMinute"] = SelfLimit.ToString(),
                ["UserProfile:ForeignReadPermitPerMinute"] = ForeignLimit.ToString()
            }));
            if (logs is not null)
            {
                builder.ConfigureLogging(logging => logging.AddProvider(logs));
            }
        });

    private static async Task<HttpStatusCode[]> ReadAsync(HttpClient client, string path, string? cookie, int times)
    {
        var codes = new HttpStatusCode[times];
        for (var i = 0; i < times; i++)
        {
            using var response = await GetAsync(client, path, cookie);
            codes[i] = response.StatusCode;
        }

        return codes;
    }

    [Fact]
    public async Task Own_FourthProfileRead_Returns429WithRetryAfter()
    {
        var (id, cookie) = await CreateCallerAsync(factory, "read");
        using var app = Limited();
        using var client = AuthTestKit.CreateClient(app);

        Assert.All(await ReadAsync(client, $"/users/{id}", cookie, SelfLimit), code => Assert.Equal(HttpStatusCode.OK, code));
        using var limited = await GetAsync(client, $"/users/{id}", cookie);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.True(limited.Headers.RetryAfter is not null);
        Assert.Equal("too_many_requests", (await JsonAsync(limited)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Foreign_ThirdProfileRead_Returns429()
    {
        var (_, cookie) = await CreateCallerAsync(factory, "read", "read_any");
        var (target, _) = await CreateCallerAsync(factory);
        using var app = Limited();
        using var client = AuthTestKit.CreateClient(app);

        var codes = await ReadAsync(client, $"/users/{target}", cookie, ForeignLimit + 1);

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests], codes);
    }

    [Fact]
    public async Task ProfileBudgetUsedUp_PhotoStillAllowed_AndTheOtherWayRound()
    {
        var (id, cookie) = await CreateCallerAsync(factory, "read");
        var (other, otherCookie) = await CreateCallerAsync(factory, "read");
        using var app = Limited();
        using var client = AuthTestKit.CreateClient(app);

        await ReadAsync(client, $"/users/{id}", cookie, SelfLimit + 1);
        await ReadAsync(client, $"/users/{other}/photo", otherCookie, SelfLimit + 1);

        // no photo is stored, so an allowed photo read is a 404, not a 429
        Assert.Equal(HttpStatusCode.NotFound, (await ReadAsync(client, $"/users/{id}/photo", cookie, 1))[0]);
        Assert.Equal(HttpStatusCode.OK, (await ReadAsync(client, $"/users/{other}", otherCookie, 1))[0]);
    }

    [Fact]
    public async Task OwnBudgetUsedUp_ForeignStillAllowed()
    {
        var (id, cookie) = await CreateCallerAsync(factory, "read", "read_any");
        var (target, _) = await CreateCallerAsync(factory);
        using var app = Limited();
        using var client = AuthTestKit.CreateClient(app);

        Assert.Equal(HttpStatusCode.TooManyRequests, (await ReadAsync(client, $"/users/{id}", cookie, SelfLimit + 1))[^1]);

        Assert.Equal(HttpStatusCode.OK, (await ReadAsync(client, $"/users/{target}", cookie, 1))[0]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("access_token=not-a-token")]
    public async Task GuestRequests_AlwaysEndWith401_AndDoNotUseUpUserBudget(string? guestCookie)
    {
        var (id, cookie) = await CreateCallerAsync(factory, "read");
        using var app = Limited();
        using var client = AuthTestKit.CreateClient(app);

        // spec 6.7: a request without a valid session still ends with 401, even past every limit
        var guest = await ReadAsync(client, $"/users/{id}", guestCookie, SelfLimit + ForeignLimit + 1);
        var own = await ReadAsync(client, $"/users/{id}", cookie, SelfLimit);

        Assert.All(guest, code => Assert.Equal(HttpStatusCode.Unauthorized, code));
        Assert.All(own, code => Assert.Equal(HttpStatusCode.OK, code));
    }

    [Fact]
    public async Task RateLimited_IsAudited()
    {
        var (id, cookie) = await CreateCallerAsync(factory, "read");
        var logs = new CapturingLoggerProvider();
        using var app = Limited(logs);
        using var client = AuthTestKit.CreateClient(app);

        await ReadAsync(client, $"/users/{id}", cookie, SelfLimit + 1);

        var line = Assert.Single(AuditLines(logs), line => line.Contains("Result=rate_limited"));
        Assert.Contains($"Operation=profile Scope=self ActorUserId={id} TargetUserId=(null)", line);
    }
}
