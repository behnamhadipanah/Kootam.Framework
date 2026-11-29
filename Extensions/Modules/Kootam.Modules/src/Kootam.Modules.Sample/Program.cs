using Kootam.Framework.Infrastructure.Persistence.DbContexts;
using Kootam.Modules;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddKootamModules(builder.Configuration, typeof(ListingModule).Assembly);
builder.Services.AddDbContext<AppDb>(options => options.UseSqlite("Data Source=:memory:"));

var host = builder.Build();
await using var scope = host.Services.CreateAsyncScope();
var db = scope.ServiceProvider.GetRequiredService<AppDb>();
foreach (var entity in db.Model.GetEntityTypes())
    Console.WriteLine($"{entity.ClrType.Name} -> {entity.GetSchema()}.{entity.GetTableName()}");

/// <summary>Sample context. Modules map their own schemas inside <see cref="OnModelCreating"/>.</summary>
public sealed class AppDb(DbContextOptions<AppDb> options, IEnumerable<IKootamModule> modules) : BaseCommandDbContext<AppDb>(options)
{
    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyModules(modules);
    }
}

/// <summary>Listing bounded context.</summary>
public sealed class ListingModule : IKootamModule
{
    /// <inheritdoc />
    public string Name => "listing";

    /// <inheritdoc />
    public string Schema => "listing";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
    }

    /// <inheritdoc />
    public void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Listing>().ToModuleTable(this, "Listings");
    }
}

/// <summary>Identity bounded context.</summary>
public sealed class IdentityModule : IKootamModule
{
    /// <inheritdoc />
    public string Name => "identity";

    /// <inheritdoc />
    public string Schema => "identity";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
    }

    /// <inheritdoc />
    public void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Account>().ToModuleTable(this, "Accounts");
    }
}

/// <summary>Listing row stored in the listing schema.</summary>
public sealed class Listing
{
    /// <summary>Primary key.</summary>
    public int Id { get; set; }
}

/// <summary>Account row stored in the identity schema.</summary>
public sealed class Account
{
    /// <summary>Primary key.</summary>
    public int Id { get; set; }
}
