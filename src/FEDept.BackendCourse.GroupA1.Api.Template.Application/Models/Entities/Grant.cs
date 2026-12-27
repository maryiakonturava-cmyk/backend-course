namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;

public class Grant
{
    private readonly List<GrantAction> _actions = [];

    private Grant()
    {
    }

    public Guid Id { get; private set; }

    public Guid RoleId { get; private set; }

    public Guid PermissionId { get; private set; }

    // true exactly when Actions is empty; Create and Change keep the two in step
    public bool AllActions { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyList<GrantAction> Actions => _actions;

    // no action ids means all actions of the permission
    public static Grant Create(Guid roleId, Guid permissionId, IReadOnlyCollection<Guid> actionIds, DateTimeOffset now)
    {
        var grant = new Grant
        {
            Id = Guid.NewGuid(),
            RoleId = roleId,
            PermissionId = permissionId,
            AllActions = actionIds.Count == 0,
            CreatedAt = now,
            UpdatedAt = now
        };
        grant._actions.AddRange(actionIds.Select(id => new GrantAction(grant.Id, id)));
        return grant;
    }

    public void Change(Guid roleId, Guid permissionId, IReadOnlySet<Guid> actionIds, DateTimeOffset now)
    {
        RoleId = roleId;
        PermissionId = permissionId;
        AllActions = actionIds.Count == 0;
        UpdatedAt = now;
        // a diff, not clear-and-add: a new row with the key of a removed one would clash in the change tracker
        _actions.RemoveAll(action => !actionIds.Contains(action.PermissionActionId));
        var kept = _actions.Select(action => action.PermissionActionId).ToHashSet();
        _actions.AddRange(actionIds.Where(id => !kept.Contains(id)).Select(id => new GrantAction(Id, id)));
    }
}
