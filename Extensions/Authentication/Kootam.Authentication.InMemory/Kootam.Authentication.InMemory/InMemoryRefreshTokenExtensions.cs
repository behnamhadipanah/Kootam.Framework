using Kootam.Authentication.Abstractions.Options;
using Kootam.Authentication.Abstractions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Kootam.Authentication.InMemory;

/// <summary>Registers the in-memory refresh-token store.</summary>
public static class InMemoryRefreshTokenExtensions
{
    public static IServiceCollection AddRefreshTokenInMemory(this IServiceCollection services)
    {
        services.AddOptions<RefreshTokensOptions>();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(typeof(IRefreshTokenService<>), typeof(InMemoryRefreshTokenService<>));
        return services;
    }
}
