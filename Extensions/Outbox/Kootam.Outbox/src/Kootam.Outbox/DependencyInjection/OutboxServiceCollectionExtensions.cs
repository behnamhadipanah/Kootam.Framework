using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Kootam.Outbox.DependencyInjection;

/// <summary>Registers the outbox for one <see cref="DbContext"/>.</summary>
public static class OutboxServiceCollectionExtensions
{
    /// <summary>
    /// Binds the <c>Outbox</c> section, registers <see cref="IOutbox"/>, and starts <see cref="OutboxPublisherService{TDbContext}"/>.
    /// Call <c>modelBuilder.ApplyOutbox()</c> from the context.
    /// </summary>
    public static IServiceCollection AddOutbox<TDbContext>(this IServiceCollection services, IConfiguration configuration)
        where TDbContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<OutboxOptions>().Bind(configuration.GetSection(OutboxOptions.SectionName));
        services.TryAddSingleton<IOutboxClaimStrategy, RelationalOutboxClaimStrategy>();
        services.AddScoped<IOutbox>(provider => new EfOutbox(provider.GetRequiredService<TDbContext>()));
        services.AddSingleton<OutboxPublisherService<TDbContext>>();
        services.AddHostedService(provider => provider.GetRequiredService<OutboxPublisherService<TDbContext>>());
        return services;
    }
}
