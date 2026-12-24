using FEDept.BackendCourse.GroupA1.Api.Template.Application.Audit;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Services;
using FEDept.BackendCourse.GroupA1.Api.Template.Authorization;
using FEDept.BackendCourse.GroupA1.Api.Template.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Controllers;

[ApiController]
[Route("admin/rbac")]
[RequirePermission(RbacCatalog.RbacPermission, RbacCatalog.ManageAction)]
[ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status503ServiceUnavailable)]
public sealed class RbacAdminController(IRbacAdminService service, RbacAudit audit) : ControllerBase, IActionFilter
{
    // authorization already required a valid access cookie, so sub is a GUID here
    private Guid Actor => Guid.Parse(User.FindFirst("sub")!.Value);

    [HttpGet("roles")]
    [ProducesResponseType(typeof(IReadOnlyList<RoleDetails>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ListRoles(CancellationToken ct) => Ok(await service.ListRolesAsync(ct));

    [HttpPost("roles")]
    [ProducesResponseType(typeof(RoleDetails), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateRole(RoleRequest request, CancellationToken ct) =>
        Map(await service.CreateRoleAsync(Actor, request.Name!, request.Description, ct),
            role => StatusCode(StatusCodes.Status201Created, role));

    [HttpPut("roles/{roleId}")]
    [ProducesResponseType(typeof(RoleDetails), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ReplaceRole(Guid roleId, RoleRequest request, CancellationToken ct) =>
        Map(await service.ReplaceRoleAsync(Actor, roleId, request.Name!, request.Description, ct), Ok);

    [HttpDelete("roles/{roleId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteRole(Guid roleId, CancellationToken ct) =>
        Map(await service.DeleteRoleAsync(Actor, roleId, ct), _ => NoContent());

    [HttpGet("permissions")]
    [ProducesResponseType(typeof(IReadOnlyList<PermissionDetails>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ListPermissions(CancellationToken ct) => Ok(await service.ListPermissionsAsync(ct));

    [HttpPost("permissions")]
    [ProducesResponseType(typeof(PermissionDetails), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreatePermission(PermissionRequest request, CancellationToken ct) =>
        Map(await service.CreatePermissionAsync(Actor, request.Name!, request.Description, request.Actions!, ct),
            permission => StatusCode(StatusCodes.Status201Created, permission));

    [HttpPut("permissions/{permissionId}")]
    [ProducesResponseType(typeof(PermissionDetails), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ReplacePermission(Guid permissionId, PermissionRequest request, CancellationToken ct) =>
        Map(await service.ReplacePermissionAsync(Actor, permissionId, request.Name!, request.Description, request.Actions!, ct), Ok);

    [HttpDelete("permissions/{permissionId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeletePermission(Guid permissionId, CancellationToken ct) =>
        Map(await service.DeletePermissionAsync(Actor, permissionId, ct), _ => NoContent());

    [HttpGet("grants")]
    [ProducesResponseType(typeof(IReadOnlyList<GrantDetails>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ListGrants(CancellationToken ct) => Ok(await service.ListGrantsAsync(ct));

    [HttpPost("grants")]
    [ProducesResponseType(typeof(GrantDetails), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateGrant(GrantRequest request, CancellationToken ct) =>
        Map(await service.CreateGrantAsync(Actor, request.RoleId!.Value, request.PermissionId!.Value, request.Actions, ct),
            grant => StatusCode(StatusCodes.Status201Created, grant));

    [HttpPut("grants/{grantId}")]
    [ProducesResponseType(typeof(GrantDetails), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ReplaceGrant(Guid grantId, GrantRequest request, CancellationToken ct) =>
        Map(await service.ReplaceGrantAsync(Actor, grantId, request.RoleId!.Value, request.PermissionId!.Value, request.Actions, ct), Ok);

    [HttpDelete("grants/{grantId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteGrant(Guid grantId, CancellationToken ct) =>
        Map(await service.DeleteGrantAsync(Actor, grantId, ct), _ => NoContent());

    [HttpGet("users/{userId}/roles")]
    [ProducesResponseType(typeof(UserRolesDetails), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetUserRoles(Guid userId, CancellationToken ct) =>
        Map(await service.GetUserRolesAsync(Actor, userId, ct), Ok);

    [HttpPut("users/{userId}/roles")]
    [ProducesResponseType(typeof(UserRolesDetails), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ReplaceUserRoles(Guid userId, UserRolesRequest request, CancellationToken ct) =>
        Map(await service.ReplaceUserRolesAsync(Actor, userId, request.RoleIds!, ct), Ok);

    // runs before the [ApiController] filter that turns an invalid model into a 400
    [NonAction]
    public void OnActionExecuting(ActionExecutingContext context)
    {
        if (!context.ModelState.IsValid)
        {
            audit.AdminOperation(Actor, (string)context.RouteData.Values["action"]!, null, null, null, "invalid", null);
        }
    }

    [NonAction]
    public void OnActionExecuted(ActionExecutedContext context)
    {
    }

    private IActionResult Map<T>(RbacResult<T> result, Func<T, IActionResult> ok)
    {
        switch (result)
        {
            case RbacResult<T>.Ok value:
                return ok(value.Value);
            case RbacResult<T>.Invalid invalid:
                ModelState.AddModelError(invalid.Field, invalid.Message);
                return ValidationProblem(ModelState);
            case RbacResult<T>.NotFound:
                return NotFound(ErrorResponses.NotFound);
            case RbacResult<T>.Conflict conflict:
                return Conflict(conflict.Reason switch
                {
                    RbacConflict.NameTaken => ErrorResponses.NameTaken,
                    RbacConflict.GrantExists => ErrorResponses.GrantExists,
                    RbacConflict.InUse => ErrorResponses.InUse,
                    RbacConflict.ActionInUse => ErrorResponses.ActionInUse,
                    RbacConflict.LastAdmin => ErrorResponses.LastAdmin,
                    RbacConflict.UserNotActive => ErrorResponses.UserNotActive,
                    _ => throw new InvalidOperationException("Unknown RBAC conflict.")
                });
            default:
                throw new InvalidOperationException("Unknown RBAC result.");
        }
    }
}
