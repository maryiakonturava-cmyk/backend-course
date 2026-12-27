using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Auth;

public sealed class LoginChallengeTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Start_CreatesPendingChallenge()
    {
        var userId = Guid.NewGuid();

        var challenge = LoginChallenge.Start(userId, ChallengeMethod.Otp, "hash", Now);

        Assert.NotEqual(Guid.Empty, challenge.Id);
        Assert.Equal(userId, challenge.UserId);
        Assert.Equal("hash", challenge.SecretHash);
        Assert.Equal(Now, challenge.LastSentAt);
        Assert.Equal(Now, challenge.CreatedAt);
        Assert.Equal(0, challenge.Attempts);
        Assert.False(challenge.IsConsumed);
    }

    [Fact]
    public void IsExpired_AtTenMinutesAfterLastSend()
    {
        var challenge = LoginChallenge.Start(Guid.NewGuid(), ChallengeMethod.Otp, "hash", Now);

        Assert.False(challenge.IsExpired(Now + LoginChallenge.Lifetime - TimeSpan.FromTicks(1)));
        Assert.True(challenge.IsExpired(Now + LoginChallenge.Lifetime));
    }

    [Fact]
    public void RegisterFailedAttempt_FifthOtpMissExhaustsChallenge()
    {
        var challenge = LoginChallenge.Start(Guid.NewGuid(), ChallengeMethod.Otp, "hash", Now);

        for (var i = 1; i < LoginChallenge.MaxOtpAttempts; i++)
        {
            Assert.True(challenge.RegisterFailedAttempt(Now));
            Assert.False(challenge.IsConsumed);
        }

        Assert.True(challenge.RegisterFailedAttempt(Now));
        Assert.True(challenge.IsExhausted);
        Assert.Equal(Now, challenge.ConsumedAt);
    }

    [Fact]
    public void RegisterFailedAttempt_IgnoresMagicLink()
    {
        var challenge = LoginChallenge.Start(Guid.NewGuid(), ChallengeMethod.MagicLink, "hash", Now);

        Assert.False(challenge.RegisterFailedAttempt(Now));
        Assert.Equal(0, challenge.Attempts);
    }

    [Fact]
    public void Resend_ReplacesSecretAndResetsAttempts()
    {
        var challenge = LoginChallenge.Start(Guid.NewGuid(), ChallengeMethod.Otp, "old", Now);
        challenge.RegisterFailedAttempt(Now);
        var later = Now.AddMinutes(20);

        challenge.Resend("new", later);

        Assert.Equal("new", challenge.SecretHash);
        Assert.Equal(later, challenge.LastSentAt);
        Assert.Equal(0, challenge.Attempts);
        Assert.False(challenge.IsExpired(later));
    }

    [Fact]
    public void ConsumedChallenge_RefusesFurtherChanges()
    {
        var challenge = LoginChallenge.Start(Guid.NewGuid(), ChallengeMethod.Otp, "hash", Now);
        challenge.Consume(ConsumedReason.Confirmed, Now);

        Assert.Equal(ConsumedReason.Confirmed, challenge.ConsumedReason);
        Assert.Throws<InvalidOperationException>(() => challenge.Consume(ConsumedReason.Replaced, Now));
        Assert.Throws<InvalidOperationException>(() => challenge.RegisterFailedAttempt(Now));
        Assert.Throws<InvalidOperationException>(() => challenge.Resend("new", Now));
    }

    [Theory]
    [InlineData(0, 60)]
    [InlineData(59.5, 1)]
    [InlineData(60, null)]
    public void RetryAfter_RoundsRemainingPauseUp(double elapsedSeconds, int? expected)
    {
        Assert.Equal(expected, LoginChallenge.RetryAfter(Now, Now.AddSeconds(elapsedSeconds)));
    }

    [Fact]
    public void RetryAfter_AllowsSendWithoutPreviousChallenge()
    {
        Assert.Null(LoginChallenge.RetryAfter(null, Now));
    }
}
