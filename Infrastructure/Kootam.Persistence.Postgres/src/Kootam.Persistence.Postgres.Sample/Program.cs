using Kootam.Persistence.Postgres;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["ConnectionStrings:Default"] = "Host=localhost;Database=kootam;Username=kootam;Password=kootam",
        ["Postgres:Schema"] = "listing"
    })
    .Build();

var services = new ServiceCollection();
services.AddKootamNpgsql<SampleDb>(configuration);

await using var provider = services.BuildServiceProvider();
Console.WriteLine($"Registered {typeof(SampleDb).Name} for Postgres schema 'listing'. No connection was opened.");

/// <summary>Context used only to show registration. The sample never opens a connection.</summary>
public sealed class SampleDb(DbContextOptions<SampleDb> options) : DbContext(options);
