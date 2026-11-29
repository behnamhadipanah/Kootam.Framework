using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Kootam.Modules.UnitTest;

public class ModuleConventionTests
{
    [Fact]
    public void ApplyModules_puts_each_module_in_its_own_schema()
    {
        var options = new DbContextOptionsBuilder<ModuleDb>()
            .UseSqlite("Data Source=:memory:")
            .Options;
        var modules = new IKootamModule[] { new ListingModule(), new IdentityModule() };

        using var db = new ModuleDb(options, modules);

        Assert.Equal("listing", db.Model.FindEntityType(typeof(Listing))!.GetSchema());
        Assert.Equal("identity", db.Model.FindEntityType(typeof(Account))!.GetSchema());
    }

    [Fact]
    public void AddKootamModules_registers_public_modules_and_their_services()
    {
        var configuration = new ConfigurationBuilder().Build();
        var services = new ServiceCollection();

        services.AddKootamModules(configuration, typeof(ListingModule).Assembly);

        var modules = services
            .Where(descriptor => descriptor.ServiceType == typeof(IKootamModule))
            .Select(descriptor => Assert.IsAssignableFrom<IKootamModule>(descriptor.ImplementationInstance))
            .Select(module => module.Name)
            .ToHashSet();

        Assert.Contains("listing", modules);
        Assert.Contains("identity", modules);
        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(ModuleMarker));
    }

    private sealed class ModuleDb(DbContextOptions<ModuleDb> options, IEnumerable<IKootamModule> modules) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.ApplyModules(modules);
        }
    }
}

public sealed class ListingModule : IKootamModule
{
    public string Name => "listing";

    public string Schema => "listing";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(new ModuleMarker(Name));
    }

    public void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Listing>().ToModuleTable(this, "Listings");
    }
}

public sealed class IdentityModule : IKootamModule
{
    public string Name => "identity";

    public string Schema => "identity";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
    }

    public void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Account>().ToModuleTable(this, "Accounts");
    }
}

public sealed class Listing
{
    public int Id { get; set; }
}

public sealed class Account
{
    public int Id { get; set; }
}

public sealed record ModuleMarker(string Name);
