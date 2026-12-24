using System.Net;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;
using FEDept.BackendCourse.GroupA1.Api.Template.Tests.Auth;
using Xunit;
using static FEDept.BackendCourse.GroupA1.Api.Template.Tests.Authorization.AuthorizationTestKit;
using static FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac.RbacTestKit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Authorization;

public sealed class OwnershipTests(RegistrationTestFactory factory) : IClassFixture<RegistrationTestFactory>
{
    private readonly CapturingLoggerProvider _logs = new();

    [Fact]
    public async Task Owner_Returns200()
    {
        var user = await CreateUserWithRolesAsync(factory.Services, RbacCatalog.UserRole);

        using var response = await GetAsync(user.Id, NewResource(user.Id));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task OtherOwner_Returns403OwnershipDenied()
    {
        var user = await CreateUserWithRolesAsync(factory.Services, RbacCatalog.UserRole);
        var resourceId = NewResource(Guid.NewGuid());

        using var response = await GetAsync(user.Id, resourceId);

        await AssertErrorAsync(response, HttpStatusCode.Forbidden, "ownership_denied");
        Assert.Single(_logs.Messages, line =>
            line.Contains($"EventName=OwnershipDenied ActorUserId={user.Id}", StringComparison.Ordinal)
            && line.Contains($"ResourceId={resourceId}", StringComparison.Ordinal)
            && line.Contains("Category=ownership_denied", StringComparison.Ordinal));
    }

    [Fact]
    public async Task MissingResource_Returns404()
    {
        var user = await CreateUserWithRolesAsync(factory.Services, RbacCatalog.UserRole);

        using var response = await GetAsync(user.Id, Guid.NewGuid());

        await AssertErrorAsync(response, HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task NoPermission_RealAndUnknownId_SameResponse()
    {
        var user = await CreateUserWithRolesAsync(factory.Services);
        var realId = NewResource(Guid.NewGuid());
        var unknownId = Guid.NewGuid();

        using var real = await GetAsync(user.Id, realId);
        using var unknown = await GetAsync(user.Id, unknownId);

        await AssertErrorAsync(real, HttpStatusCode.Forbidden, "permission_denied");
        Assert.Equal(HttpStatusCode.Forbidden, unknown.StatusCode);
        Assert.Equal(await real.Content.ReadAsStringAsync(), await unknown.Content.ReadAsStringAsync());
        Assert.Equal(0, OwnedTestController.LookupsFor(realId));
        Assert.Equal(0, OwnedTestController.LookupsFor(unknownId));
    }

    private static Guid NewResource(Guid ownerId)
    {
        var resourceId = Guid.NewGuid();
        OwnedTestController.Owners[resourceId] = ownerId;
        return resourceId;
    }

    private async Task<HttpResponseMessage> GetAsync(Guid userId, Guid resourceId)
    {
        using var app = factory.WithLogs(_logs);
        using var client = AuthTestKit.CreateClient(app);
        return await SendAsync(client, HttpMethod.Get, $"/test/owned/{resourceId}", factory.AccessCookie(userId));
    }
}
