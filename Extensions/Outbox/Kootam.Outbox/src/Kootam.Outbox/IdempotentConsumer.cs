using Microsoft.EntityFrameworkCore;

namespace Kootam.Outbox;

/// <summary>Runs a handler once for a message id and consumer name.</summary>
public static class IdempotentConsumer
{
    private static readonly IUniqueViolationDetector UniqueViolations = new ProviderUniqueViolationDetector();

    /// <summary>
    /// Inserts an inbox row in the same transaction as <paramref name="handler"/>.
    /// A unique violation means the message was already processed and the handler is skipped.
    /// The body runs inside <see cref="DatabaseFacade.CreateExecutionStrategy"/> so a retrying provider can start the transaction.
    /// Each attempt clears added entries, inserts a new inbox row, and runs <paramref name="handler"/> again.
    /// </summary>
    /// <returns><c>true</c> when the handler ran; <c>false</c> when the message was already processed.</returns>
    public static async Task<bool> Wrap<TDbContext>(
        TDbContext db,
        string consumerName,
        Guid messageId,
        Func<CancellationToken, Task> handler,
        CancellationToken cancellationToken = default,
        IUniqueViolationDetector? uniqueViolations = null)
        where TDbContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentException.ThrowIfNullOrWhiteSpace(consumerName);
        ArgumentNullException.ThrowIfNull(handler);
        var detector = uniqueViolations ?? UniqueViolations;

        if (db.Set<InboxMessage>().Local.Any(message =>
            message.MessageId == messageId && message.ConsumerName == consumerName))
            return false;

        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async token =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(token);
            db.Set<InboxMessage>().Add(new InboxMessage
            {
                MessageId = messageId,
                ConsumerName = consumerName,
                ProcessedAtUtc = DateTime.UtcNow
            });

            try
            {
                await db.SaveChangesAsync(token);
            }
            catch (DbUpdateException exception) when (detector.IsUniqueViolation(exception))
            {
                await transaction.RollbackAsync(token);
                db.ChangeTracker.Clear();
                return false;
            }

            await handler(token);
            await db.SaveChangesAsync(token);
            await transaction.CommitAsync(token);
            return true;
        }, cancellationToken);
    }
}
