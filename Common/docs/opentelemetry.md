# OpenTelemetry

`Kootam.Utilities.OpenTelemetry` registers traces and metrics. Serilog registration is unchanged. When the host also uses `Kootam.Utilities.SerilogRegistration`, `Serilog.Enrichers.Span` (already referenced there) copies the active span onto log events.

| Property | Value |
|----------|-------|
| **NuGet** | `Kootam.Utilities.OpenTelemetry` |
| **Path** | `Common/Kootam.Utilities.OpenTelemetry/` |
| **Target** | `net10.0` |

## Registration

```csharp
builder.Services.AddKootamOpenTelemetry(builder.Configuration);
```

```json
{
  "OpenTelemetry": {
    "ServiceName": "listing-api",
    "OtlpEndpoint": "",
    "EnableAspNetCore": true,
    "EnableHttpClient": true,
    "EnableEntityFramework": true
  }
}
```

`ServiceName` is required. An empty `OtlpEndpoint` registers the providers with no exporter, so the host can start without a collector. Set it to an OTLP URL (for example `http://localhost:4317`) when a collector is available.

The sample at `Common/Kootam.Utilities.OpenTelemetry/src/Kootam.Utilities.OpenTelemetry.Sample` is a minimal web host with an empty endpoint.
