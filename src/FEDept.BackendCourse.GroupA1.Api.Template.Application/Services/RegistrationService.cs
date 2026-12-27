using FEDept.BackendCourse.GroupA1.Api.Template.Application.Audit;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Email;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Extensions;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Security;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Users;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Services;

public sealed class RegistrationService(
    IUserRepository users,
    IRegistrationChallengeRepository challenges,
    IUnitOfWork unitOfWork,
    IUserRoleRepository userRoles,
    IOptions<RegistrationOptions> options,
    IEmailSender emailSender,
    AuthAudit audit,
    ILogger<RegistrationService> logger,
    TimeProvider timeProvider) : IRegistrationService
{
    public static readonly TimeSpan ChallengeLifetime = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan ResendPause = TimeSpan.FromSeconds(60);

    // Сколько неверных кодов допускается на один challenge. Раньше число 5 было записано в двух местах метода
    // ConfirmOtpAsync; именованная константа не даёт им разойтись.
    public const int MaxOtpAttempts = 5;

    public async Task<RegisterResult> RegisterAsync(string email, string password, CancellationToken ct)
    {
        var normalizedEmail = EmailNormalizer.Normalize(email);
        // В аудит идёт HMAC-отпечаток адреса, а не сам адрес (см. RegistrationAudit).
        var emailRef = audit.EmailRef(normalizedEmail);
        try
        {
            var existingUser = await users.FindByEmailAsync(normalizedEmail, ct);
            if (existingUser is not null)
            {
                RegistrationAudit.RegistrationAttempt(logger, emailRef, "failure");
                return RegisterResult.Conflict.Instance;
            }

            var now = timeProvider.GetUtcNow();
            var confirmationEnabled = options.Value.ConfirmationEnabled;
            var user = new User
            {
                Id = Guid.NewGuid(),
                Email = normalizedEmail,
                PasswordHash = PasswordHasher.Hash(password),
                Status = confirmationEnabled ? UserStatus.Pending : UserStatus.Active,
                CreatedAt = now,
                UpdatedAt = now
            };
            var method = options.Value.ConfirmationMethod;
            var secret = confirmationEnabled ? ChallengeSecretGenerator.Generate(method) : null;
            var challenge = confirmationEnabled
                ? new RegistrationChallenge
                {
                    Id = Guid.NewGuid(),
                    UserId = user.Id,
                    Method = method,
                    SecretHash = new SecretHasher(options.Value.HmacKey).Hash(secret!),
                    ExpiresAt = now + ChallengeLifetime,
                    Attempts = 0,
                    LastSentAt = now,
                    ConsumedAt = null
                }
                : null;

            await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
            try
            {
                users.Add(user);
                if (challenge is not null)
                {
                    challenges.Add(challenge);
                }

                await unitOfWork.SaveChangesAsync(ct);
                if (user.Status == UserStatus.Active)
                {
                    // created active: same transaction as the user row; no-op before bootstrap
                    await userRoles.AssignIfMissingAsync(user.Id, RbacCatalog.UserRole, ct);
                }

                await transaction.CommitAsync(ct);

                if (secret is not null)
                {
                    await SendSecretAsync(normalizedEmail, method, secret, ct);
                    RegistrationAudit.RegistrationAttempt(logger, emailRef, "success");
                    return new RegisterResult.ConfirmationRequired(challenge!.Id, method);
                }

                RegistrationAudit.RegistrationAttempt(logger, emailRef, "success");
                return new RegisterResult.Active(user.Id, user.Email);
            }
            catch (UniqueConstraintViolationException)
            {
                // Отдельный RollbackAsync не нужен: dispose транзакции без commit сам её откатывает (см. ITransaction).
                // Транзакцию закрываем здесь, до повторного запроса ниже, а не в конце блока await using.
                await transaction.DisposeAsync();
                unitOfWork.DiscardChanges();
                var conflictingUser = await users.FindByEmailAsync(normalizedEmail, ct);
                if (conflictingUser is null)
                {
                    throw;
                }

                RegistrationAudit.RegistrationAttempt(logger, emailRef, "failure");
                return RegisterResult.Conflict.Instance;
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            RegistrationAudit.RegistrationAttempt(logger, emailRef, "failure");
            throw;
        }
    }

    public async Task<ResendResult> ResendAsync(string email, CancellationToken ct)
    {
        var normalizedEmail = EmailNormalizer.Normalize(email);
        var user = await users.FindByEmailAsync(normalizedEmail, ct);
        if (user is null || user.Status != UserStatus.Pending)
        {
            return ResendResult.NotFound.Instance;
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        var challenge = await challenges.LockByUserIdAsync(user.Id, ct);
        if (!await users.IsPendingAsync(user.Id, ct))
        {
            return ResendResult.NotFound.Instance;
        }

        var now = timeProvider.GetUtcNow();
        if (now - challenge.LastSentAt < ResendPause)
        {
            return ResendResult.TooSoon.Instance;
        }

        var secret = ChallengeSecretGenerator.Generate(challenge.Method);
        challenge.SecretHash = new SecretHasher(options.Value.HmacKey).Hash(secret);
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
        string? emailRef = null;
        try
        {
            await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
            var challenge = await challenges.LockByIdAsync(attemptId, ct);
            if (challenge is null)
            {
                RegistrationAudit.RegistrationConfirm(logger, emailRef, "failure");
                return ConfirmResult.Invalid.Instance;
            }

            var user = await users.FindByIdAsync(challenge.UserId, ct);
            emailRef = user is null ? null : audit.EmailRef(user.Email);
            if (user is null || challenge.Method != ChallengeMethod.Otp)
            {
                RegistrationAudit.RegistrationConfirm(logger, emailRef, "failure");
                return ConfirmResult.Invalid.Instance;
            }

            if (challenge.Attempts >= MaxOtpAttempts)
            {
                RegistrationAudit.RegistrationConfirm(logger, emailRef, "failure");
                return ConfirmResult.Exhausted.Instance;
            }

            if (challenge.ConsumedAt is not null)
            {
                RegistrationAudit.RegistrationConfirm(logger, emailRef, "failure");
                return ConfirmResult.Invalid.Instance;
            }

            var now = timeProvider.GetUtcNow();
            if (challenge.ExpiresAt <= now)
            {
                RegistrationAudit.RegistrationConfirm(logger, emailRef, "failure");
                return ConfirmResult.Invalid.Instance;
            }

            if (!new SecretHasher(options.Value.HmacKey).Matches(code, challenge.SecretHash))
            {
                // Раньше здесь были две почти одинаковые ветки (save, commit, audit, return), различавшиеся только
                // строкой ConsumedAt = now. Теперь различие — одно условие, а общий хвост записан один раз.
                // Последний допустимый промах закрывает challenge; следующий ввод получит Exhausted (проверка выше).
                challenge.Attempts++;
                if (challenge.Attempts >= MaxOtpAttempts)
                {
                    challenge.ConsumedAt = now;
                }

                await unitOfWork.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
                RegistrationAudit.RegistrationConfirm(logger, emailRef, "failure");
                return ConfirmResult.Invalid.Instance;
            }

            return await ActivateAsync(user, challenge, now, transaction, ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            RegistrationAudit.RegistrationConfirm(logger, emailRef, "failure");
            throw;
        }
    }

    public async Task<ConfirmResult> ConfirmTokenAsync(string token, CancellationToken ct)
    {
        string? emailRef = null;
        try
        {
            var secretHash = new SecretHasher(options.Value.HmacKey).Hash(token);
            await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
            var challenge = await challenges.LockMagicLinkBySecretHashAsync(secretHash, ct);
            var user = challenge is null ? null : await users.FindByIdAsync(challenge.UserId, ct);
            emailRef = user is null ? null : audit.EmailRef(user.Email);
            var now = timeProvider.GetUtcNow();
            if (challenge is null || user is null || challenge.ConsumedAt is not null || challenge.ExpiresAt <= now)
            {
                RegistrationAudit.RegistrationConfirm(logger, emailRef, "failure");
                return ConfirmResult.Invalid.Instance;
            }

            return await ActivateAsync(user, challenge, now, transaction, ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            RegistrationAudit.RegistrationConfirm(logger, emailRef, "failure");
            throw;
        }
    }

    private async Task<ConfirmResult> ActivateAsync(
        User user, RegistrationChallenge challenge, DateTimeOffset now, ITransaction transaction, CancellationToken ct)
    {
        if (!await users.TryActivateAsync(user.Id, now, ct))
        {
            RegistrationAudit.RegistrationConfirm(logger, audit.EmailRef(user.Email), "failure");
            return ConfirmResult.Invalid.Instance;
        }

        challenge.ConsumedAt = now;
        // same transaction as the activation; no-op before bootstrap
        await userRoles.AssignIfMissingAsync(user.Id, RbacCatalog.UserRole, ct);
        await unitOfWork.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        user.Status = UserStatus.Active;
        user.UpdatedAt = now;
        RegistrationAudit.RegistrationConfirm(logger, audit.EmailRef(user.Email), "success");
        return new ConfirmResult.Success(user);
    }

    // fragment keeps the token out of server logs and Referer; base64url needs no escaping
    private string BuildMagicLink(string token) => $"{options.Value.MagicLinkBaseUrl}#token={token}";

    private async Task SendSecretAsync(string email, ChallengeMethod method, string secret, CancellationToken ct)
    {
        // Сам адрес нужен только для отправки письма; в аудит уходит его отпечаток.
        var emailRef = audit.EmailRef(email);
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

            RegistrationAudit.RegistrationCodeSent(logger, emailRef, method.ToContractName(), "success");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            RegistrationAudit.RegistrationCodeSent(logger, emailRef, method.ToContractName(), "failure");
            throw new EmailDeliveryException(exception);
        }
    }
}
