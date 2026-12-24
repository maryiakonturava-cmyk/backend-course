using System.ComponentModel.DataAnnotations;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Audit;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Services;
using FEDept.BackendCourse.GroupA1.Api.Template.Authorization;
using FEDept.BackendCourse.GroupA1.Api.Template.Contracts;
using FEDept.BackendCourse.GroupA1.Api.Template.Users;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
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
    [EnableRateLimiting(DependencyInjection.UsersProfilePolicy)]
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

    [HttpGet("{userId}/photo")]
    [EnableRateLimiting(DependencyInjection.UsersPhotoPolicy)]
    [RequirePermission(RbacCatalog.UsersPermission, RbacCatalog.ReadAction)]
    [ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK, "image/webp")]
    public async Task<IActionResult> GetPhoto([FromRoute][RegularExpression(UserIdPattern)] string userId, CancellationToken ct)
    {
        var started = timeProvider.GetTimestamp();
        var result = await profiles.GetPhotoAsync(Actor, userId, ct);

        void Audit(string outcome, string? category, bool withTarget) =>
            audit.ProfileRead("photo", result.IsSelf, Actor, withTarget ? userId : null, outcome, category,
                timeProvider.GetElapsedTime(started).TotalMilliseconds);

        switch (result)
        {
            case PhotoReadResult.Found found:
                if (!found.IsSelf)
                {
                    Audit("success", null, withTarget: true);
                }

                Response.Headers.XContentTypeOptions = "nosniff";
                Response.Headers.CacheControl = "private, max-age=300";
                // the cached copy must not be served to the next user signed in on the same browser
                Response.Headers.Vary = "Cookie";
                // no download name, so no Content-Disposition; the result disposes the stream
                return File(found.Content, "image/webp");
            case PhotoReadResult.Denied:
                Audit("denied", "read_any", withTarget: false);
                return StatusCode(StatusCodes.Status403Forbidden, ErrorResponses.PermissionDenied);
            case PhotoReadResult.NotFound:
                Audit("not_found", null, withTarget: true);
                return NotFound(ErrorResponses.NotFound);
            case PhotoReadResult.RbacUnavailable:
                Audit("unavailable", "rbac", withTarget: false);
                return StatusCode(StatusCodes.Status503ServiceUnavailable, ErrorResponses.AuthorizationUnavailable);
            case PhotoReadResult.ObjectMissing:
                // the database and the storage disagree: logged at Error for an operator
                Audit("inconsistent", "photo_object_missing", withTarget: true);
                return StatusCode(StatusCodes.Status503ServiceUnavailable, ErrorResponses.ServiceUnavailable);
            default:
                Audit("unavailable", "storage", withTarget: true);
                return StatusCode(StatusCodes.Status503ServiceUnavailable, ErrorResponses.ServiceUnavailable);
        }
    }
}
