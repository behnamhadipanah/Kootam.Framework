namespace Kootam.Persistence.Postgres;

/// <summary>PostgreSQL settings. Section name is <c>Postgres</c>.</summary>
public sealed class KootamNpgsqlOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "Postgres";

    /// <summary>Migrations history schema. Null leaves the provider default.</summary>
    public string? Schema { get; set; }

    /// <summary>Maps CLR names to snake_case column and table names. Default is true.</summary>
    public bool UseSnakeCase { get; set; } = true;

    /// <summary>Enables the Npgsql retrying execution strategy. Default is true.</summary>
    public bool EnableRetryOnFailure { get; set; } = true;
}
