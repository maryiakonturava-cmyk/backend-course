using FEDept.BackendCourse.GroupA1.Api.Template.Application.Audit;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Authentication;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Email;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Security;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Users;
using Microsoft.Extensions.Options;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Services;

public sealed class LoginService(
    IUserRepository users,
    ILoginChallengeRepository challenges,
    IUnitOfWork unitOfWork,
    IOptions<LoginOptions> options,
    ITokenService tokens,
    IFailedLoginLimiter failedLogins,
    ILoginEmailSender emailSender,
    AuthAudit audit,
    TimeProvider timeProvider) : ILoginService
{
    public const int MaxOtpAttempts = 5;
    public static readonly TimeSpan ChallengeLifetime = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan ResendPause = TimeSpan.FromSeconds(60);

    // prepared once; a missing account still costs one BCrypt check
    private static readonly string DummyHash = PasswordHasher.Hash(Guid.NewGuid().ToString());

    public static void InitializeDummyHash() => _ = DummyHash;

    private SecretHasher Hasher => new(options.Value.ChallengeHmacKey);

    public async Task<LoginResult> LoginAsync(string email, string password, string clientIp, CancellationToken ct)
    {
        var normalizedEmail = EmailNormalizer.Normalize(email);
        var emailRef = audit.EmailRef(normalizedEmail);
        // reserves a failure slot before BCrypt, so concurrent guesses cannot exceed the limit
        if (failedLogins.TryBeginAttempt(emailRef, clientIp, out var attemptId) is { } wait)
        {
            audit.Login(null, emailRef, "rate_limited_pair");
            return new LoginResult.TooManyRequests(wait);
        }

        User? user;
        bool valid;
        try
        {
            user = await users.FindByEmailAsync(normalizedEmail, ct);
            valid = PasswordHasher.Verify(password, user?.PasswordHash ?? DummyHash) && user is { Status: UserStatus.Active };
        }
        catch
        {
            // an outage is not a failed check
            failedLogins.Release(emailRef, clientIp, attemptId);
            throw;
        }

        if (!valid || user is null)
        {
            // the reserved slot stays as the recorded failure
            audit.Login(user?.Id, emailRef, "invalid_credentials");
            return LoginResult.InvalidCredentials.Instance;
        }

        failedLogins.Release(emailRef, clientIp, attemptId);

        if (!options.Value.ConfirmationEnabled)
        {
            var pair = tokens.Issue(user.Id);
            audit.Login(user.Id, null, "success");
            return new LoginResult.SignedIn(pair);
        }

        return await StartChallengeAsync(user.Id, ct);
    }

    public async Task<TokenPair?> RefreshAsync(string? refreshToken, CancellationToken ct)
    {
        var validation = await tokens.ValidateAsync(refreshToken, TokenUse.Refresh);
        if (validation is TokenValidation.Fail fail)
        {
            audit.Refresh(null, "failure", fail.Category);
            return null;
        }

        var userId = ((TokenValidation.Ok)validation).UserId;
        if (!await users.IsActiveAsync(userId, ct))
        {
            audit.Refresh(userId, "failure", "user_inactive");
            return null;
        }

        // stateless: the used refresh token is not stored or denylisted
        var pair = tokens.Issue(userId);
        audit.Refresh(userId, "success", null);
        return pair;
    }

    public async Task<LoginConfirmResult> ConfirmAsync(Guid attemptId, ChallengeMethod method, string secret, CancellationToken ct)
    {
        var userId = await challenges.FindUserIdAsync(attemptId, ct);
        if (userId is null)
        {
            audit.Challenge(null, attemptId, method, "rejected");
            return LoginConfirmResult.Invalid.Instance;
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        var (user, challenge) = await LockAsync(userId.Value, attemptId, ct);
        if (challenge?.ConsumedReason == ConsumedReason.AttemptsExhausted)
        {
            audit.Challenge(userId, attemptId, challenge.Method, "exhausted");
            return LoginConfirmResult.Exhausted.Instance;
        }

        if (challenge is null || challenge.ConsumedAt is not null)
        {
            audit.Challenge(userId, attemptId, method, "rejected");
            return LoginConfirmResult.Invalid.Instance;
        }

        var now = timeProvider.GetUtcNow();
        if (challenge.LastSentAt + ChallengeLifetime <= now)
        {
            audit.Challenge(userId, attemptId, method, "expired");
            return LoginConfirmResult.Invalid.Instance;
        }

        if (challenge.Method != method)
        {
            audit.Challenge(userId, attemptId, method, "rejected");
            return LoginConfirmResult.Invalid.Instance;
        }

        if (user is not { Status: UserStatus.Active })
        {
            await ConsumeAsync(challenge, ConsumedReason.UserInactive, now, transaction, ct);
            audit.Challenge(userId, attemptId, method, "user_inactive");
            return LoginConfirmResult.InvalidCredentials.Instance;
        }

        if (!Hasher.Matches(secret, challenge.SecretHash))
        {
            if (method == ChallengeMethod.Otp)
            {
                // the fifth entry is still checked; a fifth miss consumes the attempt
                challenge.Attempts++;
                if (challenge.Attempts >= MaxOtpAttempts)
                {
                    challenge.ConsumedAt = now;
                    challenge.ConsumedReason = ConsumedReason.AttemptsExhausted;
                }

                await unitOfWork.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
            }

            audit.Challenge(userId, attemptId, method, challenge.ConsumedAt is null ? "wrong_entry" : "exhausted");
            return LoginConfirmResult.Invalid.Instance;
        }

        // sign before commit: a signing failure rolls back and the attempt stays confirmable
        var pair = tokens.Issue(user.Id);
        await ConsumeAsync(challenge, ConsumedReason.Confirmed, now, transaction, ct);
        audit.Challenge(userId, attemptId, method, "confirmed");
        return new LoginConfirmResult.SignedIn(pair);
    }

    public async Task<LoginResendResult> ResendAsync(Guid attemptId, CancellationToken ct)
    {
        var userId = await challenges.FindUserIdAsync(attemptId, ct);
        if (userId is null)
        {
            audit.Challenge(null, attemptId, null, "rejected");
            return LoginResendResult.Invalid.Instance;
        }

        LoginChallenge? challenge;
        string secret;
        string email;
        await using (var transaction = await unitOfWork.BeginTransactionAsync(ct))
        {
            (var user, challenge) = await LockAsync(userId.Value, attemptId, ct);
            if (challenge?.ConsumedReason == ConsumedReason.AttemptsExhausted)
            {
                audit.Challenge(userId, attemptId, challenge.Method, "exhausted");
                return LoginResendResult.Exhausted.Instance;
            }

            if (challenge is null || challenge.ConsumedAt is not null)
            {
                audit.Challenge(userId, attemptId, challenge?.Method, "rejected");
                return LoginResendResult.Invalid.Instance;
            }

            var now = timeProvider.GetUtcNow();
            if (user is not { Status: UserStatus.Active })
            {
                await ConsumeAsync(challenge, ConsumedReason.UserInactive, now, transaction, ct);
                audit.Challenge(userId, attemptId, challenge.Method, "user_inactive");
                return LoginResendResult.InvalidCredentials.Instance;
            }

            if (RetryAfter(challenge.LastSentAt, now) is { } wait)
            {
                audit.Challenge(userId, attemptId, challenge.Method, "cooldown");
                return new LoginResendResult.TooSoon(wait);
            }

            // an expired TTL does not block resend; the new send restarts it
            // общий генератор с регистрацией (Security/ChallengeSecretGenerator)
            secret = ChallengeSecretGenerator.Generate(challenge.Method);
            challenge.SecretHash = Hasher.Hash(secret);
            challenge.LastSentAt = now;
            challenge.Attempts = 0;
            await unitOfWork.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            email = user.Email;
        }

        // on SMTP failure the new hash stays; the old secret is not restored
        var sent = await TrySendAsync(email, challenge, secret, ct);
        if (sent)
        {
            audit.Challenge(userId, attemptId, challenge.Method, "resent");
        }

        return sent
            ? new LoginResendResult.Sent(challenge.Id, challenge.Method)
            : new LoginResendResult.NotSent(challenge.Id, challenge.Method);
    }

    private async Task<LoginResult> StartChallengeAsync(Guid userId, CancellationToken ct)
    {
        var lastSentAt = await challenges.FindPendingLastSentAtAsync(userId, ct);
        if (RetryAfter(lastSentAt, timeProvider.GetUtcNow()) is { } wait)
        {
            audit.Login(userId, null, "cooldown");
            return new LoginResult.TooManyRequests(wait);
        }

        var method = options.Value.ConfirmationMethod;
        // общий генератор с регистрацией (Security/ChallengeSecretGenerator)
        var secret = ChallengeSecretGenerator.Generate(method);
        LoginChallenge challenge;
        string email;
        await using (var transaction = await unitOfWork.BeginTransactionAsync(ct))
        {
            // lock order is user, then challenge, everywhere
            var user = await users.LockAsync(userId, ct);
            if (user is not { Status: UserStatus.Active })
            {
                audit.Login(userId, null, "invalid_credentials");
                return LoginResult.InvalidCredentials.Instance;
            }

            var previous = await challenges.LockPendingByUserIdAsync(userId, ct);
            var now = timeProvider.GetUtcNow();
            if (RetryAfter(previous?.LastSentAt, now) is { } lockedWait)
            {
                audit.Login(userId, null, "cooldown");
                return new LoginResult.TooManyRequests(lockedWait);
            }

            if (previous is not null)
            {
                previous.ConsumedAt = now;
                previous.ConsumedReason = ConsumedReason.Replaced;
                // separate save frees the partial unique index before the insert
                await unitOfWork.SaveChangesAsync(ct);
            }

            challenge = new LoginChallenge
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                Method = method,
                SecretHash = Hasher.Hash(secret),
                LastSentAt = now,
                Attempts = 0,
                CreatedAt = now
            };
            challenges.Add(challenge);
            await unitOfWork.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            email = user.Email;
        }

        var sent = await TrySendAsync(email, challenge, secret, ct);
        if (sent)
        {
            audit.Challenge(userId, challenge.Id, method, "created");
        }

        return sent
            ? new LoginResult.ChallengeSent(challenge.Id, method)
            : new LoginResult.ChallengeNotSent(challenge.Id, method, (int)ResendPause.TotalSeconds);
    }

    private async Task<(User? User, LoginChallenge? Challenge)> LockAsync(Guid userId, Guid attemptId, CancellationToken ct)
    {
        var user = await users.LockAsync(userId, ct);
        var challenge = await challenges.LockByIdAsync(attemptId, ct);
        return (user, challenge);
    }

    private async Task ConsumeAsync(
        LoginChallenge challenge, ConsumedReason reason, DateTimeOffset now, ITransaction transaction, CancellationToken ct)
    {
        challenge.ConsumedAt = now;
        challenge.ConsumedReason = reason;
        await unitOfWork.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private static int? RetryAfter(DateTimeOffset? lastSentAt, DateTimeOffset now)
    {
        var remaining = lastSentAt + ResendPause - now;
        return remaining > TimeSpan.Zero ? (int)Math.Ceiling(remaining.Value.TotalSeconds) : null;
    }

    private async Task<bool> TrySendAsync(string email, LoginChallenge challenge, string secret, CancellationToken ct)
    {
        try
        {
            if (challenge.Method == ChallengeMethod.MagicLink)
            {
                // the fragment never reaches the server or Referer; the page POSTs it to /auth/login/confirm
                await emailSender.SendLoginMagicLinkAsync(email, $"{options.Value.MagicLinkBaseUrl}#token={challenge.Id}.{secret}", ct);
            }
            else
            {
                await emailSender.SendLoginOtpAsync(email, secret, ct);
            }

            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            audit.Challenge(challenge.UserId, challenge.Id, challenge.Method, "send_failed");
            audit.DependencyUnavailable("smtp");
            return false;
        }
    }
}
