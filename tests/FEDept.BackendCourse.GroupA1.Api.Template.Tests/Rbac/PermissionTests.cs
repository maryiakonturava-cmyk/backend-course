using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac;

public sealed class PermissionTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_GivesEachActionAnIdAndThePermissionId()
    {
        var permission = Permission.Create(RbacName.Create("Users"), " ", ["read", "update"], Now);

        Assert.Equal("users", permission.Name);
        Assert.Null(permission.Description);
        Assert.Equal(["read", "update"], permission.Actions.Select(action => action.Name));
        Assert.All(permission.Actions, action =>
        {
            Assert.NotEqual(Guid.Empty, action.Id);
            Assert.Equal(permission.Id, action.PermissionId);
        });
    }

    [Fact]
    public void Change_KeepsIdsOfKeptActions_DropsMissing_AddsNewWithoutId()
    {
        var permission = Permission.Create(RbacName.Create("users"), null, ["read", "update"], Now);
        var readId = permission.Actions.Single(action => action.Name == "read").Id;

        permission.Change(RbacName.Create("people"), "People", new HashSet<string> { "read", "list" }, Now.AddMinutes(1));

        Assert.Equal("people", permission.Name);
        Assert.Equal("People", permission.Description);
        Assert.Equal(Now.AddMinutes(1), permission.UpdatedAt);
        Assert.Equal(readId, permission.Actions.Single(action => action.Name == "read").Id);
        Assert.Equal(Guid.Empty, permission.Actions.Single(action => action.Name == "list").Id);
        Assert.DoesNotContain(permission.Actions, action => action.Name == "update");
    }

    [Fact]
    public void ActionsNotIn_ReturnsTheActionsAChangeWouldDrop()
    {
        var permission = Permission.Create(RbacName.Create("users"), null, ["read", "update"], Now);

        Assert.Equal(["update"], permission.ActionsNotIn(new HashSet<string> { "read" }).Select(action => action.Name));
    }

    [Fact]
    public void FindActionIds_ReturnsIds_OrNullWhenAnActionIsUnknown()
    {
        var permission = Permission.Create(RbacName.Create("users"), null, ["read", "update"], Now);
        var readId = permission.Actions.Single(action => action.Name == "read").Id;

        Assert.Equal([readId], permission.FindActionIds(new HashSet<string> { "read" })!);
        Assert.Empty(permission.FindActionIds(new HashSet<string>())!);
        Assert.Null(permission.FindActionIds(new HashSet<string> { "read", "delete" }));
    }
}
