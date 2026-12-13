using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Services;

public interface IRegistrationService
{
    Task<RegisterResult> RegisterAsync(string email, string password, CancellationToken ct);

    Task<ResendResult> ResendAsync(string email, CancellationToken ct);

    Task<ConfirmResult> ConfirmOtpAsync(Guid attemptId, string code, CancellationToken ct);

    Task<ConfirmResult> ConfirmTokenAsync(string token, CancellationToken ct);
}
