using Microsoft.EntityFrameworkCore;

namespace Kootam.Outbox;

/// <summary>Maps outbox and inbox tables. Pass a schema when each module owns one schema.</summary>
public static class OutboxModelBuilderExtensions
{
    public static ModelBuilder ApplyOutbox(this ModelBuilder modelBuilder, string? schema = null)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<OutboxMessage>(builder =>
        {
            builder.ToTable("OutboxMessages", schema);
            builder.HasKey(message => message.Id);
            builder.Property(message => message.EventType).HasMaxLength(512).IsRequired();
            builder.Property(message => message.RoutingKey).HasMaxLength(256).IsRequired();
            builder.Property(message => message.Payload).IsRequired();
            builder.Property(message => message.CorrelationId).HasMaxLength(128);
            builder.Property(message => message.OrderingKey).HasMaxLength(256);
            builder.Property(message => message.LockedBy).HasMaxLength(64);
            builder.Property(message => message.Error).HasMaxLength(2000);
            builder.HasIndex(message => new { message.ProcessedAtUtc, message.NextAttemptAtUtc });
        });

        modelBuilder.Entity<InboxMessage>(builder =>
        {
            builder.ToTable("InboxMessages", schema);
            builder.HasKey(message => new { message.MessageId, message.ConsumerName });
            builder.Property(message => message.ConsumerName).HasMaxLength(256).IsRequired();
        });

        return modelBuilder;
    }
}
