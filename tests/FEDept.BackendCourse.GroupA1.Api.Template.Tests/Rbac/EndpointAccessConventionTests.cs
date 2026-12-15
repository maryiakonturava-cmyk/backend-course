using FEDept.BackendCourse.GroupA1.Api.Template.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac;

public sealed class EndpointAccessConventionTests(RegistrationTestFactory factory) : IClassFixture<RegistrationTestFactory>
{
    [Fact]
    public void EveryEndpoint_IsPublicOrRequiresPermission()
    {
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .Where(endpoint => endpoint.Metadata.GetMetadata<ControllerActionDescriptor>()?.ControllerTypeInfo.Assembly
                != typeof(EndpointAccessConventionTests).Assembly)
            .ToList();

        Assert.NotEmpty(endpoints);
        var undeclared = endpoints
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null
                && !endpoint.Metadata.OfType<IAuthorizationRequirementData>()
                    .SelectMany(data => data.GetRequirements())
                    .OfType<PermissionRequirement>()
                    .Any())
            .Select(endpoint => endpoint.DisplayName)
            .ToList();
        Assert.Empty(undeclared);
    }
}
