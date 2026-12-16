using FEDept.BackendCourse.GroupA1.Api.Template.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Authorization;

public sealed class RouteAccessTests
{
    public static TheoryData<string, object[]> Valid => new()
    {
        { "public", [new AllowAnonymousAttribute()] },
        { "permission", [new RequirePermissionAttribute("users", "read")] },
        { "permission in mixed case", [new RequirePermissionAttribute("USERS", "Read")] },
        { "permission unknown to the policy", [new RequirePermissionAttribute("unknown.thing", "read")] },
        { "receipt", [new AcceptReceiptAttribute("Test-Receipt")] },
        { "receipt and permission", [new AcceptReceiptAttribute("Test-Receipt"), new RequirePermissionAttribute("users", "delete")] }
    };

    public static TheoryData<string, object[]> Invalid => new()
    {
        { "nothing", [] },
        { "bare authorize", [new AuthorizeAttribute()] },
        { "public and bare authorize", [new AllowAnonymousAttribute(), new AuthorizeAttribute()] },
        { "public and permission", [new AllowAnonymousAttribute(), new RequirePermissionAttribute("users", "read")] },
        { "permission and roles", [new RequirePermissionAttribute("users", "read"), new AuthorizeAttribute { Roles = "admin" }] },
        { "permission and named policy", [new RequirePermissionAttribute("users", "read"), new AuthorizeAttribute("admins")] },
        { "two permissions", [new RequirePermissionAttribute("users", "read"), new RequirePermissionAttribute("users", "update")] },
        { "permission with a space", [new RequirePermissionAttribute(" users", "read")] },
        { "empty action", [new RequirePermissionAttribute("users", "")] },
        { "receipt without a header", [new AcceptReceiptAttribute("")] },
        { "two receipts", [new AcceptReceiptAttribute("Test-Receipt"), new AcceptReceiptAttribute("Other-Receipt")] },
        { "public and receipt", [new AllowAnonymousAttribute(), new AcceptReceiptAttribute("Test-Receipt")] }
    };

    [Theory]
    [MemberData(nameof(Valid))]
    public void FindError_ValidDeclaration_ReturnsNull(string declaration, object[] metadata) =>
        Assert.True(FindError(metadata) is null, declaration);

    [Theory]
    [MemberData(nameof(Invalid))]
    public void FindError_InvalidDeclaration_ReturnsReason(string declaration, object[] metadata) =>
        Assert.False(string.IsNullOrEmpty(FindError(metadata)), declaration);

    private static string? FindError(object[] metadata) =>
        RouteAccess.FindError(new Endpoint(null, new EndpointMetadataCollection(metadata), "test"));
}
