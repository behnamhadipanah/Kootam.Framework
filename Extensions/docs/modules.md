# Modules

`Kootam.Modules` is the one-schema-per-module convention. It works with SQL Server or Postgres and does not reference a database provider.

| Property | Value |
|----------|-------|
| **NuGet** | `Kootam.Modules` |
| **Path** | `Extensions/Modules/Kootam.Modules/` |
| **Target** | `net10.0` |

## Registration

```csharp
builder.Services.AddKootamModules(builder.Configuration, typeof(ListingModule).Assembly);
builder.Services.AddDbContext<AppDb>(options => /* UseSqlServer or UseKootamNpgsql */);
```

`AppDb` derives from `BaseCommandDbContext` and applies every registered module:

```csharp
protected override void OnModelCreating(ModelBuilder modelBuilder)
{
    base.OnModelCreating(modelBuilder);
    modelBuilder.ApplyModules(modules);
}
```

`ApplyModules` does not call `HasDefaultSchema`. Each module maps its own tables:

```csharp
public sealed class ListingModule : IKootamModule
{
    public string Name => "listing";
    public string Schema => "listing";

    public void AddServices(IServiceCollection services, IConfiguration configuration) { }

    public void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Listing>().ToModuleTable(this, "Listings");
        modelBuilder.ApplyOutbox(Schema);
    }
}
```

## Names

- One schema per module. The schema name matches the module name (`listing`).
- Outbox and inbox tables for that module use `ApplyOutbox(module.Schema)` from `Kootam.Outbox`.
- Integration-event routing keys stay `{module}.{event-kebab}` (example: `listing.published`).

Only public, non-abstract module types with a parameterless constructor are discovered.

The sample at `Extensions/Modules/Kootam.Modules/src/Kootam.Modules.Sample` registers `listing` and `identity` and prints each entity schema. It uses SQLite so it can build the model without Postgres or SQL Server.
