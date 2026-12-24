using System.Security.Claims;
using System.Text.Encodings.Web;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Audit;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Authentication;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;
using FEDept.BackendCourse.GroupA1.Api.Template.Authorization;
using FEDept.BackendCourse.GroupA1.Api.Template.Contracts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Authentication;

public sealed class AccessCookieAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    ITokenService tokens,
    IUserRepository users,
    AuthAudit audit) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "AccessCookie";

    private string _failure = "missing";
    private string? _unavailableErrorType;

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        // Only [Authorize] endpoints need the DB-backed check; anonymous ones must keep working during DB outages.
        if (!RouteAccess.RequiresSession(Context))
        {
            return AuthenticateResult.NoResult();
        }

        var token = Request.Cookies[AuthCookies.AccessCookie];
        if (string.IsNullOrEmpty(token))
        {
            return AuthenticateResult.NoResult();
        }

        var validation = await tokens.ValidateAsync(token, TokenUse.Access);
        if (validation is TokenValidation.Fail fail)
        {
            _failure = fail.Category;
            return AuthenticateResult.Fail(fail.Category);
        }

        var userId = ((TokenValidation.Ok)validation).UserId;
        bool active;
        try
        {
            active = await users.IsActiveAsync(userId, Context.RequestAborted);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // fail closed: an unknown status is not a valid session, and the challenge answers 503
            _failure = "users";
            _unavailableErrorType = exception.GetType().Name;
            return AuthenticateResult.Fail(_failure);
        }

        if (!active)
        {
            _failure = "user_inactive";
            return AuthenticateResult.Fail(_failure);
        }

        // identity only; RBAC reads current roles from server data
        var identity = new ClaimsIdentity([new Claim("sub", userId.ToString())], SchemeName);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }

    protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        if (_unavailableErrorType is not null)
        {
            audit.DependencyUnavailable(_failure, _unavailableErrorType);
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            await Response.WriteAsJsonAsync(ErrorResponses.AuthorizationUnavailable);
            return;
        }

        audit.AccessRejected(_failure);
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        await Response.WriteAsJsonAsync(ErrorResponses.InvalidSession);
    }
}
