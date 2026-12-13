using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence.EntityTypeConfiguration.Authentication;

internal sealed class LoginChallengeConfiguration : IEntityTypeConfiguration<LoginChallenge>
{
    public void Configure(EntityTypeBuilder<LoginChallenge> builder)
    {
        builder.ToTable("login_challenges");
        builder.Property(challenge => challenge.Id).HasColumnName("id");
        builder.Property(challenge => challenge.UserId).HasColumnName("user_id");
        builder.Property(challenge => challenge.Method).HasColumnName("method").HasConversion<string>();
        builder.Property(challenge => challenge.SecretHash).HasColumnName("secret_hash");
        builder.Property(challenge => challenge.LastSentAt).HasColumnName("last_sent_at");
        builder.Property(challenge => challenge.Attempts).HasColumnName("attempts");
        builder.Property(challenge => challenge.ConsumedAt).HasColumnName("consumed_at");
        builder.Property(challenge => challenge.ConsumedReason).HasColumnName("consumed_reason").HasConversion<string>();
        builder.Property(challenge => challenge.CreatedAt).HasColumnName("created_at");
        builder.HasIndex(challenge => challenge.UserId)
            .IsUnique()
            .HasFilter("\"consumed_at\" IS NULL");
        builder.HasOne<User>().WithMany().HasForeignKey(challenge => challenge.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
