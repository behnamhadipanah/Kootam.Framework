namespace Kootam.Outbox;

/// <summary>Integration event stored in the outbox and published after commit.</summary>
public interface IIntegrationEvent
{
    /// <summary>Stable id used as the outbox and inbox key.</summary>
    Guid EventId { get; }

    /// <summary>UTC time the event occurred.</summary>
    DateTime OccurredAtUtc { get; }
}
