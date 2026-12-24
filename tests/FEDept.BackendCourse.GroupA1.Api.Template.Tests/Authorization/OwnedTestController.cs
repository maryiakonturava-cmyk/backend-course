using System.Collections.Concurrent;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Audit;
using FEDept.BackendCourse.GroupA1.Api.Template.Authorization;
using FEDept.BackendCourse.GroupA1.Api.Template.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Authorization;

// the reference for a handler with an owner rule: load, 404, compare the owner, 403
[ApiController]
[Route("test/owned")]
public sealed class OwnedTestController(RbacAudit audit) : ControllerBase
{
    private static readonly ConcurrentDictionary<Guid, int> Lookups = new();

    public static ConcurrentDictionary<Guid, Guid> Owners { get; } = new();

    public static int LookupsFor(Guid resourceId) => Lookups.GetValueOrDefault(resourceId);

    [HttpGet("{resourceId}")]
    [RequirePermission("users", "read")]
    public IActionResult Get(Guid resourceId)
    {
        Lookups.AddOrUpdate(resourceId, 1, (_, count) => count + 1);
        if (!Owners.TryGetValue(resourceId, out var ownerId))
        {
            return NotFound(ErrorResponses.NotFound);
        }

        var userId = Guid.Parse(User.FindFirst("sub")!.Value);
        if (ownerId != userId)
        {
            audit.OwnershipDenied(userId, HttpContext.GetEndpoint()?.DisplayName, resourceId);
            return StatusCode(StatusCodes.Status403Forbidden, ErrorResponses.OwnershipDenied);
        }

        return Ok();
    }
}
