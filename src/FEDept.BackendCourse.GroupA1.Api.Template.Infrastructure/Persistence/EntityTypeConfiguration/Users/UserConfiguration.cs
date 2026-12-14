using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence.EntityTypeConfiguration.Users;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.HasIndex(user => user.Email)
            .IsUnique();

        builder.Property(user => user.Status)
            .HasConversion<string>();
    }
}
