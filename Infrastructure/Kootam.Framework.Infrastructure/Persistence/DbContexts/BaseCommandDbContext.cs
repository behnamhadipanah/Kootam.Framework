using Kootam.Framework.Domain.Entities;
using Kootam.Framework.Domain.Events;
using Kootam.Framework.Domain.ValueObjects;
using Kootam.Framework.Infrastructure.Events;
using Kootam.Framework.Infrastructure.Persistence.ModelConfigurations;
using Kootam.Framework.Infrastructure.ValueConversions;
using Microsoft.EntityFrameworkCore;
using System.Globalization;

namespace Kootam.Framework.Infrastructure.Persistence.DbContexts;

public class BaseCommandDbContext<TDbContext> : BaseDbContext<TDbContext>
    where TDbContext : DbContext
{
    private readonly IDomainEventDispatcher? domainEventDispatcher;

    public BaseCommandDbContext(DbContextOptions<TDbContext> options, IDomainEventDispatcher? domainEventDispatcher = null)
        : base(options)
    {
        this.domainEventDispatcher = domainEventDispatcher;
    }

    protected virtual IEnumerable<IModelConfiguration> ModelConfigurations => Enumerable.Empty<IModelConfiguration>();

    public T GetShadowPropertyValue<T>(object entity, string propertyName) where T : IConvertible
    {
        var value = Entry(entity).Property(propertyName).CurrentValue;
        return value != null
            ? (T)Convert.ChangeType(value, typeof(T), CultureInfo.InvariantCulture)
            : default;
    }

    public object GetShadowPropertyValue(object entity, string propertyName)
    {
        return Entry(entity).Property(propertyName).CurrentValue;
    }

    /// <summary>
    /// Dispatches events that were left pending because a transaction was open during <c>SaveChanges</c>.
    /// Call this after the transaction commits when the mode is <see cref="DomainEventDispatchMode.AfterCommit"/>.
    /// </summary>
    public async Task DispatchAfterCommitAsync(CancellationToken cancellationToken = default)
    {
        if (domainEventDispatcher is null || domainEventDispatcher.Mode != DomainEventDispatchMode.AfterCommit)
            return;

        await DispatchTrackedAsync(cancellationToken);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        if (domainEventDispatcher?.Mode == DomainEventDispatchMode.BeforeCommit)
            DispatchTrackedAsync(CancellationToken.None).GetAwaiter().GetResult();

        var result = base.SaveChanges(acceptAllChangesOnSuccess);

        if (domainEventDispatcher?.Mode == DomainEventDispatchMode.AfterCommit && Database.CurrentTransaction is null)
            DispatchTrackedAsync(CancellationToken.None).GetAwaiter().GetResult();

        return result;
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        if (domainEventDispatcher?.Mode == DomainEventDispatchMode.BeforeCommit)
            await DispatchTrackedAsync(cancellationToken);

        var result = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);

        if (domainEventDispatcher?.Mode == DomainEventDispatchMode.AfterCommit && Database.CurrentTransaction is null)
            await DispatchTrackedAsync(cancellationToken);

        return result;
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        foreach (var configuration in ModelConfigurations)
        {
            configuration.Configure(builder);
        }
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);
        configurationBuilder.Properties<BusinessId>().HaveConversion<BusinessIdConversion>();
    }

    private async Task DispatchTrackedAsync(CancellationToken cancellationToken)
    {
        if (domainEventDispatcher is null)
            return;

        var domainEvents = new List<IDomainEvent>();
        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.Entity is IAggregateRoot aggregate)
                domainEvents.AddRange(aggregate.DomainEvents);
        }

        if (domainEvents.Count == 0)
            return;

        await domainEventDispatcher.DispatchAsync(domainEvents, cancellationToken);

        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.Entity is IAggregateRoot aggregate)
                aggregate.ClearDomainEvents();
        }
    }
}
