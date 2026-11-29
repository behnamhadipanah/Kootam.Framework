namespace Kootam.Outbox;

/// <summary>Row in <c>OutboxMessages</c>.</summary>
public sealed class OutboxMessage
{
    public Guid Id { get; set; }

    public string EventType { get; set; } = string.Empty;

    public string RoutingKey { get; set; } = string.Empty;

    public string Payload { get; set; } = string.Empty;

    public string? CorrelationId { get; set; }

    public DateTime OccurredAtUtc { get; set; }

    public DateTime? ProcessedAtUtc { get; set; }

    public int Attempts { get; set; }

    public DateTime NextAttemptAtUtc { get; set; }

    public DateTime? LockedUntilUtc { get; set; }

    public string? LockedBy { get; set; }

    public string? Error { get; set; }

    /// <summary>
    /// Optional aggregate identity copied from <see cref="IIntegrationEvent.OrderingKey"/>.
    /// Publication order for the same key is not guaranteed when a row is retried.
    /// </summary>
    public string? OrderingKey { get; set; }
}
