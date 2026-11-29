using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Xunit;

namespace Kootam.Persistence.Postgres.UnitTest;

public class KootamNpgsqlTests
{
    [Fact]
    public void UseKootamNpgsql_maps_snake_case_and_history_schema()
    {
        var options = new DbContextOptionsBuilder<ItemDb>()
            .UseKootamNpgsql("Host=localhost;Database=kootam", postgres => postgres.Schema = "listing")
            .Options;

        var relational = options.Extensions.OfType<RelationalOptionsExtension>().Single();
        Assert.Equal(KootamNpgsqlDbContextOptionsBuilderExtensions.MigrationsHistoryTableName, relational.MigrationsHistoryTableName);
        Assert.Equal("listing", relational.MigrationsHistoryTableSchema);

        using var db = new ItemDb(options);
        var entity = db.Model.FindEntityType(typeof(Item));
        Assert.NotNull(entity);
        var store = StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());
        var column = entity.GetProperty(nameof(Item.CreatedAt)).GetColumnName(store);
        Assert.Equal("created_at", column);
    }

    private sealed class Item
    {
        public int Id { get; set; }

        public DateTime CreatedAt { get; set; }
    }

    private sealed class ItemDb(DbContextOptions<ItemDb> options) : DbContext(options)
    {
        public DbSet<Item> Items => Set<Item>();
    }
}
