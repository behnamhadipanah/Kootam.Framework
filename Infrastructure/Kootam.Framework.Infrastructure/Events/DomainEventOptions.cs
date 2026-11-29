namespace Kootam.Framework.Infrastructure.Events;

/// <summary>Configuration for domain-event dispatch.</summary>
public sealed class DomainEventOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "DomainEvents";

    /// <summary>Defaults to <see cref="DomainEventDispatchMode.BeforeCommit"/>.</summary>
    public DomainEventDispatchMode DispatchMode { get; set; } = DomainEventDispatchMode.BeforeCommit;
}
