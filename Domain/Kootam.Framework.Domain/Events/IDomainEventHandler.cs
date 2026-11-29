namespace Kootam.Framework.Domain.Events;

/// <summary>Handles one domain event type inside the application process.</summary>
public interface IDomainEventHandler<in TEvent> where TEvent : IDomainEvent
{
    /// <summary>Handles <paramref name="domainEvent"/>.</summary>
    Task Handle(TEvent domainEvent, CancellationToken cancellationToken);
}
