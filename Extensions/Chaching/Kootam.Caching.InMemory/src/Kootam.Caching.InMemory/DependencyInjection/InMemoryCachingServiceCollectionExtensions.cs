using Kootam.Caching.InMemory.Adapter;
using Kootam.Caching.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Kootam.Caching.InMemory.DependencyInjection;

public static class InMemoryCachingServiceCollectionExtensions
{
    public static IServiceCollection AddInMemoryCaching(this IServiceCollection services)
    {
        services.AddSingleton<InMemoryCacheAdapter>();
        services.AddSingleton<ICacheStore>(static provider => provider.GetRequiredService<InMemoryCacheAdapter>());
        services.AddSingleton<IAtomicCounter>(static provider => provider.GetRequiredService<InMemoryCacheAdapter>());
        services.AddSingleton<IDistributedLock>(static provider => provider.GetRequiredService<InMemoryCacheAdapter>());
        services.AddSingleton<ICacheGetAndRemove>(static provider => provider.GetRequiredService<InMemoryCacheAdapter>());

        return services;

    }
}