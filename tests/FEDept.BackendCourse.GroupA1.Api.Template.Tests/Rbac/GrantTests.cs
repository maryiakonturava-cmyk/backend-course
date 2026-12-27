using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac;

public sealed class GrantTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly Guid RoleId = Guid.NewGuid();
    private static readonly Guid PermissionId = Guid.NewGuid();

    [Fact]
    public void Create_WithoutActions_IsAllActions()
    {
        var grant = Grant.Create(RoleId, PermissionId, [], Now);

        Assert.True(grant.AllActions);
        Assert.Empty(grant.Actions);
        Assert.Equal(Now, grant.CreatedAt);
    }

    [Fact]
    public void Create_WithActions_IsExplicitAndRowsPointToTheGrant()
    {
        var actionId = Guid.NewGuid();

        var grant = Grant.Create(RoleId, PermissionId, [actionId], Now);

        Assert.False(grant.AllActions);
        var row = Assert.Single(grant.Actions);
        Assert.Equal(grant.Id, row.GrantId);
        Assert.Equal(actionId, row.PermissionActionId);
    }

    [Fact]
    public void Change_DiffsRows_KeepsKeptRowInstances()
    {
        var (kept, dropped, added) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var grant = Grant.Create(RoleId, PermissionId, [kept, dropped], Now);
        var keptRow = grant.Actions.Single(row => row.PermissionActionId == kept);
        var otherRole = Guid.NewGuid();

        grant.Change(otherRole, PermissionId, new HashSet<Guid> { kept, added }, Now.AddMinutes(1));

        Assert.Equal(otherRole, grant.RoleId);
        Assert.False(grant.AllActions);
        Assert.Equal(Now.AddMinutes(1), grant.UpdatedAt);
        Assert.Same(keptRow, grant.Actions.Single(row => row.PermissionActionId == kept));
        Assert.Equal(new[] { kept, added }.Order(), grant.Actions.Select(row => row.PermissionActionId).Order());
        Assert.All(grant.Actions, row => Assert.Equal(grant.Id, row.GrantId));
    }

    [Fact]
    public void Change_ToNoActions_BecomesAllActions()
    {
        var grant = Grant.Create(RoleId, PermissionId, [Guid.NewGuid()], Now);

        grant.Change(RoleId, PermissionId, new HashSet<Guid>(), Now);

        Assert.True(grant.AllActions);
        Assert.Empty(grant.Actions);
    }
}
