# Outbox

`Kootam.Outbox` stores integration events in the same database transaction as the aggregate change, then publishes them through `IMessagePublisher`.

## Registration

```csharp
builder.Services.AddDomainEvents(builder.Configuration);
builder.Services.AddOutbox<AppDb>(builder.Configuration);
```

`AppDb` derives from `BaseCommandDbContext` and calls `modelBuilder.ApplyOutbox(schema)` so each module can use its own schema.

```json
{
  "DomainEvents": { "DispatchMode": "BeforeCommit" },
  "Outbox": {
    "BatchSize": 50,
    "PollIntervalMs": 500,
    "MaxAttempts": 10,
    "Exchange": "events",
    "RetentionDays": 7
  }
}
```

`BeforeCommit` runs domain handlers before `SaveChanges`, so an `IOutbox.Add` call is committed with the aggregate. `AfterCommit` dispatches after the transaction commits (`UnitOfWork`) or immediately after `SaveChanges` when no transaction is open.

## Names

- Event class: `{Subject}{PastTenseAction}` (example: `ListingPublished`).
- Routing key: `{module}.{event-kebab}` (example: `listing.published`).
- Exchange: topic exchange named by `Outbox:Exchange` (default `events`).

## Inbox

`IdempotentConsumer.Wrap` inserts `InboxMessages` (`MessageId`, `ConsumerName`) in the same transaction as the handler. A unique violation skips the handler.

The sample at `Extensions/Outbox/Kootam.Outbox/src/Kootam.Outbox.Sample` uses SQLite and a logging publisher.
