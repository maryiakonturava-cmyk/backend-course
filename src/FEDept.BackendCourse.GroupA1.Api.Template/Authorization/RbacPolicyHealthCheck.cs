using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Services;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Authorization;

public sealed class RbacPolicyHealthCheck(IRbacAuthorizer authorizer, IRbacPolicyRepository policy, IOptions<RbacOptions> options)
    : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (!await authorizer.IsPolicyAvailableAsync(cancellationToken))
        {
            return new HealthCheckResult(context.Registration.FailureStatus, "The RBAC policy cannot be loaded.");
        }

        // bootstrap runs only at startup: an admin id with an empty catalog means it failed or was skipped; a restart retries it
        if (!string.IsNullOrWhiteSpace(options.Value.BootstrapAdminUserId) && await policy.IsConfigurationEmptyAsync(cancellationToken))
        {
            return new HealthCheckResult(context.Registration.FailureStatus, "RBAC bootstrap has not run; see the BootstrapSkipped log.");
        }

        return HealthCheckResult.Healthy();
    }
}
