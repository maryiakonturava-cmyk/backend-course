using System.ComponentModel.DataAnnotations;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Audit;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Services;
using FEDept.BackendCourse.GroupA1.Api.Template.Authorization;
using FEDept.BackendCourse.GroupA1.Api.Template.Contracts;
using FEDept.BackendCourse.GroupA1.Api.Template.Users;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Controllers;

[ApiController]
[Route("users")]
[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
[ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
[ProducesResponseType(typeof(RetryAfterResponse), StatusCodes.Status429TooManyRequests)]
[ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status503ServiceUnavailable)]
public sealed class UsersController(
    IUserProfileService profiles,
    UserProfileAudit audit,
    IOptions<PublicApiOptions> publicApi,
    TimeProvider timeProvider) : ControllerBase
{
    // checked after authentication and users@read: a malformed id from a guest is still a 401
    public const string UserIdPattern = "^[A-Za-z0-9_-]{1,128}$";

    // authorization already required a valid access cookie, so sub is a GUID here
    private Guid Actor => Guid.Parse(User.FindFirst("sub")!.Value);

    [HttpGet("{userId}")]
    [RequirePermission(RbacCatalog.UsersPermission, RbacCatalog.ReadAction)]
    [ProducesResponseType(typeof(UserProfileResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetProfile([FromRoute][RegularExpression(UserIdPattern)] string userId, CancellationToken ct)
    {
        var started = timeProvider.GetTimestamp();
        var result = await profiles.GetProfileAsync(Actor, userId, ct);

        void Audit(string outcome, string? category, bool withTarget) =>
            audit.ProfileRead("profile", result.IsSelf, Actor, withTarget ? userId : null, outcome, category,
                timeProvider.GetElapsedTime(started).TotalMilliseconds);

        switch (result)
        {
            case ProfileReadResult.Found found:
                if (!found.IsSelf)
                {
                    Audit("success", null, withTarget: true);
                }

                return Ok(UserProfileMapper.ToResponse(found.Row, publicApi.Value.BaseUrl));
            case ProfileReadResult.Denied:
                // no target: a denied caller must not leave a trail of ids it probed
                Audit("denied", "read_any", withTarget: false);
                return StatusCode(StatusCodes.Status403Forbidden, ErrorResponses.PermissionDenied);
            case ProfileReadResult.NotFound:
                Audit("not_found", null, withTarget: true);
                return NotFound(ErrorResponses.NotFound);
            default:
                Audit("unavailable", "rbac", withTarget: false);
                return StatusCode(StatusCodes.Status503ServiceUnavailable, ErrorResponses.AuthorizationUnavailable);
        }
    }
}
