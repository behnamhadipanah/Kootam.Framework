# Postgres

`Kootam.Persistence.Postgres` registers EF Core contexts with Npgsql. `Kootam.Framework.Infrastructure` stays provider-neutral; SQL Server applications keep calling `UseSqlServer` themselves.

| Property | Value |
|----------|-------|
| **NuGet** | `Kootam.Persistence.Postgres` |
| **Path** | `Infrastructure/Kootam.Persistence.Postgres/` |
| **Target** | `net10.0` |

## Registration

```csharp
builder.Services.AddKootamNpgsql<AppDb>(builder.Configuration);
```

```json
{
  "ConnectionStrings": {
    "Default": "Host=localhost;Database=kootam;Username=kootam;Password=kootam"
  },
  "Postgres": {
    "Schema": "listing",
    "UseSnakeCase": true,
    "EnableRetryOnFailure": true
  }
}
```

`Schema` is the migrations history schema (`__EFMigrationsHistory`). Leave it empty to keep the provider default. `UseSnakeCase` maps `CreatedAt` to `created_at`. Pass another connection-string name as the third argument of `AddKootamNpgsql` when the context does not use `Default`.

For a context configured by hand:

```csharp
options.UseKootamNpgsql(connectionString, postgres => postgres.Schema = "listing");
```

The sample at `Infrastructure/Kootam.Persistence.Postgres/src/Kootam.Persistence.Postgres.Sample` registers a context and does not open a connection.
