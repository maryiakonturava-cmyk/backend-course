using FEDept.BackendCourse.GroupA1.Api.Template.Application.Authentication;
using Microsoft.Extensions.Caching.Memory;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Authentication;

// shortcut: in-memory and per instance; move to a shared store when the API scales out
public sealed class FailedLoginLimiter(IMemoryCache cache, TimeProvider timeProvider) : IFailedLoginLimiter
{
    public const int MaxFailures = 5;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);

    // one gate for get-or-create, prune and count: IMemoryCache.GetOrCreate is not atomic
    private readonly Lock _gate = new();

    // reserves a slot that counts as a failure until Release; returns the seconds to wait when the pair is blocked
    public int? TryBeginAttempt(string emailRef, string clientIp, out Guid attemptId)
    {
        lock (_gate)
        {
            var now = timeProvider.GetUtcNow();
            attemptId = Guid.Empty;
            var attempts = cache.GetOrCreate(Key(emailRef, clientIp), entry =>
            {
                entry.SlidingExpiration = Window;
                return new List<(Guid Id, DateTimeOffset StartedAt)>();
            })!;
            attempts.RemoveAll(at => at.StartedAt + Window <= now);
            if (attempts.Count >= MaxFailures)
            {
                return (int)Math.Ceiling((attempts[0].StartedAt + Window - now).TotalSeconds);
            }

            attemptId = Guid.NewGuid();
            attempts.Add((attemptId, now));
            return null;
        }
    }

    // a successful check (or an outage) gives the reserved slot back
    public void Release(string emailRef, string clientIp, Guid attemptId)
    {
        lock (_gate)
        {
            if (cache.TryGetValue(Key(emailRef, clientIp), out List<(Guid Id, DateTimeOffset StartedAt)>? attempts) && attempts is not null)
            {
                attempts.RemoveAll(at => at.Id == attemptId);
            }
        }
    }

    private static string Key(string emailRef, string clientIp) => $"failed-login:{emailRef}:{clientIp}";
}
