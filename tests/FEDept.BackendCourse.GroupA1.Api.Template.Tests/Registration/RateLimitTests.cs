using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Registration;

public sealed class RateLimitTests(RegistrationTestFactory factory) : IClassFixture<RegistrationTestFactory>
{
    [Fact]
    public async Task Register_ExceedingConfiguredLimit_ReturnsTooManyRequests()
    {
        using var app = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Registration:RegisterPermitPerMinute"] = "2",
                    ["Registration:ConfirmationEnabled"] = "false"
                })));
        Assert.Equal(2, app.Services.GetRequiredService<IOptions<RegistrationOptions>>().Value.RegisterPermitPerMinute);
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });

        using var first = await client.PostAsJsonAsync("/auth/register", new RegisterRequest($"first-{Guid.NewGuid():N}@example.com", "abc12345"));
        using var second = await client.PostAsJsonAsync("/auth/register", new RegisterRequest($"second-{Guid.NewGuid():N}@example.com", "abc12345"));
        using var third = await client.PostAsJsonAsync("/auth/register", new RegisterRequest($"third-{Guid.NewGuid():N}@example.com", "abc12345"));

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
        Assert.True(third.Headers.Contains("Retry-After"));
    }

    [Fact]
    public async Task Resend_ExceedingConfiguredLimit_ReturnsTooManyRequests()
    {
        using var app = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Registration:ResendPermitPerMinute"] = "2",
                    ["Registration:ConfirmationEnabled"] = "true",
                    ["Registration:HmacKey"] = "test-registration-key-at-least-32-bytes"
                })));
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });

        using var first = await client.PostAsJsonAsync("/auth/register/resend", new { email = "missing-1@example.com" });
        using var second = await client.PostAsJsonAsync("/auth/register/resend", new { email = "missing-2@example.com" });
        using var third = await client.PostAsJsonAsync("/auth/register/resend", new { email = "missing-3@example.com" });

        Assert.Equal(HttpStatusCode.NotFound, first.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, second.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
        Assert.True(third.Headers.Contains("Retry-After"));
    }

    [Fact]
    public async Task RegistrationEndpoints_HaveSeparateBuckets()
    {
        using var app = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Registration:RegisterPermitPerMinute"] = "2",
                    ["Registration:ResendPermitPerMinute"] = "2",
                    ["Registration:ConfirmPermitPerMinute"] = "2",
                    ["Registration:ConfirmationEnabled"] = "false"
                })));
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });

        for (var i = 0; i < 2; i++)
        {
            using var register = await client.PostAsJsonAsync("/auth/register", new RegisterRequest($"bucket-{Guid.NewGuid():N}@example.com", "abc12345"));
            Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        }

        using var resend = await client.PostAsJsonAsync("/auth/register/resend", new { email = "missing@example.com" });
        using var confirm = await client.PostAsJsonAsync("/auth/register/confirm", new { attemptId = Guid.NewGuid(), code = "123456" });

        Assert.Equal(HttpStatusCode.NotFound, resend.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, confirm.StatusCode);
    }

    [Fact]
    public async Task Confirm_ExceedingConfiguredLimit_ReturnsTooManyRequests()
    {
        using var app = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Registration:ConfirmPermitPerMinute"] = "2",
                    ["Registration:ConfirmationEnabled"] = "true",
                    ["Registration:HmacKey"] = "test-registration-key-at-least-32-bytes"
                })));
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });

        using var first = await client.PostAsJsonAsync("/auth/register/confirm", new { attemptId = Guid.NewGuid(), code = "123456" });
        using var second = await client.PostAsJsonAsync("/auth/register/confirm", new { attemptId = Guid.NewGuid(), code = "123456" });
        using var third = await client.PostAsJsonAsync("/auth/register/confirm", new { attemptId = Guid.NewGuid(), code = "123456" });

        Assert.Equal(HttpStatusCode.BadRequest, first.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
    }

    [Theory]
    [InlineData("Registration:RegisterPermitPerMinute")]
    [InlineData("Registration:ResendPermitPerMinute")]
    [InlineData("Registration:ConfirmPermitPerMinute")]
    public void ZeroPermitLimit_FailsOnStartup(string key)
    {
        using var app = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?> { [key] = "0" })));

        var exception = Record.Exception(() => app.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        }));

        Assert.NotNull(exception);
        Assert.Contains("PermitPerMinute", exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ConfirmationEnabled_WithoutHmacKey_FailsOnStartup()
    {
        using var app = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Registration:ConfirmationEnabled"] = "true",
                    ["Registration:HmacKey"] = ""
                })));

        var exception = Record.Exception(() => app.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        }));

        Assert.NotNull(exception);
        Assert.Contains("HmacKey", exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RegistrationEndpoints_AppearInOpenApiWithTheirResponseStatuses()
    {
        using var app = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Registration:RegisterPermitPerMinute"] = "2"
                })));
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        using var response = await client.GetAsync("/openapi/v1.json");
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        var paths = document.RootElement.GetProperty("paths");

        AssertResponseCodes(paths, "/auth/register", "201", "202", "400", "409", "429", "503");
        AssertResponseCodes(paths, "/auth/register/resend", "202", "400", "404", "429", "503");
        AssertResponseCodes(paths, "/auth/register/confirm", "200", "400", "429");
    }

    private static void AssertResponseCodes(JsonElement paths, string path, params string[] expected)
    {
        var responses = paths.GetProperty(path).GetProperty("post").GetProperty("responses");
        var actual = responses.EnumerateObject().Select(response => response.Name).ToHashSet(StringComparer.Ordinal);
        Assert.Subset(expected.ToHashSet(StringComparer.Ordinal), actual);
    }
}
