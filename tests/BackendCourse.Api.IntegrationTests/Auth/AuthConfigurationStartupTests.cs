using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Api.IntegrationTests.Auth;

public sealed class AuthConfigurationStartupTests(RegistrationTestFactory factory) : IClassFixture<RegistrationTestFactory>
{
    [Fact]
    public void Startup_WithShortKey_Fails()
    {
        using var app = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Jwt:RefreshSecret"] = "too-short"
                })));

        var exception = Record.Exception(() => app.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        }));

        Assert.NotNull(exception);
        Assert.Contains("Jwt:RefreshSecret", exception.ToString(), StringComparison.Ordinal);
    }
}
