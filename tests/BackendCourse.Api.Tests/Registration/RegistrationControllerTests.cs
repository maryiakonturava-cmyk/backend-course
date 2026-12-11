using FEDept.BackendCourse.GroupA1.Api.Template.Api.Contracts;
using FEDept.BackendCourse.GroupA1.Api.Template.Api.Controllers;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Registration;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Security;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Api.Tests.Registration;

public sealed class RegistrationControllerTests
{
    [Fact]
    public async Task Register_Active_MapsAccountAndForwardsRequestAndCancellation()
    {
        var id = Guid.NewGuid();
        var service = new RegistrationServiceDouble { Result = new RegisterResult.Active(id, "person@example.com") };
        var controller = new RegistrationController(service);
        using var cancellation = new CancellationTokenSource();

        var response = Assert.IsType<ObjectResult>(await controller.Register(new RegisterRequest("Person@example.com", "password"), cancellation.Token));

        Assert.Equal(201, response.StatusCode);
        Assert.Equal(new AccountResponse(id, "person@example.com", "active"), Assert.IsType<AccountResponse>(response.Value));
        Assert.Equal(("Person@example.com", "password", cancellation.Token), service.Request);
    }

    [Theory]
    [InlineData(ChallengeMethod.Otp)]
    [InlineData(ChallengeMethod.MagicLink)]
    public async Task Register_Confirmation_MapsAcceptedContract(ChallengeMethod method)
    {
        var id = Guid.NewGuid();
        var controller = new RegistrationController(new RegistrationServiceDouble { Result = new RegisterResult.ConfirmationRequired(id, method) });

        var response = Assert.IsType<AcceptedResult>(await controller.Register(new RegisterRequest("person@example.com", "password"), default));

        Assert.Equal(202, response.StatusCode);
        Assert.Equal(new ConfirmationRequiredResponse(true, method.ToContractName(), id, 600, 60),
            Assert.IsType<ConfirmationRequiredResponse>(response.Value));
    }

    [Fact]
    public async Task Register_Conflict_Maps409()
    {
        var controller = new RegistrationController(new RegistrationServiceDouble { Result = RegisterResult.Conflict.Instance });

        Assert.IsType<ConflictResult>(await controller.Register(new RegisterRequest("person@example.com", "password"), default));
    }

    [Fact]
    public async Task Register_EmailDeliveryFailure_Maps503()
    {
        var controller = new RegistrationController(new RegistrationServiceDouble { Failure = new EmailDeliveryException(new InvalidOperationException()) });

        var response = Assert.IsType<StatusCodeResult>(await controller.Register(new RegisterRequest("person@example.com", "password"), default));

        Assert.Equal(503, response.StatusCode);
    }

    private sealed class RegistrationServiceDouble : IRegistrationService
    {
        public RegisterResult Result { get; init; } = RegisterResult.Conflict.Instance;
        public Exception? Failure { get; init; }
        public (string Email, string Password, CancellationToken Ct) Request { get; private set; }
        public Task<RegisterResult> RegisterAsync(string email, string password, CancellationToken ct)
        {
            Request = (email, password, ct);
            return Failure is null ? Task.FromResult(Result) : Task.FromException<RegisterResult>(Failure);
        }

        public Task<ResendResult> ResendAsync(string email, CancellationToken ct) => throw new NotSupportedException();
        public Task<ConfirmResult> ConfirmOtpAsync(Guid attemptId, string code, CancellationToken ct) => throw new NotSupportedException();
        public Task<ConfirmResult> ConfirmTokenAsync(string token, CancellationToken ct) => throw new NotSupportedException();
    }
}
