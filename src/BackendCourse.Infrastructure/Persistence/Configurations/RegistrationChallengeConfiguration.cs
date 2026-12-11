using FEDept.BackendCourse.GroupA1.Api.Template.Application.Registration;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Users;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence.Configurations;

public sealed class RegistrationChallengeConfiguration : IEntityTypeConfiguration<RegistrationChallenge>
{
    public void Configure(EntityTypeBuilder<RegistrationChallenge> entity)
    {
        entity.ToTable("registration_challenges");
        entity.Property(challenge => challenge.Id).HasColumnName("id");
        entity.Property(challenge => challenge.UserId).HasColumnName("user_id");
        entity.Property(challenge => challenge.Method).HasColumnName("method").HasConversion<string>();
        entity.Property(challenge => challenge.SecretHash).HasColumnName("secret_hash");
        entity.Property(challenge => challenge.ExpiresAt).HasColumnName("expires_at");
        entity.Property(challenge => challenge.Attempts).HasColumnName("attempts");
        entity.Property(challenge => challenge.LastSentAt).HasColumnName("last_sent_at");
        entity.Property(challenge => challenge.ConsumedAt).HasColumnName("consumed_at");
        entity.HasIndex(challenge => challenge.SecretHash);
        entity.HasOne<User>().WithMany().HasForeignKey(challenge => challenge.UserId);
    }
}
