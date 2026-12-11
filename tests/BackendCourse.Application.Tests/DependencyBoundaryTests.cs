using FEDept.BackendCourse.GroupA1.Api.Template.Application.Authentication;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Registration;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Tests;

public sealed class DependencyBoundaryTests
{
    [Fact]
    public void Application_DoesNotReferenceInfrastructureApiOrPersistenceFrameworks()
    {
        var references = typeof(RegistrationService).Assembly.GetReferencedAssemblies();

        Assert.DoesNotContain(references, reference =>
            reference.Name!.Contains("Infrastructure", StringComparison.Ordinal) ||
            reference.Name.EndsWith(".Api", StringComparison.Ordinal) ||
            reference.Name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal) ||
            reference.Name.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal) ||
            reference.Name.StartsWith("Npgsql", StringComparison.Ordinal) ||
            reference.Name.StartsWith("BCrypt", StringComparison.Ordinal) ||
            reference.Name.StartsWith("MailKit", StringComparison.Ordinal) ||
            reference.Name.StartsWith("MimeKit", StringComparison.Ordinal) ||
            reference.Name.StartsWith("Microsoft.IdentityModel", StringComparison.Ordinal));
        Assert.Same(typeof(RegistrationService).Assembly, typeof(LoginService).Assembly);
    }

    [Theory]
    [InlineData(typeof(RegistrationService))]
    [InlineData(typeof(LoginService))]
    public void ServiceDependencies_AreApplicationPortsOrOptionsOrLogging(Type service)
    {
        var constructor = Assert.Single(service.GetConstructors());
        Assert.All(constructor.GetParameters(), parameter =>
        {
            var type = parameter.ParameterType;
            Assert.True(type.Assembly == service.Assembly ||
                type.Namespace == "Microsoft.Extensions.Options" ||
                type.Namespace == "Microsoft.Extensions.Logging", $"Unexpected dependency: {type.FullName}");
        });
    }
}
