using FEDept.BackendCourse.GroupA1.Api.Template.Application.Authentication;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Email;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Registration;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Security;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Users;
using Microsoft.Extensions.Options;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Tests;

internal sealed class RegistrationRepositoryDouble : IRegistrationRepository
{
    public User? ExistingUser { get; set; }
    public User? CreatedUser { get; private set; }
    public RegistrationChallenge? CreatedChallenge { get; private set; }
    public string? SearchedEmail { get; private set; }
    public bool CreateSucceeds { get; set; } = true;
    public Task<User?> FindUserByEmailAsync(string normalizedEmail, CancellationToken ct)
    {
        SearchedEmail = normalizedEmail;
        return Task.FromResult(ExistingUser);
    }

    public Task<bool> TryCreateAsync(User user, RegistrationChallenge? challenge, CancellationToken ct)
    {
        CreatedUser = user;
        CreatedChallenge = challenge;
        return Task.FromResult(CreateSucceeds);
    }

    public Task<User?> FindUserByIdAsync(Guid userId, CancellationToken ct) => throw new NotSupportedException();
    public Task<bool> IsPendingAsync(Guid userId, CancellationToken ct) => throw new NotSupportedException();
    public Task<RegistrationChallenge> LockChallengeByUserAsync(Guid userId, CancellationToken ct) => throw new NotSupportedException();
    public Task<RegistrationChallenge?> LockChallengeByIdAsync(Guid attemptId, CancellationToken ct) => throw new NotSupportedException();
    public Task<RegistrationChallenge?> LockMagicLinkChallengeAsync(string secretHash, CancellationToken ct) => throw new NotSupportedException();
    public Task<bool> TryActivateAsync(Guid userId, DateTimeOffset now, CancellationToken ct) => throw new NotSupportedException();
}

internal sealed class LoginRepositoryDouble : ILoginRepository
{
    public User? User { get; set; }
    public Exception? Failure { get; set; }
    public string? SearchedEmail { get; private set; }
    public Task<User?> FindCredentialsAsync(string normalizedEmail, CancellationToken ct)
    {
        SearchedEmail = normalizedEmail;
        return Failure is null ? Task.FromResult(User) : Task.FromException<User?>(Failure);
    }

    public Task<bool> IsActiveUserAsync(Guid userId, CancellationToken ct) => Task.FromResult(User?.Id == userId && User.Status == UserStatus.Active);
    public Task<Guid?> FindChallengeOwnerAsync(Guid attemptId, CancellationToken ct) => throw new NotSupportedException();
    public Task<DateTimeOffset?> FindLastActiveChallengeTimeAsync(Guid userId, CancellationToken ct) => throw new NotSupportedException();
    public Task<User?> LockUserAsync(Guid userId, CancellationToken ct) => throw new NotSupportedException();
    public Task<LoginChallenge?> LockChallengeAsync(Guid attemptId, CancellationToken ct) => throw new NotSupportedException();
    public Task<LoginChallenge?> LockActiveChallengeAsync(Guid userId, CancellationToken ct) => throw new NotSupportedException();
    public void AddChallenge(LoginChallenge challenge) => throw new NotSupportedException();
}

internal sealed class PasswordHasherDouble : IPasswordHasher
{
    public string DummyHash => "dummy-hash";
    public string? VerifiedHash { get; private set; }
    public bool Valid { get; set; } = true;
    public string Hash(string password) => "hashed:" + password;
    public bool Verify(string password, string hash)
    {
        VerifiedHash = hash;
        return Valid;
    }
}

internal sealed class ChallengeSecretsDouble : IChallengeSecrets
{
    public string Generate(ChallengeMethod method) => "secret";
    public string Hash(string secret, string key) => "secret-hash";
    public bool Matches(string secret, string hash, string key) => throw new NotSupportedException();
}

internal sealed class EmailSenderDouble : IEmailSender, ILoginEmailSender
{
    public List<(string Email, string Secret)> Sent { get; } = [];
    public Exception? Failure { get; set; }
    public Task SendOtpAsync(string email, string code, CancellationToken ct)
    {
        if (Failure is not null)
        {
            return Task.FromException(Failure);
        }

        Sent.Add((email, code));
        return Task.CompletedTask;
    }

    public Task SendMagicLinkAsync(string email, string link, CancellationToken ct) => SendOtpAsync(email, link, ct);
    public Task SendLoginOtpAsync(string email, string code, CancellationToken ct) => throw new NotSupportedException();
    public Task SendLoginMagicLinkAsync(string email, string link, CancellationToken ct) => throw new NotSupportedException();
}

internal sealed class UnitOfWorkDouble : IUnitOfWork
{
    public Task<IAuthTransaction> BeginTransactionAsync(CancellationToken ct) => throw new NotSupportedException();
    public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    public Task CommitTransactionAsync(CancellationToken ct) => throw new NotSupportedException();
}

internal sealed class TokenServiceDouble : ITokenService
{
    public TokenPair Pair { get; } = new("access", "refresh");
    public TokenValidation Validation { get; set; } = new TokenValidation.Fail("malformed");
    public Guid? IssuedFor { get; private set; }
    public TokenPair Issue(Guid userId)
    {
        IssuedFor = userId;
        return Pair;
    }

    public Task<TokenValidation> ValidateAsync(string? token, TokenUse use) => Task.FromResult(Validation);
}

internal sealed class FailedLoginLimiterDouble : IFailedLoginLimiter
{
    public int? Wait { get; set; }
    public int Releases { get; private set; }
    public Guid AttemptId { get; } = Guid.NewGuid();
    public Guid? ReleasedAttemptId { get; private set; }
    public int? TryBeginAttempt(string emailRef, string clientIp, out Guid attemptId)
    {
        attemptId = AttemptId;
        return Wait;
    }

    public void Release(string emailRef, string clientIp, Guid attemptId)
    {
        Releases++;
        ReleasedAttemptId = attemptId;
    }
}

internal sealed class LoginOptionsSnapshot(LoginOptions value) : IOptionsSnapshot<LoginOptions>
{
    public LoginOptions Value => value;
    public LoginOptions Get(string? name) => value;
}
