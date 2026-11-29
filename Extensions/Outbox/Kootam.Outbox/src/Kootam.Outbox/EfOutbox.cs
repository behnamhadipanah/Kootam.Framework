using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace Kootam.Outbox;

/// <summary>Writes outbox rows onto the supplied <see cref="DbContext"/>.</summary>
public sealed class EfOutbox(DbContext context) : IOutbox
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <inheritdoc />
    public void Add<T>(T integrationEvent, string routingKey, string? correlationId = null) where T : IIntegrationEvent
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        ArgumentException.ThrowIfNullOrWhiteSpace(routingKey);

        context.Set<OutboxMessage>().Add(new OutboxMessage
        {
            Id = integrationEvent.EventId,
            EventType = typeof(T).FullName ?? typeof(T).Name,
            RoutingKey = routingKey,
            Payload = JsonSerializer.Serialize(integrationEvent, JsonOptions),
            CorrelationId = correlationId,
            OrderingKey = integrationEvent.OrderingKey,
            OccurredAtUtc = integrationEvent.OccurredAtUtc,
            NextAttemptAtUtc = integrationEvent.OccurredAtUtc
        });
    }
}
