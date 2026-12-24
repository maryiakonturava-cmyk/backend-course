using Microsoft.AspNetCore.Authorization;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Authorization;

// lets a request that carries this header reach the handler without a session; the handler must check the receipt.
// an AuthorizeAttribute, so a request without a receipt and a session gets the 401 challenge
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class AcceptReceiptAttribute(string headerName) : AuthorizeAttribute, IAuthorizationRequirementData
{
    public string HeaderName { get; } = headerName;

    public IEnumerable<IAuthorizationRequirement> GetRequirements() => [new ReceiptRequirement()];
}

// stops a signed-in user without a receipt: [Authorize] alone would let any of them in
public sealed class ReceiptRequirement : IAuthorizationRequirement;
