using Kootam.MessageBroker.Abstractions.Contracts;
using Kootam.MessageBroker.Abstractions.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kootam.Outbox;

/// <summary>
/// Claims due outbox rows, publishes them, and deletes processed rows past retention.
/// </summary>
public sealed class OutboxPublisherService<TDbContext>(
    IServiceScopeFactory scopeFactory,
    IOptions<OutboxOptions> options,
    ILogger<OutboxPublisherService<TDbContext>> logger) : BackgroundService
    where TDbContext : DbContext
{
    private readonly OutboxOptions settings = options.Value;

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var delay = TimeSpan.FromMilliseconds(Math.Max(1, settings.PollIntervalMs));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await PublishPendingAsync(stoppingToken);
                await Task.Delay(delay, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    /// <summary>Claims and publishes one batch. Safe to call again after a process restart.</summary>
    public async Task PublishPendingAsync(CancellationToken cancellationToken = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TDbContext>();
        var publisher = scope.ServiceProvider.GetRequiredService<IMessagePublisher>();
        var now = DateTime.UtcNow;
        var owner = Guid.NewGuid().ToString("N");
        var lockUntil = now.AddMinutes(2);
        var claimed = new List<Guid>();

        for (var index = 0; index < Math.Max(1, settings.BatchSize); index++)
        {
            var candidateId = await db.Set<OutboxMessage>()
                .Where(message => message.ProcessedAtUtc == null
                    && message.Error == null
                    && message.NextAttemptAtUtc <= now
                    && (message.LockedUntilUtc == null || message.LockedUntilUtc < now))
                .OrderBy(message => message.NextAttemptAtUtc)
                .Select(message => (Guid?)message.Id)
                .FirstOrDefaultAsync(cancellationToken);

            if (candidateId is null)
                break;

            var updated = await db.Set<OutboxMessage>()
                .Where(message => message.Id == candidateId
                    && message.ProcessedAtUtc == null
                    && message.Error == null
                    && (message.LockedUntilUtc == null || message.LockedUntilUtc < now))
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(message => message.LockedBy, owner)
                    .SetProperty(message => message.LockedUntilUtc, lockUntil), cancellationToken);

            if (updated == 1)
                claimed.Add(candidateId.Value);
        }

        foreach (var id in claimed)
        {
            var message = await db.Set<OutboxMessage>().FirstAsync(
                row => row.Id == id && row.LockedBy == owner,
                cancellationToken);

            try
            {
                var publishOptions = new PublishOptions
                {
                    Exchange = settings.Exchange,
                    RoutingKey = message.RoutingKey
                };
                if (!string.IsNullOrWhiteSpace(message.CorrelationId))
                    publishOptions.Headers["CorrelationId"] = message.CorrelationId;

                await publisher.PublishAsync(message.Payload, message.RoutingKey, publishOptions, cancellationToken);
                message.ProcessedAtUtc = DateTime.UtcNow;
                message.LockedBy = null;
                message.LockedUntilUtc = null;
                message.Error = null;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                message.Attempts += 1;
                message.LockedBy = null;
                message.LockedUntilUtc = null;
                message.NextAttemptAtUtc = DateTime.UtcNow.AddSeconds(Math.Min(300, Math.Pow(2, message.Attempts)));
                if (message.Attempts >= Math.Max(1, settings.MaxAttempts))
                {
                    message.Error = exception.Message.Length <= 2000
                        ? exception.Message
                        : exception.Message[..2000];
                    logger.LogError(exception, "Outbox message {MessageId} parked after {Attempts} attempts.", message.Id, message.Attempts);
                }
                else
                {
                    logger.LogWarning(exception, "Outbox message {MessageId} failed on attempt {Attempts}.", message.Id, message.Attempts);
                }
            }

            await db.SaveChangesAsync(cancellationToken);
        }

        var cutoff = DateTime.UtcNow.AddDays(-Math.Max(1, settings.RetentionDays));
        await db.Set<OutboxMessage>()
            .Where(message => message.ProcessedAtUtc != null && message.ProcessedAtUtc < cutoff)
            .ExecuteDeleteAsync(cancellationToken);
    }
}
