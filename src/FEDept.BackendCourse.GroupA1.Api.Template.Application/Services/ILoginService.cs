using FEDept.BackendCourse.GroupA1.Api.Template.Application.Authentication;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Services;

public interface ILoginService
{
    Task<LoginResult> LoginAsync(string email, string password, string clientIp, CancellationToken ct);

    Task<TokenPair?> RefreshAsync(string? refreshToken, CancellationToken ct);

    Task<LoginConfirmResult> ConfirmAsync(Guid attemptId, ChallengeMethod method, string secret, CancellationToken ct);

    Task<LoginResendResult> ResendAsync(Guid attemptId, CancellationToken ct);
}
