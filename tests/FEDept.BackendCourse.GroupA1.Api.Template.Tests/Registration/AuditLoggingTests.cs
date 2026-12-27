using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Audit;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Email;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Services;
using FEDept.BackendCourse.GroupA1.Api.Template.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Registration;

public sealed class AuditLoggingTests(RegistrationTestFactory factory) : IClassFixture<RegistrationTestFactory>
{
    private const string Password = "audit-secret-password-84";
    private const string HmacKey = "audit-test-registration-hmac-key-0001";

    [Fact]
    public async Task RegistrationCodeSendAndConfirm_LogOutcomesWithoutSecrets()
    {
        var provider = new CapturingLoggerProvider();
        var emailSender = new CapturingEmailSender();
        using var app = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Registration:ConfirmationEnabled"] = "true",
                    ["Registration:HmacKey"] = HmacKey
                }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IEmailSender>();
                services.AddSingleton<IEmailSender>(emailSender);
            });
            builder.ConfigureLogging(logging =>
            {
                logging.ClearProviders();
                logging.AddProvider(provider);
            });
        });
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });

        const string takenEmail = "audit-taken@example.com";
        using var created = await client.PostAsJsonAsync("/auth/register", new RegisterRequest(takenEmail, Password));
        using var duplicate = await client.PostAsJsonAsync("/auth/register", new RegisterRequest(takenEmail, Password));
        using var pending = await client.PostAsJsonAsync("/auth/register", new RegisterRequest("audit-confirm@example.com", Password));
        var pendingBody = await pending.Content.ReadFromJsonAsync<ConfirmationRequiredResponse>();
        Assert.NotNull(pendingBody);
        var code = emailSender.Messages.Last().Code;
        using var badConfirm = await client.PostAsJsonAsync("/auth/register/confirm", new ConfirmRequest(pendingBody.AttemptId, code == "000000" ? "111111" : "000000"));
        using var goodConfirm = await client.PostAsJsonAsync("/auth/register/confirm", new ConfirmRequest(pendingBody.AttemptId, code));

        var logs = provider.Messages.ToArray();
        // В логе регистрации ожидаем HMAC-отпечаток адреса (тот же, что считает AuthAudit), а не сам адрес.
        string Ref(string address) => app.Services.GetRequiredService<AuthAudit>().EmailRef(address);
        Assert.Equal(HttpStatusCode.Accepted, created.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, pending.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badConfirm.StatusCode);
        Assert.Equal(HttpStatusCode.OK, goodConfirm.StatusCode);
        Assert.Contains(logs, log => log.Contains("RegistrationAttempt", StringComparison.Ordinal)
            && log.Contains(Ref("audit-taken@example.com"), StringComparison.Ordinal)
            && log.Contains("success", StringComparison.Ordinal));
        Assert.Contains(logs, log => log.Contains("RegistrationAttempt", StringComparison.Ordinal)
            && log.Contains(Ref("audit-taken@example.com"), StringComparison.Ordinal)
            && log.Contains("failure", StringComparison.Ordinal));
        Assert.Contains(logs, log => log.Contains("RegistrationCodeSent", StringComparison.Ordinal)
            && log.Contains(Ref("audit-confirm@example.com"), StringComparison.Ordinal)
            && log.Contains("success", StringComparison.Ordinal));
        Assert.Contains(logs, log => log.Contains("RegistrationConfirm", StringComparison.Ordinal)
            && log.Contains(Ref("audit-confirm@example.com"), StringComparison.Ordinal)
            && log.Contains("failure", StringComparison.Ordinal));
        Assert.Contains(logs, log => log.Contains("RegistrationConfirm", StringComparison.Ordinal)
            && log.Contains(Ref("audit-confirm@example.com"), StringComparison.Ordinal)
            && log.Contains("success", StringComparison.Ordinal));
        Assert.All(logs, log =>
        {
            Assert.DoesNotContain(Password, log, StringComparison.Ordinal);
            Assert.DoesNotContain(code, log, StringComparison.Ordinal);
            Assert.DoesNotContain(HmacKey, log, StringComparison.Ordinal);
            // Открытый email не должен попадать ни в одну строку лога.
            Assert.DoesNotContain("@example.com", log, StringComparison.Ordinal);
            Assert.DoesNotContain("password_hash", log, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("secret_hash", log, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public async Task MagicLinkSendAndConfirm_LogMethodWithoutTokenOrLink()
    {
        var provider = new CapturingLoggerProvider();
        var emailSender = new CapturingEmailSender();
        using var app = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Registration:ConfirmationEnabled"] = "true",
                    ["Registration:ConfirmationMethod"] = "MagicLink",
                    ["Registration:MagicLinkBaseUrl"] = "http://localhost:3000/register/confirm",
                    ["Registration:HmacKey"] = HmacKey
                }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IEmailSender>();
                services.AddSingleton<IEmailSender>(emailSender);
            });
            builder.ConfigureLogging(logging =>
            {
                logging.ClearProviders();
                logging.AddProvider(provider);
            });
        });
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });

        const string email = "audit-magic-link@example.com";
        using var pending = await client.PostAsJsonAsync("/auth/register", new RegisterRequest(email, Password));
        var link = emailSender.Links.Single(item => item.Email == email).Link;
        var token = link[(link.IndexOf("token=", StringComparison.Ordinal) + "token=".Length)..];
        using var confirm = await client.PostAsJsonAsync("/auth/register/confirm", new { token });

        var logs = provider.Messages.ToArray();
        // В логе регистрации ожидаем HMAC-отпечаток адреса (тот же, что считает AuthAudit), а не сам адрес.
        string Ref(string address) => app.Services.GetRequiredService<AuthAudit>().EmailRef(address);
        Assert.Equal(HttpStatusCode.Accepted, pending.StatusCode);
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);
        Assert.Contains(logs, log => log.Contains("RegistrationCodeSent", StringComparison.Ordinal)
            && log.Contains(Ref(email), StringComparison.Ordinal)
            && log.Contains("Method=magic_link", StringComparison.Ordinal)
            && log.Contains("success", StringComparison.Ordinal));
        Assert.Contains(logs, log => log.Contains("RegistrationConfirm", StringComparison.Ordinal)
            && log.Contains(Ref(email), StringComparison.Ordinal)
            && log.Contains("success", StringComparison.Ordinal));
        Assert.All(logs, log =>
        {
            Assert.DoesNotContain(token, log, StringComparison.Ordinal);
            Assert.DoesNotContain(link, log, StringComparison.Ordinal);
            Assert.DoesNotContain(Password, log, StringComparison.Ordinal);
            Assert.DoesNotContain(HmacKey, log, StringComparison.Ordinal);
            // Открытый email не должен попадать ни в одну строку лога.
            Assert.DoesNotContain("@example.com", log, StringComparison.Ordinal);
        });
    }

    private sealed class CapturingEmailSender : IEmailSender
    {
        public ConcurrentQueue<(string Email, string Code)> Messages { get; } = new();

        public ConcurrentQueue<(string Email, string Link)> Links { get; } = new();

        public Task SendOtpAsync(string email, string code, CancellationToken ct)
        {
            Messages.Enqueue((email, code));
            return Task.CompletedTask;
        }

        public Task SendMagicLinkAsync(string email, string link, CancellationToken ct)
        {
            Links.Enqueue((email, link));
            return Task.CompletedTask;
        }
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        public ConcurrentQueue<string> Messages { get; } = new();

        public ILogger CreateLogger(string categoryName) =>
            new CapturingLogger(Messages, categoryName == typeof(RegistrationService).FullName);

        public void Dispose() { }
    }

    private sealed class CapturingLogger(ConcurrentQueue<string> messages, bool enabled) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => enabled;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => messages.Enqueue(formatter(state, exception));
    }
}
