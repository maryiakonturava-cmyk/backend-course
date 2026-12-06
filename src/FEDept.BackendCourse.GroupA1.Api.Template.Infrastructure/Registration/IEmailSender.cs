namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Registration;

public interface IEmailSender
{
    Task SendOtpAsync(string email, string code, CancellationToken ct);

    Task SendMagicLinkAsync(string email, string link, CancellationToken ct);
}
