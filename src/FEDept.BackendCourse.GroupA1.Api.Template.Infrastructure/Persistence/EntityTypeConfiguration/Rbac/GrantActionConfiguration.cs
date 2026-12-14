using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence.EntityTypeConfiguration.Rbac;

internal sealed class GrantActionConfiguration : IEntityTypeConfiguration<GrantAction>
{
    public void Configure(EntityTypeBuilder<GrantAction> builder)
    {
        builder.HasKey(action => new { action.GrantId, action.PermissionActionId });
        builder.HasOne<PermissionAction>()
            .WithMany()
            .HasForeignKey(action => action.PermissionActionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(action => action.PermissionActionId);
    }
}
