using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Kootam.Persistence.Postgres;

/// <summary>Registers a <see cref="DbContext"/> against the <c>Postgres</c> configuration section.</summary>
public static class KootamNpgsqlServiceCollectionExtensions
{
    /// <summary>
    /// Binds <see cref="KootamNpgsqlOptions"/> and adds <typeparamref name="TContext"/> with <see cref="KootamNpgsqlDbContextOptionsBuilderExtensions.UseKootamNpgsql"/>.
    /// </summary>
    public static IServiceCollection AddKootamNpgsql<TContext>(
        this IServiceCollection services,
        IConfiguration configuration,
        string connectionName = "Default")
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionName);

        services.AddOptions<KootamNpgsqlOptions>().Bind(configuration.GetSection(KootamNpgsqlOptions.SectionName));
        services.AddDbContext<TContext>((provider, options) =>
        {
            var connectionString = configuration.GetConnectionString(connectionName);
            if (string.IsNullOrWhiteSpace(connectionString))
                throw new InvalidOperationException($"Connection string '{connectionName}' is missing.");

            var settings = provider.GetRequiredService<IOptions<KootamNpgsqlOptions>>().Value;
            options.UseKootamNpgsql(connectionString, postgres =>
            {
                postgres.Schema = settings.Schema;
                postgres.UseSnakeCase = settings.UseSnakeCase;
                postgres.EnableRetryOnFailure = settings.EnableRetryOnFailure;
            });
        });

        return services;
    }
}
