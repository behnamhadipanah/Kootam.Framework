# Jobs

`Kootam.Jobs` runs `IRecurringJob` implementations inside the application process. It does not reference Hangfire or Quartz. An application that needs a durable store, a dashboard, or more than one node can host the same `IRecurringJob` types in Hangfire or Quartz and skip `AddKootamJobs`.

| Property | Value |
|----------|-------|
| **NuGet** | `Kootam.Jobs.Abstractions`, `Kootam.Jobs` |
| **Path** | `Extensions/Jobs/Kootam.Jobs/` |
| **Target** | `net10.0` |

## Registration

```csharp
builder.Services.AddKootamJobs(builder.Configuration)
    .AddRecurring<HeartbeatJob>(TimeSpan.FromMinutes(5));
```

```json
{
  "Jobs": { "Enabled": true }
}
```

`Enabled` defaults to `true`. Each job is resolved from a scope on every tick. A tick that starts while the previous run of that job is still executing is skipped. An exception inside `ExecuteAsync` is logged, and the next tick still runs.

`AddRecurring` accepts an optional startup delay as the second argument. The first tick waits for the interval after that delay.

## Contract

```csharp
public interface IRecurringJob
{
    string Name { get; }
    Task ExecuteAsync(CancellationToken cancellationToken);
}
```

The sample at `Extensions/Jobs/Kootam.Jobs/src/Kootam.Jobs.Sample` logs a heartbeat every five seconds and does not need an external server.
