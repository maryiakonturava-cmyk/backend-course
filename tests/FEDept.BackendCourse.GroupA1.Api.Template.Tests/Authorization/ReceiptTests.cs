using System.Net;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;
using FEDept.BackendCourse.GroupA1.Api.Template.Tests.Auth;
using FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac;
using Xunit;
using static FEDept.BackendCourse.GroupA1.Api.Template.Tests.Authorization.AuthorizationTestKit;
using static FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac.RbacTestKit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Authorization;

public sealed class ReceiptTests(RegistrationTestFactory factory) : IClassFixture<RegistrationTestFactory>
{
    private readonly CapturingLoggerProvider _logs = new();
    private readonly Guid _id = Guid.NewGuid();
    private readonly string _receipt = $"receipt-{Guid.NewGuid():N}";

    [Theory]
    [InlineData("both")]
    [InlineData("only")]
    public async Task Receipt_NoCookie_Runs(string route)
    {
        using var app = factory.WithLogs(_logs);
        using var client = AuthTestKit.CreateClient(app);

        using var response = await SendAsync(client, HttpMethod.Get, route, _receipt);

        AssertRan(response);
        Assert.NotEmpty(_logs.Messages);
        Assert.DoesNotContain(_logs.Messages, line => line.Contains(_receipt, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("both")]
    [InlineData("only")]
    public async Task Receipt_DamagedCookie_Runs(string route)
    {
        using var app = factory.WithTestControllers();
        using var client = AuthTestKit.CreateClient(app);

        using var response = await SendAsync(client, HttpMethod.Get, route, _receipt, "access_token=garbage");

        AssertRan(response);
    }

    [Fact]
    public async Task Receipt_UsersDown_Runs()
    {
        var user = await CreateUserWithRolesAsync(factory.Services, RbacCatalog.UserRole);
        using var app = factory.WithUsersDown();
        using var client = AuthTestKit.CreateClient(app);

        using var response = await SendAsync(client, HttpMethod.Get, "both", _receipt, factory.AccessCookie(user.Id));

        AssertRan(response);
    }

    [Fact]
    public async Task Receipt_ForeignOrigin_ReturnsCsrfRejected()
    {
        using var app = factory.WithTestControllers();
        using var client = AuthTestKit.CreateClient(app);

        using var response = await SendAsync(client, HttpMethod.Post, "both", _receipt, origin: ForeignOrigin);

        await AssertRefusedAsync(response, HttpStatusCode.Forbidden, "csrf_rejected");
    }

    [Fact]
    public async Task NoReceipt_WithPermission_Runs()
    {
        var user = await CreateUserWithRolesAsync(factory.Services, RbacCatalog.UserRole);
        using var app = factory.WithTestControllers();
        using var client = AuthTestKit.CreateClient(app);

        using var response = await SendAsync(client, HttpMethod.Get, "both", null, factory.AccessCookie(user.Id));

        AssertRan(response);
    }

    [Fact]
    public async Task NoReceipt_WithoutPermission_Returns403()
    {
        var user = await CreateUserWithRolesAsync(factory.Services);
        using var app = factory.WithTestControllers();
        using var client = AuthTestKit.CreateClient(app);

        using var response = await SendAsync(client, HttpMethod.Get, "both", null, factory.AccessCookie(user.Id));

        await AssertRefusedAsync(response, HttpStatusCode.Forbidden, "permission_denied");
    }

    [Theory]
    [InlineData("both", null)]
    [InlineData("only", null)]
    [InlineData("both", " ")]
    [InlineData("only", " ")]
    public async Task MissingOrBlankReceipt_Guest_Returns401(string route, string? receipt)
    {
        using var app = factory.WithTestControllers();
        using var client = AuthTestKit.CreateClient(app);

        using var response = await SendAsync(client, HttpMethod.Get, route, receipt);

        await AssertRefusedAsync(response, HttpStatusCode.Unauthorized, "invalid_session");
    }

    [Fact]
    public async Task ReceiptOnly_NoReceipt_Admin_Returns403()
    {
        var admin = await EnsureAdminAsync(factory.Services);
        using var app = factory.WithLogs(_logs);
        using var client = AuthTestKit.CreateClient(app);

        using var response = await SendAsync(client, HttpMethod.Get, "only", null, factory.AccessCookie(admin.Id));

        await AssertRefusedAsync(response, HttpStatusCode.Forbidden, "permission_denied");
        Assert.Contains(_logs.Messages, line =>
            line.Contains($"EventName=AccessRejected ActorUserId={admin.Id}", StringComparison.Ordinal)
            && line.Contains("Result=denied Category=permission_denied", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ReceiptOnUndeclaredRoute_IsIgnored()
    {
        using var app = factory.WithTestControllers();
        using var client = AuthTestKit.CreateClient(app);
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/test/rbac/users/{_id}");
        request.Headers.Add(ReceiptTestController.HeaderName, _receipt);

        using var response = await client.SendAsync(request);

        await AssertErrorAsync(response, HttpStatusCode.Unauthorized, "invalid_session");
        Assert.Equal(0, RbacProtectedTestController.CallsFor(_id));
    }

    private Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string route, string? receipt,
        string? cookie = null, string? origin = null)
    {
        var request = new HttpRequestMessage(method, $"/test/receipts/{_id}/{route}");
        if (receipt is not null)
        {
            request.Headers.TryAddWithoutValidation(ReceiptTestController.HeaderName, receipt);
        }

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

    private void AssertRan(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, ReceiptTestController.CallsFor(_id));
    }

    private async Task AssertRefusedAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        await AssertErrorAsync(response, status, code);
        Assert.Equal(0, ReceiptTestController.CallsFor(_id));
    }
}
