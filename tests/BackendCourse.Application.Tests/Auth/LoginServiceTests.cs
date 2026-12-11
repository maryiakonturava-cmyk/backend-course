using FEDept.BackendCourse.GroupA1.Api.Template.Application.Authentication;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Users;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Tests.Auth;

public sealed class LoginServiceTests
{
    private readonly LoginRepositoryDouble _repository = new();
    private readonly PasswordHasherDouble _passwords = new();
    private readonly FailedLoginLimiterDouble _limiter = new();
    private readonly TokenServiceDouble _tokens = new();

    private LoginService Create()
    {
        var options = new LoginOptionsSnapshot(new LoginOptions
        {
            ConfirmationEnabled = false,
            AuditHmacKey = new string('a', 32)
        });
        return new LoginService(_repository, new UnitOfWorkDouble(), _passwords, new ChallengeSecretsDouble(),
            options, _tokens, _limiter, new EmailSenderDouble(), new AuthAudit(NullLogger<AuthAudit>.Instance, options));
    }

    [Fact]
    public async Task Login_RateLimited_DoesNotReadCredentialsOrHashPassword()
    {
        _limiter.Wait = 42;

        var result = Assert.IsType<LoginResult.TooManyRequests>(await Create().LoginAsync("person@example.com", "password", "127.0.0.1", default));

        Assert.Equal(42, result.RetryAfterSeconds);
        Assert.Null(_repository.SearchedEmail);
        Assert.Null(_passwords.VerifiedHash);
        Assert.Equal(0, _limiter.Releases);
        Assert.Null(_tokens.IssuedFor);
    }

    [Fact]
    public async Task Login_UnknownUser_VerifiesDummyHashAndKeepsFailureSlot()
    {
        Assert.IsType<LoginResult.InvalidCredentials>(await Create().LoginAsync(" PERSON@Example.COM ", "password", "127.0.0.1", default));
        Assert.Equal("person@example.com", _repository.SearchedEmail);
        Assert.Equal(_passwords.DummyHash, _passwords.VerifiedHash);
        Assert.Equal(0, _limiter.Releases);
        Assert.Null(_tokens.IssuedFor);
    }

    [Theory]
    [InlineData(UserStatus.Pending, true)]
    [InlineData(UserStatus.Active, false)]
    public async Task Login_InactiveOrWrongPassword_KeepsFailureSlot(UserStatus status, bool passwordValid)
    {
        _repository.User = new User { Id = Guid.NewGuid(), Status = status, PasswordHash = "stored-hash" };
        _passwords.Valid = passwordValid;

        Assert.IsType<LoginResult.InvalidCredentials>(await Create().LoginAsync("person@example.com", "password", "127.0.0.1", default));
        Assert.Equal("stored-hash", _passwords.VerifiedHash);
        Assert.Equal(0, _limiter.Releases);
        Assert.Null(_tokens.IssuedFor);
    }

    [Fact]
    public async Task Login_RepositoryFails_ReleasesReservedSlotAndRethrows()
    {
        _repository.Failure = new InvalidOperationException("database unavailable");

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Create().LoginAsync("person@example.com", "password", "127.0.0.1", default));

        Assert.Same(_repository.Failure, error);
        Assert.Equal(1, _limiter.Releases);
        Assert.Equal(_limiter.AttemptId, _limiter.ReleasedAttemptId);
        Assert.Null(_tokens.IssuedFor);
    }

    [Fact]
    public async Task Login_ActiveUser_ReleasesSlotAndIssuesTokens()
    {
        _repository.User = new User { Id = Guid.NewGuid(), Status = UserStatus.Active, PasswordHash = "stored-hash" };

        var result = Assert.IsType<LoginResult.SignedIn>(await Create().LoginAsync("person@example.com", "password", "127.0.0.1", default));

        Assert.Same(_tokens.Pair, result.Tokens);
        Assert.Equal(_repository.User.Id, _tokens.IssuedFor);
        Assert.Equal(1, _limiter.Releases);
        Assert.Equal(_limiter.AttemptId, _limiter.ReleasedAttemptId);
    }

    [Fact]
    public async Task Refresh_InvalidToken_DoesNotIssueTokens()
    {
        Assert.Null(await Create().RefreshAsync("invalid", default));
        Assert.Null(_tokens.IssuedFor);
    }

    [Theory]
    [InlineData(UserStatus.Active, true)]
    [InlineData(UserStatus.Pending, false)]
    public async Task Refresh_ValidToken_RequiresActiveUser(UserStatus status, bool succeeds)
    {
        _repository.User = new User { Id = Guid.NewGuid(), Status = status };
        _tokens.Validation = new TokenValidation.Ok(_repository.User.Id);

        var result = await Create().RefreshAsync("refresh", default);

        Assert.Equal(succeeds, result is not null);
        Assert.Equal(succeeds ? _repository.User.Id : (Guid?)null, _tokens.IssuedFor);
        if (succeeds)
        {
            Assert.Same(_tokens.Pair, result);
        }
    }
}
