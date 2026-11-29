using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kootam.Modules;

/// <summary>Applies module models without calling <c>HasDefaultSchema</c>.</summary>
public static class ModuleModelBuilderExtensions
{
    /// <summary>Calls <see cref="IKootamModule.ConfigureModel"/> for each module.</summary>
    public static ModelBuilder ApplyModules(this ModelBuilder modelBuilder, IEnumerable<IKootamModule> modules)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        ArgumentNullException.ThrowIfNull(modules);

        foreach (var module in modules)
            module.ConfigureModel(modelBuilder);

        return modelBuilder;
    }

    /// <summary>Maps <typeparamref name="TEntity"/> to <paramref name="table"/> in <paramref name="module"/>'s schema.</summary>
    public static EntityTypeBuilder<TEntity> ToModuleTable<TEntity>(
        this EntityTypeBuilder<TEntity> builder,
        IKootamModule module,
        string table)
        where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(module);
        ArgumentException.ThrowIfNullOrWhiteSpace(table);
        ArgumentException.ThrowIfNullOrWhiteSpace(module.Schema);

        return builder.ToTable(table, module.Schema);
    }
}
