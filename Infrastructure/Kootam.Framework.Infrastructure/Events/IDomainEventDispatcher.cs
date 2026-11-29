using Kootam.Framework.Domain.Events;

namespace Kootam.Framework.Infrastructure.Events;

/// <summary>Dispatches domain events collected from tracked aggregates.</summary>
public interface IDomainEventDispatcher
{
    /// <summary>Configured dispatch timing.</summary>
    DomainEventDispatchMode Mode { get; }

    /// <summary>Invokes every registered handler for each event.</summary>
    Task DispatchAsync(IReadOnlyCollection<IDomainEvent> domainEvents, CancellationToken cancellationToken = default);
}
