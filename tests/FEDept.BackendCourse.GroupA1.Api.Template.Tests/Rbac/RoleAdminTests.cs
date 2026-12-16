using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;
using FEDept.BackendCourse.GroupA1.Api.Template.Tests.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac.RbacTestKit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac;

public sealed class RoleAdminTests(RegistrationTestFactory factory) : IClassFixture<RegistrationTestFactory>
{
    private const string Roles = "/admin/rbac/roles";

    [Fact]
    public async Task Create_NormalizesName_Returns201WithRepresentation()
    {
        var (client, cookie) = await AdminAsync();

        using var response = await SendAsync(client, HttpMethod.Post, Roles, cookie, new { name = "  Support.Team ", description = "  " });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(["createdAt", "description", "id", "name", "updatedAt"],
            body.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
        Assert.Equal("support.team", body.GetProperty("name").GetString());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("description").ValueKind);
        Assert.True(Guid.TryParse(body.GetProperty("id").GetString(), out _));
    }

    [Fact]
    public async Task Create_InvalidName_Returns400()
    {
        var (client, cookie) = await AdminAsync();

        foreach (var name in new[] { "", "1abc", "a b", new string('a', 65) })
        {
            using var response = await SendAsync(client, HttpMethod.Post, Roles, cookie, new { name });

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
    }

    [Fact]
    public async Task Create_DescriptionOver500_Returns400()
    {
        var (client, cookie) = await AdminAsync();

        using var response = await SendAsync(client, HttpMethod.Post, Roles, cookie,
            new { name = UniqueName("role"), description = new string('x', 501) });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.GetProperty("errors").TryGetProperty("description", out _));
    }

    [Fact]
    public async Task Create_DuplicateName_Returns409NameTaken_VersionUnchanged()
    {
        var (client, cookie) = await AdminAsync();
        var name = UniqueName("role");
        await CreateRoleAsync(client, cookie, name);
        var version = await GetVersionAsync(factory.Services);

        using var response = await SendAsync(client, HttpMethod.Post, Roles, cookie, new { name });

        await AssertErrorAsync(response, HttpStatusCode.Conflict, "name_taken");
        Assert.Equal(version, await GetVersionAsync(factory.Services));
    }

