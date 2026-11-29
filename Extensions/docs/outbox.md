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
    "RetentionDays": 7,
    "LeaseSeconds": 120,
    "RetentionIntervalMinutes": 10
  }
}
```

`BeforeCommit` runs domain handlers before `SaveChanges`, so an `IOutbox.Add` call is committed with the aggregate. `AfterCommit` dispatches after the transaction commits (`UnitOfWork`) or immediately after `SaveChanges` when no transaction is open.

The publisher claims a batch in one statement (`LeaseSeconds`, default 120). Postgres uses `FOR UPDATE SKIP LOCKED` and SQL Server uses `UPDLOCK, READPAST`. Processed rows older than `RetentionDays` are deleted every `RetentionIntervalMinutes`, not on every poll.

`IIntegrationEvent.OrderingKey` is optional and is copied onto the row. Order for one key is not guaranteed when a row is retried: a later event can be published while an earlier one waits. Consumers must be idempotent and tolerate reordering.

## Names

- Event class: `{Subject}{PastTenseAction}` (example: `ListingPublished`).
- Routing key: `{module}.{event-kebab}` (example: `listing.published`).
- Exchange: topic exchange named by `Outbox:Exchange` (default `events`).

## Inbox

`IdempotentConsumer.Wrap` inserts `InboxMessages` (`MessageId`, `ConsumerName`) in the same transaction as the handler. The body runs inside `CreateExecutionStrategy()`, so a retrying provider (Npgsql `EnableRetryOnFailure`) can begin the transaction. Each attempt inserts a new inbox row and runs the handler again. A unique violation skips the handler. Duplicates are detected by provider error code (Postgres `23505`, SQL Server `2627`/`2601`, SQLite `1555`/`2067`), not by the word UNIQUE in the message.

`UnitOfWork.ExecuteInTransactionAsync` uses the same execution strategy. `BeginTransaction` / `BeginTransactionAsync` throw when the strategy retries, because a transaction returned to the caller cannot be retried.

The sample at `Extensions/Outbox/Kootam.Outbox/src/Kootam.Outbox.Sample` uses SQLite and a logging publisher.
