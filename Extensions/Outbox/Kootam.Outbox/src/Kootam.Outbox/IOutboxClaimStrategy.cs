using Microsoft.EntityFrameworkCore;

namespace Kootam.Outbox;

/// <summary>Claims a batch of due outbox rows in one statement.</summary>
public interface IOutboxClaimStrategy
{
    /// <summary>Locks due rows for <paramref name="owner"/> until <paramref name="lockUntilUtc"/> and returns their ids.</summary>
    Task<IReadOnlyList<Guid>> ClaimAsync(
        DbContext db,
        string owner,
        DateTime utcNow,
        DateTime lockUntilUtc,
        int batchSize,
        CancellationToken cancellationToken);
}
