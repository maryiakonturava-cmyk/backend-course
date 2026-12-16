using FEDept.BackendCourse.GroupA1.Api.Template.Application.Audit;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Authorization;

// reports the endpoints that RouteDeclarationMiddleware refuses: once in the log, and in /health
public sealed class RouteDeclarationCheck(EndpointDataSource endpoints, RbacAudit audit) : IHealthCheck, IHostedLifecycleService
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        Task.FromResult(endpoints.Endpoints.Any(endpoint => RouteAccess.FindError(endpoint) is not null)
            ? new HealthCheckResult(context.Registration.FailureStatus, "A route has no valid access declaration.")
            : HealthCheckResult.Healthy());

    // not StartAsync: the route list is empty until the web server has started
    public Task StartedAsync(CancellationToken cancellationToken)
    {
        foreach (var endpoint in endpoints.Endpoints)
        {
            if (RouteAccess.FindError(endpoint) is { } reason)
            {
                audit.RouteDeclarationInvalid(endpoint.DisplayName, reason);
            }
        }

        return Task.CompletedTask;
    }

    public Task StartingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
