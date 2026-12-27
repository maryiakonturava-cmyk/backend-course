namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;

// aggregate root: state changes only through the methods below
public class RegistrationChallenge
{
    public const int MaxOtpAttempts = 5;
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan ResendPause = TimeSpan.FromSeconds(60);

    // for EF
    private RegistrationChallenge()
    {
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public ChallengeMethod Method { get; private set; }

    public string SecretHash { get; private set; } = string.Empty;

    public DateTimeOffset ExpiresAt { get; private set; }

    public int Attempts { get; private set; }

    public DateTimeOffset LastSentAt { get; private set; }

    public DateTimeOffset? ConsumedAt { get; private set; }

    public bool IsConsumed => ConsumedAt is not null;

    public bool IsExhausted => Attempts >= MaxOtpAttempts;

    public static RegistrationChallenge Start(Guid userId, ChallengeMethod method, string secretHash, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        UserId = userId,
        Method = method,
        SecretHash = secretHash,
        ExpiresAt = now + Lifetime,
        Attempts = 0,
        LastSentAt = now
    };

    public bool IsExpired(DateTimeOffset now) => ExpiresAt <= now;

    public bool CanResend(DateTimeOffset now) => now - LastSentAt >= ResendPause;

    // the fifth miss consumes the challenge
    public void RegisterFailedAttempt(DateTimeOffset now)
    {
        EnsurePending();
        Attempts++;
        if (IsExhausted)
        {
            ConsumedAt = now;
        }
    }

    public void Consume(DateTimeOffset now)
    {
        EnsurePending();
        ConsumedAt = now;
    }

    // also reopens an exhausted challenge: a new secret gets a fresh set of attempts.
    // the caller checks that the user is still pending, so a confirmed challenge is never reopened
    public void Resend(string secretHash, DateTimeOffset now)
    {
        SecretHash = secretHash;
        ExpiresAt = now + Lifetime;
        Attempts = 0;
        LastSentAt = now;
        ConsumedAt = null;
    }

    private void EnsurePending()
    {
        if (IsConsumed)
        {
            throw new InvalidOperationException("The registration challenge is already consumed.");
        }
    }
}
