namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;

public abstract record AccessDecision
{
    public sealed record Allowed(long PolicyVersion) : AccessDecision;

    public sealed record Denied(long PolicyVersion) : AccessDecision;

    // Dependency is "rbac_version" or "rbac_snapshot"; PolicyVersion is null when it could not be read
    public sealed record Unavailable(string Dependency, long? PolicyVersion) : AccessDecision;
}
