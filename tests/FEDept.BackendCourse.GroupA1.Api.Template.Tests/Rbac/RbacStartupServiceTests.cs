using FEDept.BackendCourse.GroupA1.Api.Template.Application.Audit;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Services;
using FEDept.BackendCourse.GroupA1.Api.Template.Authorization;
using FEDept.BackendCourse.GroupA1.Api.Template.Tests.Auth;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac;

public sealed class RbacStartupServiceTests
{
    [Fact]
    public async Task BootstrapError_LogsReasonAndErrorType_AndStillWarmsCache()
    {
        var logs = new CapturingLoggerProvider();
        using var loggerFactory = new LoggerFactory([logs]);
        var authorizer = new StubAuthorizer();
        await using var services = new ServiceCollection()
            .AddScoped<IRbacBootstrapService, FailingBootstrap>()
            .AddScoped<IRbacAuthorizer>(_ => authorizer)
            .BuildServiceProvider();
        var startup = new RbacStartupService(services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new RbacOptions()), new RbacAudit(loggerFactory.CreateLogger<RbacAudit>()));

        await startup.StartAsync(CancellationToken.None);

        Assert.Contains(logs.Messages, line => line.Contains(
            "RBAC audit EventName=BootstrapSkipped Reason=error ErrorType=TimeoutException", StringComparison.Ordinal));
        Assert.True(authorizer.Warmed);
    }

    private sealed class FailingBootstrap : IRbacBootstrapService
    {
        public Task<RbacBootstrapResult> BootstrapAsync(Guid? adminUserId, CancellationToken ct) =>
            throw new TimeoutException("db down");
    }

    private sealed class StubAuthorizer : IRbacAuthorizer
    {
        public bool Warmed { get; private set; }

        public Task<AccessDecision> AuthorizeAsync(Guid userId, string permission, string action, CancellationToken ct) =>
            Task.FromResult<AccessDecision>(new AccessDecision.Denied(0));

        public Task<bool> IsPolicyAvailableAsync(CancellationToken ct)
        {
            Warmed = true;
            return Task.FromResult(false);
        }
    }
}
