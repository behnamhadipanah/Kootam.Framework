namespace Kootam.Outbox;

/// <summary>Adds integration events to the current <c>DbContext</c>. The caller saves them.</summary>
public interface IOutbox
{
    /// <summary>
    /// Stages an outbox row. It is persisted by the same <c>SaveChanges</c> or transaction.
    /// </summary>
    void Add<T>(T integrationEvent, string routingKey, string? correlationId = null) where T : IIntegrationEvent;
}
