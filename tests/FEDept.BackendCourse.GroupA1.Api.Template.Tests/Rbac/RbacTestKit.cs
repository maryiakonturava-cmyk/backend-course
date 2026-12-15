using System.Net;
using System.Net.Http.Json;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Services;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence;
using FEDept.BackendCourse.GroupA1.Api.Template.Tests.Auth;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac;

internal static class RbacTestKit
{
    // adds RbacProtectedTestController to the app
    public static WebApplicationFactory<Program> WithTestControllers(this RegistrationTestFactory factory) =>
        factory.WithSettings(new Dictionary<string, string?>(), services =>
            services.AddControllers().AddApplicationPart(typeof(RbacProtectedTestController).Assembly));

    // idempotent per database: returns the admin holder, or creates one through bootstrap
    public static async Task<(Guid Id, string Email)> EnsureAdminAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var admin = await (
            from link in db.UserRoles
            join role in db.Roles on link.RoleId equals role.Id
            join user in db.Users on link.UserId equals user.Id
            where role.Name == RbacCatalog.AdminRole
            select new { user.Id, user.Email }).FirstOrDefaultAsync();
        if (admin is not null)
        {
            return (admin.Id, admin.Email);
        }

        var email = AuthTestKit.NewEmail();
        var id = await AuthTestKit.CreateUserAsync(services, email);
        var result = await scope.ServiceProvider.GetRequiredService<IRbacBootstrapService>()
            .BootstrapAsync(id, CancellationToken.None);
        Assert.Equal(RbacBootstrapResult.Completed, result);
        return (id, email);
    }

    // a role with no grants; bootstraps first so the configuration is not empty without an admin
    public static async Task<string> CreateRoleAsync(IServiceProvider services)
    {
        await EnsureAdminAsync(services);
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTimeOffset.UtcNow;
        var name = UniqueName("role");
        db.Roles.Add(new Role { Id = Guid.NewGuid(), Name = name, CreatedAt = now, UpdatedAt = now });
        await db.SaveChangesAsync();
        return name;
    }

    public static async Task<(Guid Id, string Email)> CreateUserWithRolesAsync(IServiceProvider services, params string[] roleNames)
    {
        await EnsureAdminAsync(services);
        var email = AuthTestKit.NewEmail();
        var id = await AuthTestKit.CreateUserAsync(services, email);
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var roleIds = await db.Roles.Where(role => roleNames.Contains(role.Name)).Select(role => role.Id).ToListAsync();
        Assert.Equal(roleNames.Length, roleIds.Count);
        db.UserRoles.AddRange(roleIds.Select(roleId => new UserRole { UserId = id, RoleId = roleId }));
        await db.SaveChangesAsync();
        return (id, email);
    }

    public static async Task<string> AccessCookieAsync(HttpClient client, string email)
    {
        using var login = await AuthTestKit.LoginAsync(client, email);
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        return $"access_token={AuthTestKit.CookieValue(login, "access_token")}";
    }

    public static Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, string? cookie,
        object? body = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (cookie is not null)
        {
            request.Headers.Add("Cookie", cookie);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return client.SendAsync(request);
    }

    public static async Task<long> GetVersionAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().RbacPolicyStates
            .Select(state => state.Version)
            .SingleAsync();
    }

    public static string UniqueName(string prefix) => prefix + Guid.NewGuid().ToString("N")[..20];
}
