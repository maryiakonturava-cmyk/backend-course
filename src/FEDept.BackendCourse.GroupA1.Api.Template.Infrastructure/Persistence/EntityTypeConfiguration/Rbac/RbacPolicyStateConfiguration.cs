using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence.EntityTypeConfiguration.Rbac;

internal sealed class RbacPolicyStateConfiguration : IEntityTypeConfiguration<RbacPolicyState>
{
    public void Configure(EntityTypeBuilder<RbacPolicyState> builder)
    {
        builder.Property(state => state.Id).ValueGeneratedNever();
        builder.Property(state => state.Version).IsRequired();
        builder.HasData(new RbacPolicyState { Id = 1, Version = 0, UpdatedAt = DateTimeOffset.UnixEpoch });
    }
}
