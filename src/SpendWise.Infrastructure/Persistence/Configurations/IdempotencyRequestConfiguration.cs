using Microsoft.EntityFrameworkCore;
using SpendWise.Domain.Entities;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SpendWise.Infrastructure.Persistence.Configurations
{
    public class IdempotencyRequestConfiguration : IEntityTypeConfiguration<IdempotencyRequest>
    {
        public void Configure(EntityTypeBuilder<IdempotencyRequest> builder)
        {
            builder.HasIndex(x => new { x.UserId, x.Key })
                .IsUnique()
                .HasDatabaseName("IX_IdempotencyRequests_UserId_Key");

            builder.Property(x => x.Key)
                .IsRequired()
                .HasMaxLength(100);

            builder.Property(x => x.RequestHash)
                .IsRequired()
                .HasMaxLength(64);

            builder.Property(x => x.ResponseBody)
                .IsRequired(false);

            builder.Property(x => x.Status)
                .IsRequired();

            builder.Property(x => x.HttpStatusCode)
                .IsRequired(false);
        }
    }
}
