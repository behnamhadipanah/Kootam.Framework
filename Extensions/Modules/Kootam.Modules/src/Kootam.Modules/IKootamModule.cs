using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Kootam.Modules;

/// <summary>
/// One bounded context. Each module owns a database schema and does not set the model default schema.
/// </summary>
public interface IKootamModule
{
    /// <summary>Module name, for example <c>listing</c>.</summary>
    string Name { get; }

    /// <summary>Database schema that owns this module's tables, for example <c>listing</c>.</summary>
    string Schema { get; }

    /// <summary>Adds this module's services.</summary>
    void AddServices(IServiceCollection services, IConfiguration configuration);

    /// <summary>Maps this module's entities. Call <see cref="ModuleModelBuilderExtensions.ToModuleTable{TEntity}"/> for each table.</summary>
    void ConfigureModel(ModelBuilder modelBuilder);
}
