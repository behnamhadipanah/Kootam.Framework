using System.Reflection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Kootam.Modules;

/// <summary>Discovers <see cref="IKootamModule"/> implementations and registers their services.</summary>
public static class KootamModuleServiceCollectionExtensions
{
    /// <summary>
    /// Creates each public, non-abstract module type that has a parameterless constructor and calls <see cref="IKootamModule.AddServices"/>.
    /// </summary>
    public static IServiceCollection AddKootamModules(
        this IServiceCollection services,
        IConfiguration configuration,
        params Assembly[] assemblies)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(assemblies);

        if (assemblies.Length == 0)
            throw new ArgumentException("At least one assembly is required.", nameof(assemblies));

        foreach (var type in assemblies.SelectMany(assembly => assembly.GetTypes()))
        {
            if (type is not { IsClass: true, IsAbstract: false, IsPublic: true })
                continue;

            if (!typeof(IKootamModule).IsAssignableFrom(type))
                continue;

            if (type.GetConstructor(Type.EmptyTypes) is null)
                continue;

            var module = (IKootamModule)Activator.CreateInstance(type)!;
            services.AddSingleton(type, module);
            services.AddSingleton<IKootamModule>(module);
            module.AddServices(services, configuration);
        }

        return services;
    }
}
