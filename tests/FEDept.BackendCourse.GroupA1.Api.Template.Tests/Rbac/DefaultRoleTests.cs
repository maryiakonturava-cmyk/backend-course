using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Email;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence;
using FEDept.BackendCourse.GroupA1.Api.Template.Tests.Auth;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;
using static FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac.RbacTestKit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac;

public sealed class DefaultRoleTests : IClassFixture<RegistrationTestFactory>, IDisposable
{
    private readonly RegistrationTestFactory _factory;
    private readonly CapturingEmailSender _emailSender = new();
    private readonly WebApplicationFactory<Program> _app;
    private readonly HttpClient _client;

    public DefaultRoleTests(RegistrationTestFactory factory)
    {
        _factory = factory;
        _app = WithRegistration(factory, confirmationEnabled: true, _emailSender);
        _client = AuthTestKit.CreateClient(_app);
    }

    public void Dispose()
    {
        _client.Dispose();
        _app.Dispose();
    }

    [Fact]
    public async Task OtpConfirmation_AssignsUserRole()
    {
        await EnsureAdminAsync(_app.Services);
        var email = AuthTestKit.NewEmail();

        var userId = await RegisterAndConfirmAsync(_client, _emailSender, email);

        Assert.Equal([RbacCatalog.UserRole], await RoleNamesAsync(_app.Services, userId));
    }

    [Fact]
    public async Task PendingUser_HasNoRole()
    {
        await EnsureAdminAsync(_app.Services);
        var email = AuthTestKit.NewEmail();

        using var registration = await RegisterAsync(_client, email);

        Assert.Equal(HttpStatusCode.Accepted, registration.StatusCode);
        var user = await FindUserAsync(_app.Services, email);
        Assert.Equal(UserStatus.Pending, user.Status);
        Assert.Empty(await RoleNamesAsync(_app.Services, user.Id));
    }

    [Fact]
    public async Task RegistrationWithConfirmationDisabled_AssignsUserRole()
    {
        await EnsureAdminAsync(_app.Services);
        using var app = WithRegistration(_factory, confirmationEnabled: false, new CapturingEmailSender());
        using var client = AuthTestKit.CreateClient(app);
        var email = AuthTestKit.NewEmail();

        using var registration = await RegisterAsync(client, email);

        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
        var userId = (await registration.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        Assert.Equal([RbacCatalog.UserRole], await RoleNamesAsync(app.Services, userId));
    }

    [Fact]
    public async Task Activation_WithoutUserRole_StillSucceeds()
    {
        // a fresh database: no bootstrap ran, so the user role does not exist
        var factory = new RegistrationTestFactory();
        await factory.InitializeAsync();
        try
        {
            var sender = new CapturingEmailSender();
            using var app = WithRegistration(factory, confirmationEnabled: true, sender);
            using var client = AuthTestKit.CreateClient(app);
            var email = AuthTestKit.NewEmail();

            var userId = await RegisterAndConfirmAsync(client, sender, email);

            Assert.Equal(UserStatus.Active, (await FindUserAsync(app.Services, email)).Status);
            Assert.Empty(await RoleNamesAsync(app.Services, userId));
        }
        finally
        {
            await ((IAsyncLifetime)factory).DisposeAsync();
        }
    }

    [Fact]
    public async Task ActivatedUser_CanReadOwnProfileEndpoint()
    {
        await EnsureAdminAsync(_app.Services);
        var email = AuthTestKit.NewEmail();
        var userId = await RegisterAndConfirmAsync(_client, _emailSender, email);
        var cookie = await AccessCookieAsync(_client, email);

        using var response = await SendAsync(_client, HttpMethod.Get, $"/test/rbac/users/{userId}", cookie);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // registration with a captured email sender and the RBAC test controller; limits raised so tests never hit them
    private static WebApplicationFactory<Program> WithRegistration(RegistrationTestFactory factory, bool confirmationEnabled,
        CapturingEmailSender sender) =>
        factory.WithSettings(
            new Dictionary<string, string?>
            {
                ["Registration:ConfirmationEnabled"] = confirmationEnabled ? "true" : "false",
                ["Registration:RegisterPermitPerMinute"] = "1000",
                ["Registration:ConfirmPermitPerMinute"] = "1000"
            },
            services =>
            {
                services.RemoveAll<IEmailSender>();
                services.AddSingleton<IEmailSender>(sender);
                services.AddControllers().AddApplicationPart(typeof(RbacProtectedTestController).Assembly);
            });

    private static Task<HttpResponseMessage> RegisterAsync(HttpClient client, string email) =>
        client.PostAsJsonAsync("/auth/register", new { email, password = AuthTestKit.Password });

    private static async Task<Guid> RegisterAndConfirmAsync(HttpClient client, CapturingEmailSender sender, string email)
    {
        using var registration = await RegisterAsync(client, email);
        Assert.Equal(HttpStatusCode.Accepted, registration.StatusCode);
        var attemptId = (await registration.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("attemptId").GetGuid();

        using var confirmation = await client.PostAsJsonAsync("/auth/register/confirm",
            new { attemptId, code = sender.Codes[email] });

        Assert.Equal(HttpStatusCode.OK, confirmation.StatusCode);
        return (await confirmation.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static async Task<User> FindUserAsync(IServiceProvider services, string email)
    {
        using var scope = services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.AsNoTracking().SingleAsync(user => user.Email == email);
    }

    private static async Task<List<string>> RoleNamesAsync(IServiceProvider services, Guid userId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await (
            from link in db.UserRoles
            join role in db.Roles on link.RoleId equals role.Id
            where link.UserId == userId
            select role.Name).ToListAsync();
    }

    private sealed class CapturingEmailSender : IEmailSender
    {
        public ConcurrentDictionary<string, string> Codes { get; } = new(StringComparer.Ordinal);

        public Task SendOtpAsync(string email, string code, CancellationToken ct)
        {
            Codes[email] = code;
            return Task.CompletedTask;
        }

        public Task SendMagicLinkAsync(string email, string link, CancellationToken ct) => Task.CompletedTask;
    }
}
