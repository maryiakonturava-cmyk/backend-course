using FEDept.BackendCourse.GroupA1.Api.Template.Application.Email;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Security;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Users;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Registration;

public sealed class RegistrationService(
    IRegistrationRepository repository,
    IUnitOfWork unitOfWork,
    IPasswordHasher passwords,
    IChallengeSecrets secrets,
    IOptions<RegistrationOptions> options,
    IEmailSender emailSender,
    ILogger<RegistrationService> logger) : IRegistrationService
{
    public static readonly TimeSpan ChallengeLifetime = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan ResendPause = TimeSpan.FromSeconds(60);

    public async Task<RegisterResult> RegisterAsync(string email, string password, CancellationToken ct)
    {
        var normalizedEmail = EmailNormalizer.Normalize(email);
        try
        {
            var existingUser = await repository.FindUserByEmailAsync(normalizedEmail, ct);
            if (existingUser is not null)
            {
                RegistrationAudit.RegistrationAttempt(logger, normalizedEmail, "failure");
                return RegisterResult.Conflict.Instance;
            }

            var now = DateTimeOffset.UtcNow;
            var confirmationEnabled = options.Value.ConfirmationEnabled;
            var user = new User
            {
                Id = Guid.NewGuid(),
                Email = normalizedEmail,
                PasswordHash = passwords.Hash(password),
                Status = confirmationEnabled ? UserStatus.Pending : UserStatus.Active,
                CreatedAt = now,
                UpdatedAt = now
            };
            var method = options.Value.ConfirmationMethod;
            var secret = confirmationEnabled ? secrets.Generate(method) : null;
            var challenge = confirmationEnabled
                ? new RegistrationChallenge
                {
                    Id = Guid.NewGuid(),
                    UserId = user.Id,
                    Method = method,
                    SecretHash = secrets.Hash(secret!, options.Value.HmacKey),
                    ExpiresAt = now + ChallengeLifetime,
                    Attempts = 0,
                    LastSentAt = now,
                    ConsumedAt = null
                }
                : null;

            if (!await repository.TryCreateAsync(user, challenge, ct))
            {
                RegistrationAudit.RegistrationAttempt(logger, normalizedEmail, "failure");
                return RegisterResult.Conflict.Instance;
            }

            if (secret is not null)
            {
                await SendSecretAsync(normalizedEmail, method, secret, ct);
                RegistrationAudit.RegistrationAttempt(logger, normalizedEmail, "success");
                return new RegisterResult.ConfirmationRequired(challenge!.Id, method);
            }

            RegistrationAudit.RegistrationAttempt(logger, normalizedEmail, "success");
            return new RegisterResult.Active(user.Id, user.Email);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            RegistrationAudit.RegistrationAttempt(logger, normalizedEmail, "failure");
            throw;
        }
    }

    public async Task<ResendResult> ResendAsync(string email, CancellationToken ct)
    {
        var normalizedEmail = EmailNormalizer.Normalize(email);
        var user = await repository.FindUserByEmailAsync(normalizedEmail, ct);
        if (user is null || user.Status != UserStatus.Pending)
        {
            return ResendResult.NotFound.Instance;
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        var challenge = await repository.LockChallengeByUserAsync(user.Id, ct);
        if (!await repository.IsPendingAsync(user.Id, ct))
        {
            return ResendResult.NotFound.Instance;
        }

        var now = DateTimeOffset.UtcNow;
        if (now - challenge.LastSentAt < ResendPause)
        {
            return ResendResult.TooSoon.Instance;
        }

        var secret = secrets.Generate(challenge.Method);
        challenge.SecretHash = secrets.Hash(secret, options.Value.HmacKey);
        challenge.ExpiresAt = now + ChallengeLifetime;
        challenge.Attempts = 0;
        challenge.LastSentAt = now;
        challenge.ConsumedAt = null;
        await unitOfWork.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        await SendSecretAsync(user.Email, challenge.Method, secret, ct);
        return new ResendResult.Sent(challenge.Id, challenge.Method);
    }

    public async Task<ConfirmResult> ConfirmOtpAsync(Guid attemptId, string code, CancellationToken ct)
    {
        string? normalizedEmail = null;
        try
        {
            await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
            // row lock: FOR UPDATE serializes concurrent confirms so the 5-attempt cap holds
            var challenge = await repository.LockChallengeByIdAsync(attemptId, ct);
            if (challenge is null)
            {
                RegistrationAudit.RegistrationConfirm(logger, normalizedEmail, "failure");
                return ConfirmResult.Invalid.Instance;
            }

            var user = await repository.FindUserByIdAsync(challenge.UserId, ct);
            normalizedEmail = user?.Email;
            if (user is null || challenge.Method != ChallengeMethod.Otp)
            {
                RegistrationAudit.RegistrationConfirm(logger, normalizedEmail, "failure");
                return ConfirmResult.Invalid.Instance;
            }

            if (challenge.Attempts >= 5)
            {
                RegistrationAudit.RegistrationConfirm(logger, normalizedEmail, "failure");
                return ConfirmResult.Exhausted.Instance;
            }

            if (challenge.ConsumedAt is not null)
            {
                RegistrationAudit.RegistrationConfirm(logger, normalizedEmail, "failure");
                return ConfirmResult.Invalid.Instance;
            }

            var now = DateTimeOffset.UtcNow;
            if (challenge.ExpiresAt <= now)
            {
                RegistrationAudit.RegistrationConfirm(logger, normalizedEmail, "failure");
                return ConfirmResult.Invalid.Instance;
            }

            if (!secrets.Matches(code, challenge.SecretHash, options.Value.HmacKey))
            {
                challenge.Attempts++;
                if (challenge.Attempts >= 5)
                {
                    challenge.ConsumedAt = now;
                    await unitOfWork.SaveChangesAsync(ct);
                    await transaction.CommitAsync(ct);
                    RegistrationAudit.RegistrationConfirm(logger, normalizedEmail, "failure");
                    return ConfirmResult.Invalid.Instance;
                }

                await unitOfWork.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
                RegistrationAudit.RegistrationConfirm(logger, normalizedEmail, "failure");
                return ConfirmResult.Invalid.Instance;
            }

            return await ActivateAsync(user, challenge, now, ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            RegistrationAudit.RegistrationConfirm(logger, normalizedEmail, "failure");
            throw;
        }
    }

    public async Task<ConfirmResult> ConfirmTokenAsync(string token, CancellationToken ct)
    {
        string? normalizedEmail = null;
        try
        {
            var secretHash = secrets.Hash(token, options.Value.HmacKey);
            await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
            // row lock: FOR UPDATE makes a concurrent double submit activate once
            var challenge = await repository.LockMagicLinkChallengeAsync(secretHash, ct);
            var user = challenge is null ? null : await repository.FindUserByIdAsync(challenge.UserId, ct);
            normalizedEmail = user?.Email;
            var now = DateTimeOffset.UtcNow;
            if (challenge is null || user is null || challenge.ConsumedAt is not null || challenge.ExpiresAt <= now)
            {
                RegistrationAudit.RegistrationConfirm(logger, normalizedEmail, "failure");
                return ConfirmResult.Invalid.Instance;
            }

            return await ActivateAsync(user, challenge, now, ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            RegistrationAudit.RegistrationConfirm(logger, normalizedEmail, "failure");
            throw;
        }
    }

    private async Task<ConfirmResult> ActivateAsync(
        User user, RegistrationChallenge challenge, DateTimeOffset now, CancellationToken ct)
    {
        // Check and update together so confirmation cannot overwrite a concurrent block or deletion.
        var activated = await repository.TryActivateAsync(user.Id, now, ct);
        if (!activated)
        {
            RegistrationAudit.RegistrationConfirm(logger, user.Email, "failure");
            return ConfirmResult.Invalid.Instance;
        }

        challenge.ConsumedAt = now;
        // shortcut: assign user role here once RBAC module exists
        await unitOfWork.SaveChangesAsync(ct);
        await unitOfWork.CommitTransactionAsync(ct);
        user.Status = UserStatus.Active;
        user.UpdatedAt = now;
        RegistrationAudit.RegistrationConfirm(logger, user.Email, "success");
        return new ConfirmResult.Success(user);
    }

    // fragment keeps the token out of server logs and Referer; base64url needs no escaping
    private string BuildMagicLink(string token) => $"{options.Value.MagicLinkBaseUrl}#token={token}";

    private async Task SendSecretAsync(string email, ChallengeMethod method, string secret, CancellationToken ct)
    {
        try
        {
            if (method == ChallengeMethod.MagicLink)
            {
                await emailSender.SendMagicLinkAsync(email, BuildMagicLink(secret), ct);
            }
            else
            {
                await emailSender.SendOtpAsync(email, secret, ct);
            }

            RegistrationAudit.RegistrationCodeSent(logger, email, method.ToContractName(), "success");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            RegistrationAudit.RegistrationCodeSent(logger, email, method.ToContractName(), "failure");
            throw new EmailDeliveryException(exception);
        }
    }
}
