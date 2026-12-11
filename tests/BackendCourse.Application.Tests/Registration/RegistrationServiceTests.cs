using FEDept.BackendCourse.GroupA1.Api.Template.Application.Registration;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Security;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Users;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Tests.Registration;

public sealed class RegistrationServiceTests
{
    private readonly RegistrationRepositoryDouble _repository = new();
    private readonly EmailSenderDouble _sender = new();

    private RegistrationService Create(bool confirmation = false, ChallengeMethod method = ChallengeMethod.Otp) => new(
        _repository, new UnitOfWorkDouble(), new PasswordHasherDouble(), new ChallengeSecretsDouble(),
        Options.Create(new RegistrationOptions
        {
            ConfirmationEnabled = confirmation,
            ConfirmationMethod = method,
            MagicLinkBaseUrl = "https://app.example.test/confirm"
        }), _sender, NullLogger<RegistrationService>.Instance);

    [Fact]
    public async Task Register_WithoutConfirmation_NormalizesAndCreatesActiveUser()
    {
        var result = Assert.IsType<RegisterResult.Active>(await Create().RegisterAsync(" Person@Example.COM ", "password", default));

        var user = Assert.IsType<User>(_repository.CreatedUser);
        Assert.Equal("person@example.com", _repository.SearchedEmail);
        Assert.Equal("person@example.com", user.Email);
        Assert.Equal("hashed:password", user.PasswordHash);
        Assert.Equal(UserStatus.Active, user.Status);
        Assert.Equal(user.Id, result.Id);
        Assert.Equal(user.Email, result.Email);
        Assert.Null(_repository.CreatedChallenge);
        Assert.Empty(_sender.Sent);
    }

    [Theory]
    [InlineData(ChallengeMethod.Otp)]
    [InlineData(ChallengeMethod.MagicLink)]
    public async Task Register_WithConfirmation_CreatesPendingChallengeAndSendsSecret(ChallengeMethod method)
    {
        var result = Assert.IsType<RegisterResult.ConfirmationRequired>(await Create(true, method).RegisterAsync("person@example.com", "password", default));

        Assert.Equal(UserStatus.Pending, _repository.CreatedUser!.Status);
        var challenge = Assert.IsType<RegistrationChallenge>(_repository.CreatedChallenge);
        Assert.Equal(_repository.CreatedUser.Id, challenge.UserId);
        Assert.Equal(method, challenge.Method);
        Assert.Equal("secret-hash", challenge.SecretHash);
        Assert.Equal(challenge.Id, result.AttemptId);
        Assert.Equal(method, result.Method);
        Assert.Equal(RegistrationService.ChallengeLifetime, challenge.ExpiresAt - challenge.LastSentAt);
        var sent = Assert.Single(_sender.Sent);
        Assert.Equal("person@example.com", sent.Email);
        Assert.Contains("secret", sent.Secret, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Register_ExistingEmailOrConcurrentConflict_ReturnsConflictWithoutSending(bool existing)
    {
        _repository.ExistingUser = existing ? new User() : null;
        _repository.CreateSucceeds = false;

        var result = await Create(true).RegisterAsync("person@example.com", "password", default);

        Assert.IsType<RegisterResult.Conflict>(result);
        Assert.Empty(_sender.Sent);
        if (existing)
        {
            Assert.Null(_repository.CreatedUser);
        }
    }

    [Fact]
    public async Task Register_DeliveryFails_PreservesCreatedChallengeAndWrapsFailure()
    {
        _sender.Failure = new InvalidOperationException("mail unavailable");

        var error = await Assert.ThrowsAsync<EmailDeliveryException>(() => Create(true).RegisterAsync("person@example.com", "password", default));

        Assert.Same(_sender.Failure, error.InnerException);
        Assert.NotNull(_repository.CreatedChallenge);
        Assert.Equal(UserStatus.Pending, _repository.CreatedUser!.Status);
    }

    [Fact]
    public async Task Resend_UnknownEmail_ReturnsNotFoundWithoutTransaction()
    {
        Assert.IsType<ResendResult.NotFound>(await Create().ResendAsync(" PERSON@example.com ", default));
        Assert.Equal("person@example.com", _repository.SearchedEmail);
        Assert.Empty(_sender.Sent);
    }
}
