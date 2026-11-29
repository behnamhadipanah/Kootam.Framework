namespace Kootam.Framework.Infrastructure.Events;

/// <summary>When tracked aggregate events are handed to <see cref="IDomainEventDispatcher"/>.</summary>
public enum DomainEventDispatchMode
{
    /// <summary>Dispatch before <c>SaveChanges</c> so handlers can write rows in the same transaction.</summary>
    BeforeCommit = 0,

    /// <summary>Dispatch after the transaction commits, or after <c>SaveChanges</c> when no transaction is open.</summary>
    AfterCommit = 1
}
