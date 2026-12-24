using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence.EntityTypeConfiguration.Rbac;

internal sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.Property(role => role.Name).IsRequired().HasMaxLength(64);
        builder.Property(role => role.Description).HasMaxLength(500);
        builder.HasIndex(role => role.Name).IsUnique();
    }
}
