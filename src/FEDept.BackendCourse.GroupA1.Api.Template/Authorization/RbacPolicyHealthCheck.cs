using FEDept.BackendCourse.GroupA1.Api.Template.Application.Services;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Authorization;

public sealed class RbacPolicyHealthCheck(IRbacAuthorizer authorizer) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        await authorizer.IsPolicyAvailableAsync(cancellationToken)
            ? HealthCheckResult.Healthy()
            : new HealthCheckResult(context.Registration.FailureStatus, "The RBAC policy cannot be loaded.");
}
