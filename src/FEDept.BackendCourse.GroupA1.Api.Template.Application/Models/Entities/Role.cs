using FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;

public class Role
{
    private Role()
    {
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Role Create(RbacName name, string? description, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        Name = name.Value,
        Description = RbacNames.NormalizeDescription(description),
        CreatedAt = now,
        UpdatedAt = now
    };

    public void Change(RbacName name, string? description, DateTimeOffset now)
    {
        Name = name.Value;
        Description = RbacNames.NormalizeDescription(description);
        UpdatedAt = now;
    }
}
