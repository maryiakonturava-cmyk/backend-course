using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Registration;

public sealed class RegistrationChallengeTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Start_CreatesPendingChallengeExpiringInTenMinutes()
    {
        var userId = Guid.NewGuid();

        var challenge = RegistrationChallenge.Start(userId, ChallengeMethod.Otp, "hash", Now);

        Assert.NotEqual(Guid.Empty, challenge.Id);
        Assert.Equal(userId, challenge.UserId);
        Assert.Equal(Now + RegistrationChallenge.Lifetime, challenge.ExpiresAt);
        Assert.Equal(Now, challenge.LastSentAt);
        Assert.Equal(0, challenge.Attempts);
        Assert.False(challenge.IsConsumed);
    }

    [Fact]
    public void IsExpired_AtExpiresAt()
    {
        var challenge = RegistrationChallenge.Start(Guid.NewGuid(), ChallengeMethod.Otp, "hash", Now);

        Assert.False(challenge.IsExpired(challenge.ExpiresAt - TimeSpan.FromTicks(1)));
        Assert.True(challenge.IsExpired(challenge.ExpiresAt));
    }

    [Fact]
    public void CanResend_AfterSixtySeconds()
    {
        var challenge = RegistrationChallenge.Start(Guid.NewGuid(), ChallengeMethod.Otp, "hash", Now);

        Assert.False(challenge.CanResend(Now.AddSeconds(59.9)));
        Assert.True(challenge.CanResend(Now.AddSeconds(60)));
    }

    [Fact]
    public void RegisterFailedAttempt_FifthMissExhaustsAndConsumes()
    {
        var challenge = RegistrationChallenge.Start(Guid.NewGuid(), ChallengeMethod.Otp, "hash", Now);

        for (var i = 1; i < RegistrationChallenge.MaxOtpAttempts; i++)
        {
            challenge.RegisterFailedAttempt(Now);
            Assert.False(challenge.IsConsumed);
        }

        challenge.RegisterFailedAttempt(Now);
        Assert.True(challenge.IsExhausted);
        Assert.Equal(Now, challenge.ConsumedAt);
    }

    [Fact]
    public void Resend_ReopensExhaustedChallenge()
    {
        var challenge = RegistrationChallenge.Start(Guid.NewGuid(), ChallengeMethod.Otp, "old", Now);
        for (var i = 0; i < RegistrationChallenge.MaxOtpAttempts; i++)
        {
            challenge.RegisterFailedAttempt(Now);
        }

        var later = Now.AddMinutes(1);
        challenge.Resend("new", later);

        Assert.Equal("new", challenge.SecretHash);
        Assert.Equal(later, challenge.LastSentAt);
        Assert.Equal(later + RegistrationChallenge.Lifetime, challenge.ExpiresAt);
        Assert.Equal(0, challenge.Attempts);
        Assert.False(challenge.IsConsumed);
        Assert.False(challenge.IsExhausted);
    }

    [Fact]
    public void ConsumedChallenge_RefusesConsumeAndFailedAttempt()
    {
        var challenge = RegistrationChallenge.Start(Guid.NewGuid(), ChallengeMethod.Otp, "hash", Now);
        challenge.Consume(Now);

        Assert.Equal(Now, challenge.ConsumedAt);
        Assert.Throws<InvalidOperationException>(() => challenge.Consume(Now));
        Assert.Throws<InvalidOperationException>(() => challenge.RegisterFailedAttempt(Now));
    }
}
