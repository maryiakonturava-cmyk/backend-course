namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Authentication;

public interface IFailedLoginLimiter
{
    int? TryBeginAttempt(string emailRef, string clientIp, out Guid attemptId);
    void Release(string emailRef, string clientIp, Guid attemptId);
}
