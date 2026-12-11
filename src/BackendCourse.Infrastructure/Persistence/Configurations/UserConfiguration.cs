using FEDept.BackendCourse.GroupA1.Api.Template.Application.Users;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence.Configurations;

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> entity)
    {
        entity.HasIndex(user => user.Email).IsUnique();
        entity.Property(user => user.Status).HasConversion<string>();
    }
}
