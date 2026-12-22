using FEDept.BackendCourse.GroupA1.Api.Template.Application.Audit;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Services;
using Microsoft.Extensions.Options;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Authorization;

// singleton hosted service: scoped services come from a scope it creates
public sealed class RbacStartupService(IServiceScopeFactory scopes, IOptions<RbacOptions> options, RbacAudit audit) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        Guid? adminUserId = Guid.TryParse(options.Value.BootstrapAdminUserId, out var id) ? id : null;
        await using var scope = scopes.CreateAsyncScope();
        try
        {
            await scope.ServiceProvider.GetRequiredService<IRbacBootstrapService>().BootstrapAsync(adminUserId, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // the app still starts; /health stays Unhealthy while the catalog is empty, so a restart retries it
            audit.BootstrapSkipped("error", exception.GetType().Name);
        }

        // warms the cache; a failure is reported by the health check and retried by the next request
        await scope.ServiceProvider.GetRequiredService<IRbacAuthorizer>().IsPolicyAvailableAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
