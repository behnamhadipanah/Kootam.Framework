namespace Kootam.Outbox;

/// <summary>
/// Detects unique violations by provider error code.
/// Postgres <c>SqlState</c> 23505, SQL Server numbers 2627 and 2601, SQLite extended codes 1555 and 2067.
/// </summary>
public sealed class ProviderUniqueViolationDetector : IUniqueViolationDetector
{
    /// <inheritdoc />
    public bool IsUniqueViolation(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (IsProviderUnique(current))
                return true;
        }

        return false;
    }

    private static bool IsProviderUnique(Exception exception)
    {
        var type = exception.GetType();
        return type.Name switch
        {
            "PostgresException" => string.Equals(ReadString(exception, "SqlState"), "23505", StringComparison.Ordinal),
            "SqlException" => ReadInt(exception, "Number") is 2627 or 2601,
            "SqliteException" => IsSqliteUnique(exception),
            _ => false
        };
    }

    private static bool IsSqliteUnique(Exception exception)
    {
        var extended = ReadInt(exception, "SqliteExtendedErrorCode");
        if (extended is 1555 or 2067)
            return true;

        return ReadInt(exception, "SqliteErrorCode") == 19
            && exception.Message.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase);
    }

    private static string? ReadString(Exception exception, string propertyName)
        => exception.GetType().GetProperty(propertyName)?.GetValue(exception) as string;

    private static int? ReadInt(Exception exception, string propertyName)
    {
        var value = exception.GetType().GetProperty(propertyName)?.GetValue(exception);
        return value switch
        {
            int number => number,
            long number => (int)number,
            Enum enumValue => Convert.ToInt32(enumValue),
            _ => null
        };
    }
}