    [Fact]
    public async Task List_Returns200SortedByName()
    {
        var (client, cookie) = await AdminAsync();
        var later = await CreateRoleAsync(client, cookie, "z" + UniqueName("role"));
        var earlier = await CreateRoleAsync(client, cookie, "a" + UniqueName("role"));

        using var response = await SendAsync(client, HttpMethod.Get, Roles, cookie);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var names = (await response.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray()
            .Select(role => role.GetProperty("name").GetString()!)
            .ToList();
        Assert.Equal(names.Order(StringComparer.Ordinal), names);
        Assert.Contains(later.Name, names);
        Assert.Contains(earlier.Name, names);
    }

    [Fact]
    public async Task Replace_Returns200_UpdatesFields()
    {
        var (client, cookie) = await AdminAsync();
        var role = await CreateRoleAsync(client, cookie, UniqueName("role"));
        var newName = UniqueName("renamed");

        using var response = await SendAsync(client, HttpMethod.Put, $"{Roles}/{role.Id}", cookie,
            new { name = newName, description = " Handles tickets " });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(role.Id, body.GetProperty("id").GetGuid());
        Assert.Equal(newName, body.GetProperty("name").GetString());
        Assert.Equal("Handles tickets", body.GetProperty("description").GetString());
        Assert.True(body.GetProperty("updatedAt").GetDateTimeOffset() >= body.GetProperty("createdAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task Replace_UnknownId_Returns404()
    {
        var (client, cookie) = await AdminAsync();

        using var response = await SendAsync(client, HttpMethod.Put, $"{Roles}/{Guid.NewGuid()}", cookie, new { name = UniqueName("role") });

        await AssertErrorAsync(response, HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task Replace_ToTakenName_Returns409()
    {
        var (client, cookie) = await AdminAsync();
        var taken = await CreateRoleAsync(client, cookie, UniqueName("role"));
        var role = await CreateRoleAsync(client, cookie, UniqueName("role"));

        using var response = await SendAsync(client, HttpMethod.Put, $"{Roles}/{role.Id}", cookie, new { name = taken.Name });

        await AssertErrorAsync(response, HttpStatusCode.Conflict, "name_taken");
    }

    [Fact]
    public async Task Delete_Unused_Returns204()
    {
        var (client, cookie) = await AdminAsync();
        var role = await CreateRoleAsync(client, cookie, UniqueName("role"));

        using var response = await SendAsync(client, HttpMethod.Delete, $"{Roles}/{role.Id}", cookie);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        using var list = await SendAsync(client, HttpMethod.Get, Roles, cookie);
        Assert.DoesNotContain(role.Id.ToString(), await list.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Delete_WithUsersOrGrants_Returns409InUse()
    {
        var (client, cookie) = await AdminAsync();
        var userRoleId = await RoleIdAsync(RbacCatalog.UserRole);
        var version = await GetVersionAsync(factory.Services);

        using var response = await SendAsync(client, HttpMethod.Delete, $"{Roles}/{userRoleId}", cookie);

        await AssertErrorAsync(response, HttpStatusCode.Conflict, "in_use");
        Assert.Equal(version, await GetVersionAsync(factory.Services));
    }

    [Fact]
    public async Task Admin_InvalidGuidInPath_Returns400()
    {
        var (client, cookie) = await AdminAsync();

        using var replace = await SendAsync(client, HttpMethod.Put, $"{Roles}/not-a-guid", cookie, new { name = UniqueName("role") });
        using var delete = await SendAsync(client, HttpMethod.Delete, $"{Roles}/not-a-guid", cookie);

        Assert.Equal(HttpStatusCode.BadRequest, replace.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, delete.StatusCode);
    }

    [Fact]
    public async Task Admin_MalformedJson_Returns400()
    {
        var (client, cookie) = await AdminAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, Roles)
        {
            Content = new StringContent("{\"name\":", Encoding.UTF8, "application/json")
        };
        request.Headers.Add("Cookie", cookie);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task NonAdmin_Returns403_EvenForUnknownId()
    {
        var user = await CreateUserWithRolesAsync(factory.Services, RbacCatalog.UserRole);
        using var client = AuthTestKit.CreateClient(factory);
        var cookie = await AccessCookieAsync(client, user.Email);

        using var list = await SendAsync(client, HttpMethod.Get, Roles, cookie);
        using var replace = await SendAsync(client, HttpMethod.Put, $"{Roles}/{Guid.NewGuid()}", cookie, new { name = UniqueName("role") });

        await AssertErrorAsync(list, HttpStatusCode.Forbidden, "permission_denied");
        await AssertErrorAsync(replace, HttpStatusCode.Forbidden, "permission_denied");
    }

    [Fact]
    public async Task NoCookie_Returns401()
    {
        using var client = AuthTestKit.CreateClient(factory);

        using var response = await SendAsync(client, HttpMethod.Get, Roles, null);

        await AssertErrorAsync(response, HttpStatusCode.Unauthorized, "invalid_session");
    }

    [Fact]
    public async Task EachSuccessfulChange_IncrementsVersionByOne()
    {
        var (client, cookie) = await AdminAsync();
        var start = await GetVersionAsync(factory.Services);

        var role = await CreateRoleAsync(client, cookie, UniqueName("role"));
        Assert.Equal(start + 1, await GetVersionAsync(factory.Services));

        using (var replace = await SendAsync(client, HttpMethod.Put, $"{Roles}/{role.Id}", cookie, new { name = UniqueName("role") }))
        {
            Assert.Equal(HttpStatusCode.OK, replace.StatusCode);
        }

        Assert.Equal(start + 2, await GetVersionAsync(factory.Services));

        using (var delete = await SendAsync(client, HttpMethod.Delete, $"{Roles}/{role.Id}", cookie))
        {
            Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        }

        Assert.Equal(start + 3, await GetVersionAsync(factory.Services));
    }

    [Fact]
    public async Task Preflight_PutAndDeleteFromFrontendOrigin_AreAllowed()
    {
        const string frontend = "https://app.example.test";
        using var app = factory.WithSettings(new Dictionary<string, string?> { ["Frontend:Origin"] = frontend });
        using var client = AuthTestKit.CreateClient(app);

        foreach (var method in new[] { "PUT", "DELETE" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Options, $"{Roles}/{Guid.NewGuid()}");
            request.Headers.Add("Origin", frontend);
            request.Headers.Add("Access-Control-Request-Method", method);

            using var response = await client.SendAsync(request);

            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            Assert.Equal(frontend, Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
            Assert.Contains(method, string.Join(',', response.Headers.GetValues("Access-Control-Allow-Methods")), StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    public async Task CrossOriginChange_WithoutCsrfHeader_Returns403CsrfRejected_VersionUnchanged(string method)
    {
        var (client, cookie) = await AdminAsync();
        var (roleId, name) = await CreateRoleAsync(client, cookie, UniqueName("role"));
        var version = await GetVersionAsync(factory.Services);
        using var request = new HttpRequestMessage(new HttpMethod(method), $"{Roles}/{roleId}")
        {
            Content = method == "PUT" ? JsonContent.Create(new { name = UniqueName("role") }) : null
        };
        request.Headers.Add("Cookie", cookie);
        request.Headers.Add("Origin", "https://evil.example.test");

        using var response = await client.SendAsync(request);

        await AssertErrorAsync(response, HttpStatusCode.Forbidden, "csrf_rejected");
        Assert.Equal(version, await GetVersionAsync(factory.Services));
        Assert.Equal(roleId, await RoleIdAsync(name));
    }

    private async Task<(HttpClient Client, string Cookie)> AdminAsync()
    {
        var admin = await EnsureAdminAsync(factory.Services);
        var client = AuthTestKit.CreateClient(factory);
        return (client, await AccessCookieAsync(client, admin.Email));
    }

    private static async Task<(Guid Id, string Name)> CreateRoleAsync(HttpClient client, string cookie, string name)
    {
        using var response = await SendAsync(client, HttpMethod.Post, Roles, cookie, new { name });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return (body.GetProperty("id").GetGuid(), body.GetProperty("name").GetString()!);
    }

    private async Task<Guid> RoleIdAsync(string name)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<Infrastructure.Persistence.AppDbContext>().Roles
            .Where(role => role.Name == name)
            .Select(role => role.Id)
            .SingleAsync();
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }
}
