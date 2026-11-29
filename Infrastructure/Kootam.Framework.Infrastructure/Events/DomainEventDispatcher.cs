using Kootam.Framework.Domain.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Kootam.Framework.Infrastructure.Events;

/// <summary>Resolves <see cref="IDomainEventHandler{TEvent}"/> instances from the current scope.</summary>
public sealed class DomainEventDispatcher(IServiceProvider services, IOptions<DomainEventOptions> options) : IDomainEventDispatcher
{
    /// <inheritdoc />
    public DomainEventDispatchMode Mode => options.Value.DispatchMode;

    /// <inheritdoc />
    public async Task DispatchAsync(IReadOnlyCollection<IDomainEvent> domainEvents, CancellationToken cancellationToken = default)
    {
        foreach (var domainEvent in domainEvents)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var handlerType = typeof(IDomainEventHandler<>).MakeGenericType(domainEvent.GetType());
            var handle = handlerType.GetMethod(nameof(IDomainEventHandler<IDomainEvent>.Handle))
                ?? throw new InvalidOperationException($"Handle is missing on {handlerType.Name}.");

            foreach (var handler in services.GetServices(handlerType))
            {
                if (handler is null)
                    continue;

                var task = (Task?)handle.Invoke(handler, [domainEvent, cancellationToken]);
                if (task is not null)
                    await task.ConfigureAwait(false);
            }
        }
    }
}
