namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;

// aggregate root: state changes only through the methods below
// no expires_at column: expiry is last_sent_at + 10 minutes (keeps the table in BCNF)
public class LoginChallenge
{
    public const int MaxOtpAttempts = 5;
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan ResendPause = TimeSpan.FromSeconds(60);

    // for EF
    private LoginChallenge()
    {
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public ChallengeMethod Method { get; private set; }

    public string SecretHash { get; private set; } = string.Empty;

    public DateTimeOffset LastSentAt { get; private set; }

    public int Attempts { get; private set; }

    public DateTimeOffset? ConsumedAt { get; private set; }

    public ConsumedReason? ConsumedReason { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public bool IsConsumed => ConsumedAt is not null;

    public bool IsExhausted => ConsumedReason == Entities.ConsumedReason.AttemptsExhausted;

    public static LoginChallenge Start(Guid userId, ChallengeMethod method, string secretHash, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        UserId = userId,
        Method = method,
        SecretHash = secretHash,
        LastSentAt = now,
        Attempts = 0,
        CreatedAt = now
    };

    // seconds left of the resend pause, or null when a send is allowed
    public static int? RetryAfter(DateTimeOffset? lastSentAt, DateTimeOffset now)
    {
        var remaining = lastSentAt + ResendPause - now;
        return remaining > TimeSpan.Zero ? (int)Math.Ceiling(remaining.Value.TotalSeconds) : null;
    }

    public bool IsExpired(DateTimeOffset now) => LastSentAt + Lifetime <= now;

    public void Consume(ConsumedReason reason, DateTimeOffset now)
    {
        EnsurePending();
        ConsumedAt = now;
        ConsumedReason = reason;
    }

    // only OTP entries count; false for a magic link, which changes nothing.
    // the fifth entry is still checked; a fifth miss consumes the challenge
    public bool RegisterFailedAttempt(DateTimeOffset now)
    {
        EnsurePending();
        if (Method != ChallengeMethod.Otp)
        {
            return false;
        }

        Attempts++;
        if (Attempts >= MaxOtpAttempts)
        {
            Consume(Entities.ConsumedReason.AttemptsExhausted, now);
        }

        return true;
    }

    // an expired TTL does not block resend; the new send restarts it
    public void Resend(string secretHash, DateTimeOffset now)
    {
        EnsurePending();
        SecretHash = secretHash;
        LastSentAt = now;
        Attempts = 0;
    }

    private void EnsurePending()
    {
        if (IsConsumed)
        {
            throw new InvalidOperationException("The login challenge is already consumed.");
        }
    }
}
