using System.Collections.Concurrent;
using FEDept.BackendCourse.GroupA1.Api.Template.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Authorization;

[ApiController]
[Route("test/receipts/{id}")]
public sealed class ReceiptTestController : ControllerBase
{
    public const string HeaderName = "Test-Receipt";

    // keyed by the requested id: test classes run in parallel, so a single counter would race
    private static readonly ConcurrentDictionary<Guid, int> Calls = new();

    public static int CallsFor(Guid id) => Calls.GetValueOrDefault(id);

    [HttpGet("both")]
    [HttpPost("both")]
    [AcceptReceipt(HeaderName)]
    [RequirePermission("users", "delete")]
    public IActionResult Both(Guid id) => Called(id);

    [HttpGet("only")]
    [AcceptReceipt(HeaderName)]
    public IActionResult Only(Guid id) => Called(id);

    private OkResult Called(Guid id)
    {
        Calls.AddOrUpdate(id, 1, (_, count) => count + 1);
        return Ok();
    }
}
