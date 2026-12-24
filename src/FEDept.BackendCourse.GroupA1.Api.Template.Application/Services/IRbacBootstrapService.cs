using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Services;

public interface IRbacBootstrapService
{
    // creates the starting catalog once, only while the RBAC configuration is empty
    Task<RbacBootstrapResult> BootstrapAsync(Guid? adminUserId, CancellationToken ct);
}
