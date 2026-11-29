using Microsoft.EntityFrameworkCore;

namespace Kootam.Persistence.Postgres;

/// <summary>Applies Kootam PostgreSQL defaults to a <see cref="DbContextOptionsBuilder"/>.</summary>
public static class KootamNpgsqlDbContextOptionsBuilderExtensions
{
    /// <summary>History table created when <see cref="KootamNpgsqlOptions.Schema"/> is set.</summary>
    public const string MigrationsHistoryTableName = "__EFMigrationsHistory";

    /// <summary>
    /// Configures Npgsql with retry, an optional migrations history schema, and snake_case naming.
    /// </summary>
    public static DbContextOptionsBuilder UseKootamNpgsql(
        this DbContextOptionsBuilder builder,
        string connectionString,
        Action<KootamNpgsqlOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        var settings = new KootamNpgsqlOptions();
        configure?.Invoke(settings);

        builder.UseNpgsql(connectionString, npgsql =>
        {
            if (settings.EnableRetryOnFailure)
                npgsql.EnableRetryOnFailure();

            if (!string.IsNullOrWhiteSpace(settings.Schema))
                npgsql.MigrationsHistoryTable(MigrationsHistoryTableName, settings.Schema);
        });

        if (settings.UseSnakeCase)
            builder.UseSnakeCaseNamingConvention();

        return builder;
    }

    /// <summary>
    /// Configures Npgsql with retry, an optional migrations history schema, and snake_case naming.
    /// </summary>
    public static DbContextOptionsBuilder<TContext> UseKootamNpgsql<TContext>(
        this DbContextOptionsBuilder<TContext> builder,
        string connectionString,
        Action<KootamNpgsqlOptions>? configure = null)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(builder);
        UseKootamNpgsql((DbContextOptionsBuilder)builder, connectionString, configure);
        return builder;
    }
}
