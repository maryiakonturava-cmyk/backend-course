using System.Net;
using System.Reflection;
using FEDept.BackendCourse.GroupA1.Api.Template.Tests.Auth;
using FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static FEDept.BackendCourse.GroupA1.Api.Template.Tests.Authorization.AuthorizationTestKit;
using static FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac.RbacTestKit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Authorization;

public sealed class RouteDeclarationTests(RegistrationTestFactory factory) : IClassFixture<RegistrationTestFactory>
{
    private readonly CapturingLoggerProvider _logs = new();

    [Theory]
    [InlineData("/test/undeclared/none")]
    [InlineData("/test/undeclared/authorize-only")]
    public async Task InvalidRoute_Returns503EvenForAdmin_HandlerNotCalled(string path)
    {
        var admin = await EnsureAdminAsync(factory.Services);
        using var app = WithUndeclaredRoutes();
        using var client = AuthTestKit.CreateClient(app);

        using var response = await SendAsync(client, HttpMethod.Get, path, factory.AccessCookie(admin.Id));

        await AssertErrorAsync(response, HttpStatusCode.ServiceUnavailable, "authorization_unavailable");
        Assert.Equal(0, UndeclaredRoutesController.Calls);
        Assert.Contains(_logs.Messages, line => line.Contains("EventName=DependencyUnavailable", StringComparison.Ordinal)
            && line.Contains("Category=route_configuration", StringComparison.Ordinal));
    }

    [Fact]
    public async Task InvalidRoute_Guest_Returns503Not401()
    {
        using var app = WithUndeclaredRoutes();
        using var client = AuthTestKit.CreateClient(app);

        using var response = await client.GetAsync("/test/undeclared/authorize-only");

        await AssertErrorAsync(response, HttpStatusCode.ServiceUnavailable, "authorization_unavailable");
    }

    [Fact]
    public async Task InvalidRoute_FailsHealth_IsLoggedAtStartup_OtherRoutesWork()
    {
        var admin = await EnsureAdminAsync(factory.Services);
        using var app = WithUndeclaredRoutes();
        using var client = AuthTestKit.CreateClient(app);

        using var health = await client.GetAsync("/health");
        using var valid = await SendAsync(client, HttpMethod.Get, "/admin/rbac/roles", factory.AccessCookie(admin.Id));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, health.StatusCode);
        Assert.Equal("Unhealthy", await health.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        var invalid = _logs.Messages.Where(line => line.Contains("EventName=RouteDeclarationInvalid", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, invalid.Count);
        Assert.All(invalid, line => Assert.Contains("UndeclaredRoutesController", line, StringComparison.Ordinal));
    }

    [Fact]
    public async Task UnknownUrl_Returns404_WrongMethod_Returns405()
    {
        using var client = AuthTestKit.CreateClient(factory);

        using var unknown = await client.GetAsync("/no-such-route");
        using var wrongMethod = await client.GetAsync("/auth/login");

        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, wrongMethod.StatusCode);
    }

    private WebApplicationFactory<Program> WithUndeclaredRoutes() =>
        factory.WithTestServices(_logs, services => services.AddControllers()
            .ConfigureApplicationPartManager(manager => manager.FeatureProviders.Add(new UndeclaredRoutesProvider())));

    private sealed class UndeclaredRoutesProvider : IApplicationFeatureProvider<ControllerFeature>
    {
        public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature) =>
            feature.Controllers.Add(typeof(UndeclaredRoutesController).GetTypeInfo());
    }
}

// internal on purpose: MVC does not discover it, so other test apps stay healthy
[Route("test/undeclared")]
internal sealed class UndeclaredRoutesController : ControllerBase
{
    private static int _calls;

    public static int Calls => _calls;

    [HttpGet("none")]
    public IActionResult None() => Called();

    [HttpGet("authorize-only")]
    [Authorize]
    public IActionResult AuthorizeOnly() => Called();

    private OkResult Called()
    {
        Interlocked.Increment(ref _calls);
        return Ok();
    }
}
