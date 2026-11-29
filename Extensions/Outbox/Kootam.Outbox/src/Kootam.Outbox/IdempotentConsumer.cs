using Microsoft.EntityFrameworkCore;

namespace Kootam.Outbox;

/// <summary>Runs a handler once for a message id and consumer name.</summary>
public static class IdempotentConsumer
{
    /// <summary>
    /// Inserts an inbox row in the same transaction as <paramref name="handler"/>.
    /// A unique violation means the message was already processed and the handler is skipped.
    /// </summary>
    /// <returns><c>true</c> when the handler ran; <c>false</c> when the message was already processed.</returns>
    public static async Task<bool> Wrap<TDbContext>(
        TDbContext db,
        string consumerName,
        Guid messageId,
        Func<CancellationToken, Task> handler,
        CancellationToken cancellationToken = default)
        where TDbContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentException.ThrowIfNullOrWhiteSpace(consumerName);
        ArgumentNullException.ThrowIfNull(handler);

        var alreadyTracked = db.Set<InboxMessage>().Local.Any(message =>
            message.MessageId == messageId && message.ConsumerName == consumerName);
        if (alreadyTracked)
            return false;

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        db.Set<InboxMessage>().Add(new InboxMessage
        {
            MessageId = messageId,
            ConsumerName = consumerName,
            ProcessedAtUtc = DateTime.UtcNow
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            await transaction.RollbackAsync(cancellationToken);
            db.ChangeTracker.Clear();
            return false;
        }

        await handler(cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private static bool IsUniqueViolation(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current.Message.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }
}
