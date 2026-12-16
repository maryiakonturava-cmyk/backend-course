using FEDept.BackendCourse.GroupA1.Api.Template.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac;

public sealed class EndpointAccessConventionTests(RegistrationTestFactory factory) : IClassFixture<RegistrationTestFactory>
{
    [Fact]
    public void EveryEndpoint_HasValidDeclaration()
    {
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .Where(endpoint => endpoint.Metadata.GetMetadata<ControllerActionDescriptor>()?.ControllerTypeInfo.Assembly
                != typeof(EndpointAccessConventionTests).Assembly)
            .ToList();

        Assert.NotEmpty(endpoints);
        var invalid = endpoints
            .Where(endpoint => RouteAccess.FindError(endpoint) is not null)
            .Select(endpoint => endpoint.DisplayName)
            .ToList();
        Assert.Empty(invalid);
    }
}
