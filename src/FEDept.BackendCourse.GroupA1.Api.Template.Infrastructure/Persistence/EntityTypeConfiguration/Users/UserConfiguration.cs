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

        builder.Property(user => user.DisplayName)
            .HasMaxLength(80);

        builder.Property(user => user.PhotoKey)
            .HasMaxLength(256);

        builder.HasIndex(user => user.PhotoKey)
            .IsUnique();

        builder.ToTable(table =>
        {
            // no C0 or C1 control characters (U+0001-U+001F, U+007F-U+009F); PostgreSQL text cannot hold U+0000
            table.HasCheckConstraint(
                "CK_Users_DisplayName",
                "\"DisplayName\" IS NULL OR (char_length(\"DisplayName\") BETWEEN 1 AND 80 AND \"DisplayName\" !~ '[\\x01-\\x1f\\x7f-\\x9f]')");
            table.HasCheckConstraint(
                "CK_Users_Status",
                "\"Status\" IN ('Pending', 'Active', 'Blocked', 'Deleting', 'Deleted')");
        });
    }
}
