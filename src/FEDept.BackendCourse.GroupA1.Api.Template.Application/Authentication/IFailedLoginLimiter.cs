namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Authentication;

public interface IFailedLoginLimiter
{
    // reserves a slot that counts as a failure until Release; returns the seconds to wait when the pair is blocked
    int? TryBeginAttempt(string emailRef, string clientIp, out Guid attemptId);

    // a successful check (or an outage) gives the reserved slot back
    void Release(string emailRef, string clientIp, Guid attemptId);
}
