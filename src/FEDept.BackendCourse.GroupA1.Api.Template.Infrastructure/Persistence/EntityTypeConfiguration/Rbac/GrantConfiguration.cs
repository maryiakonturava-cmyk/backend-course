using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence.EntityTypeConfiguration.Rbac;

internal sealed class GrantConfiguration : IEntityTypeConfiguration<Grant>
{
    public void Configure(EntityTypeBuilder<Grant> builder)
    {
        builder.Property(grant => grant.AllActions).IsRequired();
        builder.HasOne<Role>().WithMany().HasForeignKey(grant => grant.RoleId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Permission>().WithMany().HasForeignKey(grant => grant.PermissionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(grant => grant.Actions)
            .WithOne()
            .HasForeignKey(action => action.GrantId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(grant => new { grant.RoleId, grant.PermissionId }).IsUnique();
        builder.HasIndex(grant => grant.PermissionId);
    }
}
