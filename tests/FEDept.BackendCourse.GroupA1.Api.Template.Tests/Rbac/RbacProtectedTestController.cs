using System.Collections.Concurrent;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;
using FEDept.BackendCourse.GroupA1.Api.Template.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac;

[ApiController]
[Route("test/rbac")]
public sealed class RbacProtectedTestController(IUserRepository users) : ControllerBase
{
    // keyed by the requested id: test classes run in parallel, so a single counter would race
    private static readonly ConcurrentDictionary<Guid, int> Calls = new();

    public static int CallsFor(Guid userId) => Calls.GetValueOrDefault(userId);

    [HttpGet("users/{userId}")]
    [RequirePermission("users", "read")]
    public Task<IActionResult> GetUser(Guid userId, CancellationToken ct) => FindAsync(userId, ct);

    [HttpPost("users/{userId}")]
    [RequirePermission("users", "update")]
    public Task<IActionResult> UpdateUser(Guid userId, CancellationToken ct) => FindAsync(userId, ct);

    // mixed case on purpose: the requirement must normalize it
    [HttpGet("users")]
    [RequirePermission("USERS", "List")]
    public IActionResult ListUsers() => Ok();

    private async Task<IActionResult> FindAsync(Guid userId, CancellationToken ct)
    {
        Calls.AddOrUpdate(userId, 1, (_, count) => count + 1);
        return await users.FindByIdAsync(userId, ct) is null ? NotFound() : Ok();
    }
}
