using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac;

public sealed class RbacPolicySnapshotTests
{
    private static readonly Guid ReaderRole = Guid.NewGuid();
    private static readonly Guid WriterRole = Guid.NewGuid();

    [Fact]
    public void Allows_WhenOneOfSeveralRolesGrantsAction()
    {
        var users = NewPermission("users", "read", "update");
        var snapshot = RbacPolicySnapshot.Create(1, [users],
            [ExplicitGrant(ReaderRole, users, "read"), ExplicitGrant(WriterRole, users, "update")]);

        Assert.True(snapshot.Allows([ReaderRole, WriterRole], "users", "update"));
        Assert.False(snapshot.Allows([ReaderRole], "users", "update"));
    }

    [Fact]
    public void Denies_UserWithoutRoles()
    {
        var users = NewPermission("users", "read");
        var snapshot = RbacPolicySnapshot.Create(1, [users], [AllActionsGrant(ReaderRole, users)]);

        Assert.False(snapshot.Allows([], "users", "read"));
    }

    [Fact]
    public void Denies_UnknownPermission()
    {
        var users = NewPermission("users", "read");
        var snapshot = RbacPolicySnapshot.Create(1, [users], [AllActionsGrant(ReaderRole, users)]);

        Assert.False(snapshot.Allows([ReaderRole], "orders", "read"));
    }

    [Fact]
    public void Denies_UnknownAction()
    {
        var users = NewPermission("users", "read");
        var snapshot = RbacPolicySnapshot.Create(1, [users], [AllActionsGrant(ReaderRole, users)]);

        Assert.False(snapshot.Allows([ReaderRole], "users", "delete"));
    }

    [Fact]
    public void AllActionsGrant_AllowsEveryActionOfPermission()
    {
        var users = NewPermission("users", "read", "update", "delete");
        var snapshot = RbacPolicySnapshot.Create(1, [users], [AllActionsGrant(ReaderRole, users)]);

        Assert.True(snapshot.Allows([ReaderRole], "users", "read"));
        Assert.True(snapshot.Allows([ReaderRole], "users", "update"));
        Assert.True(snapshot.Allows([ReaderRole], "users", "delete"));
    }

    [Fact]
    public void AllActionsGrant_IncludesActionAddedLater()
    {
        var users = NewPermission("users", "read");
        var grant = AllActionsGrant(ReaderRole, users);
        var before = RbacPolicySnapshot.Create(1, [users], [grant]);

        users.Actions.Add(new PermissionAction { Id = Guid.NewGuid(), PermissionId = users.Id, Name = "list" });
        var after = RbacPolicySnapshot.Create(2, [users], [grant]);

        Assert.False(before.Allows([ReaderRole], "users", "list"));
        Assert.True(after.Allows([ReaderRole], "users", "list"));
        Assert.Equal(2, after.Version);
    }

    [Fact]
    public void ExplicitGrant_AllowsOnlyListedActions()
    {
        var users = NewPermission("users", "read", "update", "delete");
        var snapshot = RbacPolicySnapshot.Create(1, [users], [ExplicitGrant(ReaderRole, users, "read", "update")]);

        Assert.True(snapshot.Allows([ReaderRole], "users", "read"));
        Assert.True(snapshot.Allows([ReaderRole], "users", "update"));
        Assert.False(snapshot.Allows([ReaderRole], "users", "delete"));
    }

    [Fact]
    public void Create_Throws_WhenGrantActionBelongsToOtherPermission()
    {
        var users = NewPermission("users", "read");
        var orders = NewPermission("orders", "read");
        var grant = ExplicitGrant(ReaderRole, users, "read");
        grant.Actions[0].PermissionActionId = orders.Actions[0].Id;

        AssertInconsistent(() => RbacPolicySnapshot.Create(1, [users, orders], [grant]));
    }

    [Fact]
    public void Create_Throws_WhenAllActionsHasRows()
    {
        var users = NewPermission("users", "read");
        var grant = ExplicitGrant(ReaderRole, users, "read");
        grant.AllActions = true;

        AssertInconsistent(() => RbacPolicySnapshot.Create(1, [users], [grant]));
    }

    [Fact]
    public void Create_Throws_WhenExplicitGrantHasNoRows()
    {
        var users = NewPermission("users", "read");
        var grant = AllActionsGrant(ReaderRole, users);
        grant.AllActions = false;

        AssertInconsistent(() => RbacPolicySnapshot.Create(1, [users], [grant]));
    }

    [Fact]
    public void Create_Throws_WhenGrantPermissionMissing()
    {
        var users = NewPermission("users", "read");

        AssertInconsistent(() => RbacPolicySnapshot.Create(1, [], [AllActionsGrant(ReaderRole, users)]));
    }

    private static void AssertInconsistent(Action create)
    {
        var exception = Assert.Throws<InvalidOperationException>(create);
        Assert.Equal("RBAC policy is inconsistent.", exception.Message);
    }

    private static Permission NewPermission(string name, params string[] actions)
    {
        var id = Guid.NewGuid();
        return new Permission
        {
            Id = id,
            Name = name,
            Actions = [.. actions.Select(action => new PermissionAction { Id = Guid.NewGuid(), PermissionId = id, Name = action })]
        };
    }

    private static Grant AllActionsGrant(Guid roleId, Permission permission) =>
        new() { Id = Guid.NewGuid(), RoleId = roleId, PermissionId = permission.Id, AllActions = true };

    private static Grant ExplicitGrant(Guid roleId, Permission permission, params string[] actions)
    {
        var id = Guid.NewGuid();
        return new Grant
        {
            Id = id,
            RoleId = roleId,
            PermissionId = permission.Id,
            AllActions = false,
            Actions = [.. actions.Select(action => new GrantAction
            {
                GrantId = id,
                PermissionActionId = permission.Actions.Single(item => item.Name == action).Id
            })]
        };
    }
}
