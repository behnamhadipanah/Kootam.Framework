using Kootam.Authentication.Abstractions.Services;
using Kootam.Caching.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Kootam.Authentication.Credentials.DependencyInjection;

/// <summary>Registers password credentials, the login policy, and cache-backed device trust.</summary>
public static class CredentialServiceCollectionExtensions
{
    public static IServiceCollection AddKootamCredentials(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        RequireCache(services);

        services.AddOptions<CredentialOptions>().Bind(configuration.GetSection(CredentialOptions.SectionName));
        services.TryAddSingleton<IOtpGrantStore, CacheOtpGrantStore>();
        services.TryAddSingleton<ITrustedDeviceStore, CacheTrustedDeviceStore>();
        services.TryAddSingleton<ILoginPolicy, DefaultLoginPolicy>();
        services.TryAddSingleton<IPasswordCredentialService, PasswordCredentialService>();
        return services;
    }

    /// <summary>Registers <see cref="ITrustedDeviceStore"/> when a cache is already registered.</summary>
    public static IServiceCollection AddInMemoryTrustedDevices(this IServiceCollection services)
        => AddTrustedDevices(services);

    /// <summary>Registers <see cref="ITrustedDeviceStore"/> when Redis caching is already registered.</summary>
    public static IServiceCollection AddRedisTrustedDevices(this IServiceCollection services)
        => AddTrustedDevices(services);

    private static IServiceCollection AddTrustedDevices(IServiceCollection services)
    {
        RequireCache(services);
        services.TryAddSingleton<ITrustedDeviceStore, CacheTrustedDeviceStore>();
        return services;
    }

    private static void RequireCache(IServiceCollection services)
    {
        if (!services.Any(static descriptor => descriptor.ServiceType == typeof(ICacheStore))
            || !services.Any(static descriptor => descriptor.ServiceType == typeof(IAtomicCounter)))
        {
            throw new InvalidOperationException(
                "Register AddRedisCaching or AddInMemoryCaching before Kootam credentials. Both register ICacheStore and IAtomicCounter.");
        }
    }
}
