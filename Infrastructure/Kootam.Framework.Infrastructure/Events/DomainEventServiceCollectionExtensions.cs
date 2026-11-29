using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Kootam.Framework.Infrastructure.Events;

/// <summary>Registers domain-event dispatch.</summary>
public static class DomainEventServiceCollectionExtensions
{
    /// <summary>Binds <see cref="DomainEventOptions"/> and registers <see cref="IDomainEventDispatcher"/>.</summary>
    public static IServiceCollection AddDomainEvents(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<DomainEventOptions>().Bind(configuration.GetSection(DomainEventOptions.SectionName));
        services.AddScoped<IDomainEventDispatcher, DomainEventDispatcher>();
        return services;
    }
}
