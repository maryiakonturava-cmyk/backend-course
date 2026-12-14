using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence.EntityTypeConfiguration.Registration;

internal sealed class RegistrationChallengeConfiguration : IEntityTypeConfiguration<RegistrationChallenge>
{
    public void Configure(EntityTypeBuilder<RegistrationChallenge> builder)
    {
        builder.ToTable("registration_challenges");
        builder.Property(challenge => challenge.Id).HasColumnName("id");
        builder.Property(challenge => challenge.UserId).HasColumnName("user_id");
        builder.Property(challenge => challenge.Method).HasColumnName("method").HasConversion<string>();
        builder.Property(challenge => challenge.SecretHash).HasColumnName("secret_hash");
        builder.Property(challenge => challenge.ExpiresAt).HasColumnName("expires_at");
        builder.Property(challenge => challenge.Attempts).HasColumnName("attempts");
        builder.Property(challenge => challenge.LastSentAt).HasColumnName("last_sent_at");
        builder.Property(challenge => challenge.ConsumedAt).HasColumnName("consumed_at");
        builder.HasIndex(challenge => challenge.SecretHash);
        builder.HasOne<User>().WithMany().HasForeignKey(challenge => challenge.UserId);
    }
}
