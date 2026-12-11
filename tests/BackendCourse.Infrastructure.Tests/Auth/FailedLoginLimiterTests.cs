using FEDept.BackendCourse.GroupA1.Api.Template.Application.Authentication;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Authentication;
using Microsoft.Extensions.Caching.Memory;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Tests.Auth;

public sealed class FailedLoginLimiterTests
{
    private readonly FailedLoginLimiter _limiter = new(new MemoryCache(new MemoryCacheOptions()));

    [Fact]
    public void FiveFailedAttempts_AllowedThenSixthBlocked()
    {
        for (var i = 0; i < 5; i++)
        {
            Assert.Null(_limiter.TryBeginAttempt("ref", "10.0.0.1", out _));
        }

        var retryAfter = _limiter.TryBeginAttempt("ref", "10.0.0.1", out _);
        Assert.NotNull(retryAfter);
        Assert.InRange(retryAfter.Value, 1, 900);
    }

    [Fact]
    public void Block_AppliesToThePairOnly()
    {
        for (var i = 0; i < 5; i++)
        {
            _limiter.TryBeginAttempt("ref", "10.0.0.1", out _);
        }

        Assert.Null(_limiter.TryBeginAttempt("ref", "10.0.0.2", out _));
        Assert.Null(_limiter.TryBeginAttempt("other", "10.0.0.1", out _));
    }

    [Fact]
    public void ReleasedAttempts_DoNotCount()
    {
        for (var i = 0; i < 10; i++)
        {
            Assert.Null(_limiter.TryBeginAttempt("ref", "10.0.0.1", out var attemptId));
            _limiter.Release("ref", "10.0.0.1", attemptId);
        }

        Assert.Null(_limiter.TryBeginAttempt("ref", "10.0.0.1", out _));
    }

    [Theory]
    [InlineData(14)]
    [InlineData(16)]
    public void Release_OlderReservation_PreservesLaterFailure(int ageMinutes)
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var limiter = new FailedLoginLimiter(cache);
        Assert.Null(limiter.TryBeginAttempt("ref", "10.0.0.1", out var successfulAttempt));
        var attempts = cache.Get<List<(Guid Id, DateTimeOffset StartedAt)>>("failed-login:ref:10.0.0.1")!;
        attempts[0] = (successfulAttempt, DateTimeOffset.UtcNow.AddMinutes(-ageMinutes));
        Assert.Null(limiter.TryBeginAttempt("ref", "10.0.0.1", out _));

        limiter.Release("ref", "10.0.0.1", successfulAttempt);

        for (var i = 0; i < 4; i++)
        {
            Assert.Null(limiter.TryBeginAttempt("ref", "10.0.0.1", out _));
        }

        var retryAfter = limiter.TryBeginAttempt("ref", "10.0.0.1", out _);
        Assert.NotNull(retryAfter);
        Assert.InRange(retryAfter.Value, 890, 900);
    }

    [Fact]
    public void ConcurrentAttempts_NeverExceedTheLimit()
    {
        var allowed = 0;

        Parallel.For(0, 50, index =>
        {
            if (_limiter.TryBeginAttempt("ref", "10.0.0.1", out _) is null)
            {
                Interlocked.Increment(ref allowed);
            }
        });

        Assert.Equal(FailedLoginLimiter.MaxFailures, allowed);
    }
}
