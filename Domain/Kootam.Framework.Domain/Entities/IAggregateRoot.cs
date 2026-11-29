using Kootam.Framework.Domain.Events;

namespace Kootam.Framework.Domain.Entities;

public interface IAggregateRoot
{
    IReadOnlyCollection<IDomainEvent> DomainEvents { get; }

    void ClearDomainEvents();

    void ClearEvents();

    IEnumerable<IDomainEvent> GetEvents();
}
