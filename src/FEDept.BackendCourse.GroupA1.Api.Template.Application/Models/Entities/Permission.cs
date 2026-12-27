using FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;

public class Permission
{
    private readonly List<PermissionAction> _actions = [];

    private Permission()
    {
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyList<PermissionAction> Actions => _actions;

    // actions are normalized names without repeats
    public static Permission Create(RbacName name, string? description, IEnumerable<string> actions, DateTimeOffset now)
    {
        var permission = new Permission
        {
            Id = Guid.NewGuid(),
            Name = name.Value,
            Description = RbacNames.NormalizeDescription(description),
            CreatedAt = now,
            UpdatedAt = now
        };
        // ids set here: the whole new graph is added, so they are inserted, and grants can name them before the save
        permission._actions.AddRange(actions.Select(action => new PermissionAction(Guid.NewGuid(), permission.Id, action)));
        return permission;
    }

    // the actions a change to this set would drop
    public IReadOnlyList<PermissionAction> ActionsNotIn(IReadOnlySet<string> actions) =>
        [.. _actions.Where(action => !actions.Contains(action.Name))];

    // kept actions keep their ids; all-actions grants follow the new set without changes
    public void Change(RbacName name, string? description, IReadOnlySet<string> actions, DateTimeOffset now)
    {
        _actions.RemoveAll(action => !actions.Contains(action.Name));
        var kept = _actions.Select(action => action.Name).ToHashSet(StringComparer.Ordinal);
        // no Id: a set key on an entity found through a navigation would be read as an existing row
        _actions.AddRange(actions.Where(action => !kept.Contains(action)).Select(action => new PermissionAction(action)));
        Name = name.Value;
        Description = RbacNames.NormalizeDescription(description);
        UpdatedAt = now;
    }

    // the ids of the named actions; null when one does not belong to the permission
    public HashSet<Guid>? FindActionIds(IReadOnlySet<string> actions)
    {
        var ids = _actions.Where(action => actions.Contains(action.Name)).Select(action => action.Id).ToHashSet();
        return ids.Count == actions.Count ? ids : null;
    }
}
